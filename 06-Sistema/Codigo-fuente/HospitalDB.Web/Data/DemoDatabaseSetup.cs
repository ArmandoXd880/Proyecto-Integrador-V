using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace HospitalDB.Web.Data;

public sealed class DemoDatabaseSetup(DatabaseConnections connections)
{
    private const string SqlDatabase = "HospitalDB_Demo_SQL";
    private const string PgDatabase = "hospitaldb_normalizada";
    private const string ReadPostgreSqlMarker =
        "SELECT obj_description(to_regclass('dbo.bitacora_auditoria'), 'pg_class')";
    private const string ReadSqlSampleMarker =
        "SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'HospitalDB_datos_demo_v4'";
    private static readonly Regex SqlBatches = new(@"(?im)^\s*GO[ \t]*\r?$");
    private static readonly Regex Queries = new(@"(?m)^-- (Q\d{2}[^\r\n]*)\r?\n");

    public async Task<int> RunAsync(string[] args)
    {
        var engine = DatabaseConnections.Parse(args.ElementAtOrDefault(1));
        try
        {
            switch (args)
            {
                case ["instalar"]:
                    foreach (var target in Enum.GetValues<DatabaseEngine>())
                        await InstallAsync(target);
                    break;
                case ["verificar"] or ["verificar", _]:
                    foreach (var target in Enum.GetValues<DatabaseEngine>())
                        await VerifyAsync(target, args.ElementAtOrDefault(1));
                    break;
                case ["preparar-hot-swap"]:
                    foreach (var target in Enum.GetValues<DatabaseEngine>())
                        await PrepareHotSwapAsync(target);
                    break;
                case ["consultas", _] when engine is not null:
                    await RunQueriesAsync(engine.Value);
                    break;
                default:
                    Console.Error.WriteLine("Uso: demo-bases instalar | preparar-hot-swap | verificar [correo] | consultas SqlServer|PostgreSql");
                    return 1;
            }

            return 0;
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or ArgumentException
                                      or IOException or TimeoutException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private async Task InstallAsync(DatabaseEngine engine)
    {
        Console.WriteLine($"Preparando {DatabaseConnections.Name(engine)}...");
        await using var target = connections.Create(engine);
        await using var maintenance = connections.Create(engine);
        if (target is SqlConnection)
        {
            var options = new SqlConnectionStringBuilder(maintenance.ConnectionString);
            RequireDemoDatabase(options.InitialCatalog, SqlDatabase);
            options.InitialCatalog = "master";
            maintenance.ConnectionString = options.ConnectionString;
            await maintenance.OpenAsync();
            if (await ScalarAsync(maintenance, $"SELECT DB_ID(N'{SqlDatabase}')") is null or DBNull)
            {
                await ExecuteScriptAsync(maintenance, engine, SqlPath(engine, "Sin_Datos"));
            }
            else
            {
                await target.OpenAsync();
                var objects = Convert.ToInt32(await ScalarAsync(target,
                    "SELECT COUNT(*) FROM sys.objects WHERE is_ms_shipped = 0"));
                if (objects == 0)
                    await ExecuteScriptAsync(maintenance, engine, SqlPath(engine, "Sin_Datos"));
            }

            if (target.State == ConnectionState.Closed) await target.OpenAsync();
            var ready = await ScalarAsync(target, """
                SELECT 1 FROM sys.extended_properties
                WHERE class = 0 AND name = N'HospitalDB_mejoras_version'
                  AND CONVERT(nvarchar(100), value) = N'v4_normalizada'
                """);
            if (ready is null)
                throw new InvalidOperationException($"La base {SqlDatabase} existe, pero su esquema v4 no está completo. Revisa el esquema antes de continuar.");
        }
        else
        {
            var options = new NpgsqlConnectionStringBuilder(maintenance.ConnectionString);
            RequireDemoDatabase(options.Database, PgDatabase);
            options.Database = "postgres";
            maintenance.ConnectionString = options.ConnectionString;
            await maintenance.OpenAsync();
            if (await ScalarAsync(maintenance, $"SELECT 1 FROM pg_database WHERE datname = '{PgDatabase}'") is null)
                await ExecuteAsync(maintenance, $"CREATE DATABASE {PgDatabase} WITH ENCODING 'UTF8' TEMPLATE template0");

            await target.OpenAsync();
            var schema = await ScalarAsync(target, "SELECT to_regnamespace('dbo')::text");
            if (schema is null or DBNull)
                await ExecuteScriptAsync(target, engine, SqlPath(engine, "Sin_Datos"));
        }

        var seeded = engine == DatabaseEngine.SqlServer
            ? await ScalarAsync(target, ReadSqlSampleMarker) is not null
            : (await ScalarAsync(target, ReadPostgreSqlMarker) as string) is
                HotSwapSample.PostgreSqlBaseMarker or HotSwapSample.PostgreSqlMarker;
        if (!seeded) await ExecuteScriptAsync(target, engine, SqlPath(engine, "Datos_Demostracion"));
        Console.WriteLine($"{target.Database} · estructura y muestra disponibles.");
    }

    private async Task PrepareHotSwapAsync(DatabaseEngine engine)
    {
        await using var target = connections.Create(engine);
        await target.OpenAsync();
        var sqlServer = engine == DatabaseEngine.SqlServer;
        RequireDemoDatabase(target.Database, sqlServer ? SqlDatabase : PgDatabase);
        await using var transaction = await target.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var lockSql = sqlServer ? """
            DECLARE @lock_result INT;
            EXEC @lock_result = sys.sp_getapplock @Resource = N'HospitalDB:datos_demo_v4',
                @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
            IF @lock_result < 0 THROW 52030, N'No se pudo bloquear la muestra académica.', 1;
            """ : "SELECT pg_advisory_xact_lock(19062026, 112396)";
        await using (var acquire = connections.Command(target, engine, lockSql, transaction))
            await acquire.ExecuteNonQueryAsync();

        var markerSql = sqlServer
            ? $"SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'{HotSwapSample.SqlMarker}'"
            : ReadPostgreSqlMarker;
        await using var markerCommand = connections.Command(target, engine, markerSql, transaction);
        var marker = await markerCommand.ExecuteScalarAsync();
        if (sqlServer ? marker is not null : (marker as string) == HotSwapSample.PostgreSqlMarker)
        {
            await transaction.CommitAsync();
            return;
        }

        var sampleInstalled = (marker as string) == HotSwapSample.PostgreSqlBaseMarker;
        if (sqlServer)
        {
            await using var check = connections.Command(target, engine, ReadSqlSampleMarker, transaction);
            sampleInstalled = await check.ExecuteScalarAsync() is not null;
        }
        if (!sampleInstalled)
            throw new InvalidOperationException($"{target.Database} debe tener instalada la muestra académica v4.");

        foreach (var patient in HotSwapSample.For(engine))
        {
            await using var insert = connections.Command(target, engine, """
                INSERT INTO {schema}.pacientes
                    (nombre, apellido_paterno, fecha_nacimiento, correo, tipo_identificacion, numero_identificacion)
                SELECT @name, @surname, @birth, @email, @kind, @code
                WHERE NOT EXISTS (SELECT 1 FROM {schema}.pacientes WHERE tipo_identificacion = @kind AND numero_identificacion = @code)
                """, transaction,
                new("name", DbType.String, patient.FirstName), new("surname", DbType.String, patient.LastName),
                new("birth", DbType.Date, new DateTime(1998, 6, 15)), new("email", DbType.String, patient.Email),
                new("kind", DbType.String, HotSwapSample.IdentificationType), new("code", DbType.String, patient.Code));
            await insert.ExecuteNonQueryAsync();
        }

        var saveMarkerSql = sqlServer
            ? $"EXEC sys.sp_addextendedproperty @name = N'{HotSwapSample.SqlMarker}', @value = N'Instalada'"
            : $"COMMENT ON TABLE dbo.bitacora_auditoria IS '{HotSwapSample.PostgreSqlMarker}'";
        await using var saveMarker = connections.Command(target, engine, saveMarkerSql, transaction);
        await saveMarker.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        Console.WriteLine($"{target.Database} · pacientes ficticios del Hot Swap preparados.");
    }

    private async Task VerifyAsync(DatabaseEngine engine, string? email)
    {
        Console.WriteLine(DatabaseConnections.Name(engine));
        await using var target = connections.Create(engine);
        await target.OpenAsync();
        var version = engine == DatabaseEngine.SqlServer
            ? await ScalarAsync(target, """
                SELECT CONCAT(CONVERT(nvarchar(128), SERVERPROPERTY('Edition')), N' · ',
                              CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')))
                """)
            : await ScalarAsync(target, "SHOW server_version");

        Console.WriteLine($"Base: {target.Database} | Motor: {version}");
        var tableCount = await ScalarAsync(target, """
            SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = 'dbo' AND table_type = 'BASE TABLE'
            """);
        Console.WriteLine($"Tablas dbo: {tableCount}");
        if (Convert.ToInt32(tableCount) != 112)
            throw new InvalidOperationException("El esquema dbo debe tener las 112 tablas del modelo académico.");

        var hash = await ScalarAsync(target, """
            SELECT contrasena_hash FROM dbo.usuarios WHERE nombre_usuario = 'admin.demo'
            """) as string;
        var bcrypt = hash?.Length == 60 &&
            (hash.StartsWith("$2a$", StringComparison.Ordinal) ||
             hash.StartsWith("$2b$", StringComparison.Ordinal) ||
             hash.StartsWith("$2y$", StringComparison.Ordinal));
        if (!bcrypt) throw new InvalidOperationException("Falta admin.demo con un hash en formato bcrypt.");
        Console.WriteLine("Cuenta admin.demo: hash con formato bcrypt (60 caracteres).");

        if (email is not null)
        {
            await using var command = connections.Command(target, engine, """
                SELECT paciente_id, nombre, apellido_paterno, correo
                FROM dbo.pacientes WHERE LOWER(correo) = LOWER(@correo)
                """, null, new SqlValue("correo", DbType.String, email));
            await PrintRowsAsync(command);
        }
    }

    private async Task RunQueriesAsync(DatabaseEngine engine)
    {
        await using var target = connections.Create(engine);
        await target.OpenAsync();
        RequireDemoDatabase(target.Database, engine == DatabaseEngine.SqlServer ? SqlDatabase : PgDatabase);
        var dialect = engine == DatabaseEngine.SqlServer ? "SQLServer" : "PostgreSQL";
        var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,
            "Base_de_Datos", "Consultas", $"HospitalDB_v4_Algebra_{dialect}.sql"));
        var sections = Queries.Split(sql);
        if (sections.Length != 21) throw new InvalidOperationException("Se esperaban 10 consultas en el archivo de álgebra.");
        for (var index = 1; index < sections.Length; index += 2)
        {
            Console.WriteLine($"\n{sections[index]}");
            await using var command = connections.Command(target, engine, sections[index + 1]);
            await PrintRowsAsync(command);
        }
    }

