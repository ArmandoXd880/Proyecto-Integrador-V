using System.Data;
using System.Data.Common;
using System.Globalization;

namespace HospitalDB.Web.Data;

public sealed record QueryPage(IReadOnlyList<string[]> Rows, bool HasMore);
public sealed record RecordStatus(string[] Values, string Version);
public sealed record Metric(string Label, string ModuleKey, long Value);
public sealed record StatusCount(string Status, long Value);
public sealed record Overview(
    IReadOnlyList<Metric> Metrics, IReadOnlyList<string[]> Appointments, IReadOnlyList<StatusCount> Statuses);

public sealed class PortalQueries(DatabaseConnections connections)
{
    public const int PageSize = 20;

    public Task<QueryPage> ReadAsync(
        DatabaseEngine engine, Module module, string search, int page, bool active, CancellationToken cancellation) =>
        WithConnectionAsync(engine, (connection, token) =>
            ReadPageAsync(connection, engine, module, $"m.{module.Id} ASC", search,
                (page - 1) * PageSize, PageSize, active, token), cancellation);

    public Task<RecordStatus?> ReadStatusAsync(DatabaseEngine engine, Module module, int id, bool active,
        CancellationToken cancellation) =>
        connections.ExecuteAsync<RecordStatus?>(engine, async db =>
        {
            var sql = $"SELECT {module.Projection}, m.fecha_modificacion FROM {module.Tables} WHERE m.{module.Id} = @row AND m.activo = @active";
            await using var command = connections.Command(db, engine, sql, null,
                new("row", DbType.Int32, id), new("active", DbType.Boolean, active));
            await using var row = await command.ExecuteReaderAsync(cancellation);
            if (!await row.ReadAsync(cancellation)) return null;
            var fields = module.Columns.Select((column, position) => Format(row.GetValue(position), column)).ToArray();
            var index = module.Columns.Count;
            return new(fields, ActiveStatus.Version(row.IsDBNull(index) ? null : row.GetDateTime(index)));
        }, cancellation);

    public Task<Overview> ReadOverviewAsync(DatabaseEngine engine, Func<string, bool> visible, CancellationToken cancellation) =>
        WithConnectionAsync(engine, async (connection, token) =>
        {
            var metrics = await ReadMetricsAsync(connection, engine, visible, token);
            if (!visible(Modules.Appointments.Key)) return new Overview(metrics, [], []);
            var agenda = await ReadPageAsync(connection, engine, Modules.Appointments,
                "m.fecha_hora DESC, m.cita_id DESC", "", 0, 5, true, token);
            var statuses = await ReadStatusesAsync(connection, engine, token);
            return new Overview(metrics, agenda.Rows, statuses);
        }, cancellation);

