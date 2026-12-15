using System.Data.Common;
using System.Data;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace HospitalDB.Web.Data;

public enum DatabaseEngine
{
    SqlServer,
    PostgreSql
}

public sealed class DatabaseConnections(IConfiguration configuration, ILogger<DatabaseConnections> logger)
{
    public static string Name(DatabaseEngine engine) =>
        engine == DatabaseEngine.SqlServer ? "SQL Server" : "PostgreSQL";

    public static string FailureMessage(DatabaseEngine engine, PortalDatabaseException error) =>
        error.ConnectionOpened
            ? $"Se abrió la conexión a {Name(engine)}, pero falló la consulta. Revisa el esquema de HospitalDB y los permisos de la cuenta que usa la aplicación."
            : $"No se pudo abrir la base en {Name(engine)}. Revisa que el servicio esté iniciado y que la instancia, la base y el acceso coincidan con la configuración de Visual Studio.";

    public static DatabaseEngine Current(ClaimsPrincipal user) =>
        user.HasClaim(WebAccess.EngineClaim, nameof(DatabaseEngine.PostgreSql))
            ? DatabaseEngine.PostgreSql : DatabaseEngine.SqlServer;

    public static DatabaseEngine? Parse(string? value) => value switch
    {
        nameof(DatabaseEngine.SqlServer) => DatabaseEngine.SqlServer,
        nameof(DatabaseEngine.PostgreSql) => DatabaseEngine.PostgreSql,
        _ => null
    };

    public DbCommand Command(DbConnection connection, DatabaseEngine engine, string sql,
        DbTransaction? transaction = null, params SqlValue[] values)
    {
        var command = connection.CreateCommand();
        command.CommandText = Qualify(engine, sql);
        command.CommandTimeout = 12;
        command.Transaction = transaction;
        foreach (var value in values)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = value.Name;
            parameter.DbType = value.Type;
            parameter.Value = value.Value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }
        return command;
    }

    public async Task<int> WriteAsync(DbConnection db, DatabaseEngine engine, DbTransaction tx, string sql,
        SqlValue[] values, CancellationToken cancellation)
    {
        if (engine == DatabaseEngine.PostgreSql)
        {
            var actor = values.Single(value => value.Name == "actor");
            await using (var setActor = Command(db, engine,
                "SELECT set_config('hospitaldb.usuario_id', CAST(@actor AS text), true)", tx, actor))
                await setActor.ExecuteNonQueryAsync(cancellation);
            await using var write = Command(db, engine, sql, tx, values);
            return await write.ExecuteNonQueryAsync(cancellation);
        }

        var auditedSql = $"""
            DECLARE @affected INT;
            BEGIN TRY
                EXEC sys.sp_set_session_context @key = N'usuario_id', @value = @actor;
                {sql};
                SET @affected = @@ROWCOUNT;
                EXEC sys.sp_set_session_context @key = N'usuario_id', @value = NULL;
                SELECT @affected;
            END TRY
            BEGIN CATCH
                EXEC sys.sp_set_session_context @key = N'usuario_id', @value = NULL;
                THROW;
            END CATCH;
            """;
        await using var command = Command(db, engine, auditedSql, tx, values);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellation));
    }

    public async Task<T> ExecuteAsync<T>(DatabaseEngine engine, Func<DbConnection, Task<T>> action,
        CancellationToken cancellation)
    {
        var connectionOpened = false;
        try
        {
            await using var db = Create(engine);
            await db.OpenAsync(cancellation);
            connectionOpened = true;
            return await action(db);
        }
        catch (Exception error) when (error is DbException or TimeoutException or ArgumentException or InvalidOperationException)
        {
            var code = error is SqlException sqlError ? sqlError.Number.ToString() : (error as DbException)?.SqlState;
            logger.LogWarning("Fallo en {Engine}. Conexión abierta: {ConnectionOpened}. Tipo: {ErrorType}. Código: {Code}.",
                engine, connectionOpened, error.GetType().Name, code);
            throw new PortalDatabaseException(error, connectionOpened);
        }
    }

    public bool IsConfigured(DatabaseEngine engine) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString(engine.ToString()));

    internal async Task<bool> HasUserColumnAsync(DbConnection db, DatabaseEngine engine, DbTransaction? tx,
        string column, CancellationToken ct)
    {
        var sql = engine == DatabaseEngine.SqlServer
            ? "SELECT 1 WHERE COL_LENGTH(N'{schema}.usuarios', @column) IS NOT NULL"
            : """
                SELECT 1 FROM pg_catalog.pg_attribute
                WHERE attrelid = pg_catalog.to_regclass('{schema}.usuarios')
                  AND attname = @column AND attnum > 0 AND NOT attisdropped
                """;
        await using var command = Command(db, engine, sql, tx, new SqlValue("column", DbType.String, column));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public DbConnection Create(DatabaseEngine engine)
    {
        var connectionString = configuration.GetConnectionString(engine.ToString());
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Falta la cadena de conexión.");
        }

        return engine switch
        {
            DatabaseEngine.SqlServer => new SqlConnection(connectionString),
            DatabaseEngine.PostgreSql => new NpgsqlConnection(connectionString),
            _ => throw new ArgumentOutOfRangeException(nameof(engine))
        };
    }

    public string Qualify(DatabaseEngine engine, string sql)
    {
        if (engine == DatabaseEngine.SqlServer)
        {
            return sql.Replace("{schema}", "[dbo]", StringComparison.Ordinal)
                .Replace("{true}", "1", StringComparison.Ordinal)
                .Replace("{false}", "0", StringComparison.Ordinal);
        }

        var schema = configuration["HospitalDB:PostgreSqlSchema"] ?? "dbo";
        if (!Regex.IsMatch(schema, @"\A[a-zA-Z_][a-zA-Z0-9_]{0,62}\z"))
        {
            throw new InvalidOperationException("El nombre del esquema PostgreSQL no es válido.");
        }

        return sql.Replace("{schema}", $"\"{schema}\"", StringComparison.Ordinal)
            .Replace("{true}", "TRUE", StringComparison.Ordinal)
            .Replace("{false}", "FALSE", StringComparison.Ordinal);
    }
}

public sealed record SqlValue(string Name, DbType Type, object? Value);

public sealed class PortalDatabaseException(Exception inner, bool connectionOpened)
    : Exception("Error al consultar HospitalDB.", inner)
{
    public bool ConnectionOpened { get; } = connectionOpened;
}