    private static void RequireDemoDatabase(string? actual, string expected)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"La conexión de demostración debe seleccionar la base {expected}.");
    }

    private static string SqlPath(DatabaseEngine engine, string suffix)
    {
        var (folder, dialect) = engine == DatabaseEngine.SqlServer
            ? ("SQL_Server", "SQLServer") : ("PostgreSQL", "PostgreSQL");
        return Path.Combine(AppContext.BaseDirectory, "Base_de_Datos", folder, $"HospitalDB_v4_{dialect}_{suffix}.sql");
    }

    private static async Task ExecuteScriptAsync(DbConnection connection, DatabaseEngine engine, string path)
    {
        var script = await File.ReadAllTextAsync(path);
        string[] batches = engine == DatabaseEngine.SqlServer ? SqlBatches.Split(script) : [script];
        var batch = 0;
        foreach (var sql in batches)
        {
            batch++;
            if (string.IsNullOrWhiteSpace(sql)) continue;
            try { await ExecuteAsync(connection, sql); }
            catch (DbException error)
            {
                throw new InvalidOperationException($"{Path.GetFileName(path)}, bloque {batch}: {error.Message}", error);
            }
        }
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 180;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    private static async Task PrintRowsAsync(DbCommand command)
    {
        await using var rows = await command.ExecuteReaderAsync();
        Console.WriteLine(string.Join(" | ", Enumerable.Range(0, rows.FieldCount).Select(rows.GetName)));
        var count = 0;
        while (await rows.ReadAsync())
        {
            Console.WriteLine(string.Join(" | ", Enumerable.Range(0, rows.FieldCount).Select(index => rows.GetValue(index))));
            count++;
        }
        Console.WriteLine($"Filas: {count}");
    }
}