    public Task<(string Database, string ServerVersion)> VerifyAsync(DatabaseEngine engine, CancellationToken cancellation) =>
        WithConnectionAsync(engine, async (connection, token) =>
        {
            foreach (var module in Modules.All)
            {
                // El servidor verifica objetos, columnas y permisos sin cargar registros.
                await using var command = Command(connection, engine, module.Query + " AND 1 = 0");
                await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleResult, token);
            }
            return (connection.Database, connection.ServerVersion);
        }, cancellation);

    private Task<T> WithConnectionAsync<T>(
        DatabaseEngine engine, Func<DbConnection, CancellationToken, Task<T>> action, CancellationToken cancellation) =>
        connections.ExecuteAsync(engine, connection => action(connection, cancellation), cancellation);

    private DbCommand Command(DbConnection connection, DatabaseEngine engine, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = connections.Qualify(engine, sql);
        command.CommandTimeout = 12;
        return command;
    }

    private async Task<QueryPage> ReadPageAsync(
        DbConnection connection, DatabaseEngine engine, Module module, string orderBy, string search,
        int offset, int limit, bool active,
        CancellationToken cancellation)
    {
        var sql = module.QueryFor(active);
        if (search.Length > 0)
        {
            sql += $" AND LOWER({module.SearchField}) LIKE LOWER(@pattern) ESCAPE '!'";
        }
        sql += $" ORDER BY {orderBy} OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY";

        await using var command = Command(connection, engine, sql);
        AddParameter(command, "offset", DbType.Int32, offset);
        AddParameter(command, "limit", DbType.Int32, limit + 1);
        if (search.Length > 0)
        {
            var escapedSearch = search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
            if (engine == DatabaseEngine.SqlServer)
            {
                escapedSearch = escapedSearch.Replace("[", "![");
            }
            AddParameter(command, "pattern", DbType.String, $"%{escapedSearch}%");
        }

        var rows = new List<string[]>(limit);
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        while (await reader.ReadAsync(cancellation))
        {
            if (rows.Count == limit)
            {
                return new QueryPage(rows, true);
            }
            var row = new string[module.Columns.Count];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = Format(reader.GetValue(i), module.Columns[i]);
            }
            rows.Add(row);
        }
        return new QueryPage(rows, false);
    }

    private async Task<List<Metric>> ReadMetricsAsync(
        DbConnection connection, DatabaseEngine engine, Func<string, bool> visible, CancellationToken cancellation)
    {
        (string Label, string Key, string Counts)[] all =
        [
            ("Pacientes activos", "pacientes", "pacientes WHERE activo = {true}"),
            ("Citas registradas", "citas", "citas WHERE activo = {true}"),
            ("Estancias abiertas", "hospitalizaciones", "hospitalizaciones WHERE activo = {true} AND fecha_egreso IS NULL"),
            ("Estudios pendientes", "laboratorio", "estudios_laboratorio WHERE activo = {true} AND LOWER(estatus) = 'pendiente'"),
            ("Medicamentos activos", "farmacia", "medicamentos WHERE activo = {true}"),
            ("Facturas activas", "facturacion", "facturas WHERE activo = {true}"),
            ("Personal activo", "recursos-humanos", "empleados WHERE activo = {true}")
        ];
        var permitted = all.Where(metric => visible(metric.Key)).ToArray();
        if (permitted.Length == 0) return [];
        var sql = "SELECT " + string.Join(", ", permitted.Select(metric => $"(SELECT COUNT(*) FROM {{schema}}.{metric.Counts})"));
        await using var command = Command(connection, engine, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        await reader.ReadAsync(cancellation);
        return permitted.Select((metric, index) =>
            new Metric(metric.Label, metric.Key, Convert.ToInt64(reader.GetValue(index)))).ToList();
    }

    private async Task<List<StatusCount>> ReadStatusesAsync(
        DbConnection connection, DatabaseEngine engine, CancellationToken cancellation)
    {
        const string sql = """
            SELECT s.nombre, COUNT(*)
            FROM {schema}.citas c
            JOIN {schema}.estatus_citas s ON s.estatus_cita_id = c.estatus_cita_id
            WHERE c.activo = {true}
            GROUP BY s.nombre
            ORDER BY COUNT(*) DESC, s.nombre
            """;
        await using var command = Command(connection, engine, sql);
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        var statuses = new List<StatusCount>();
        while (await reader.ReadAsync(cancellation))
        {
            statuses.Add(new(StatusLabel(reader.GetString(0)), Convert.ToInt64(reader.GetValue(1))));
        }
        return statuses;
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string Format(object value, Column column) =>
        value is DBNull || value is string text && string.IsNullOrWhiteSpace(text)
            ? column.Missing
            : column.Kind switch
            {
                CellKind.DateTime => ((DateTime)value).ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture),
                CellKind.Money => ((decimal)value).ToString("C2", CultureInfo.CurrentCulture),
                CellKind.Boolean => Convert.ToBoolean(value) ? "Sí" : "No",
                CellKind.Status => StatusLabel(Convert.ToString(value)!),
                _ => Convert.ToString(value) ?? column.Missing
            };

    private static string StatusLabel(string value)
    {
        var label = value.Trim().Replace('_', ' ').ToLower(CultureInfo.CurrentCulture);
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(label);
    }
}
