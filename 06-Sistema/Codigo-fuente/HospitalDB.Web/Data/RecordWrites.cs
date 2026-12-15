using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace HospitalDB.Web.Data;

public sealed record RecordInput(IReadOnlyDictionary<string, string> Values, string Version);

public sealed class RecordWrites(DatabaseConnections connections)
{
    public Task<RecordInput?> OpenAsync(DatabaseEngine engine, Module module, RecordForm form, int id, CancellationToken ct) =>
        connections.ExecuteAsync(engine, db => OpenAsync(db, engine, module, form, id, null, ct), ct);

    public Task<Dictionary<string, List<Choice>>> OptionsAsync(DatabaseEngine engine, RecordForm form, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            var options = new Dictionary<string, List<Choice>>();
            foreach (var field in form.Fields)
            {
                if (field.Options is not null)
                {
                    options[field.Key] = [.. field.Options];
                    continue;
                }
                if (field.OptionsSql is null) continue;

                var items = new List<Choice>();
                await using var command = connections.Command(db, engine, field.OptionsSql);
                await using var rows = await command.ExecuteReaderAsync(ct);
                while (await rows.ReadAsync(ct))
                {
                    var id = rows.GetInt32(0);
                    items.Add(new(id.ToString(CultureInfo.InvariantCulture),
                        $"{rows.GetString(1)} (#{id})", rows.FieldCount > 2 ? rows.GetInt32(2) : null));
                }
                options[field.Key] = items;
            }
            return options;
        }, ct);

    public Task<bool> SaveAsync(DatabaseEngine engine, Module module, RecordForm form, int? id, string? version, int actor,
        string permission, IReadOnlyList<SqlValue> input, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            await using var tx = await db.BeginTransactionAsync(ct);
            if (id is not null)
            {
                var record = await OpenAsync(db, engine, module, form, id.Value, tx, ct);
                if (record is null || record.Version != version) return false;
            }

            const string allowed = """
                EXISTS (
                    SELECT 1 FROM {schema}.usuarios u
                    JOIN {schema}.roles r ON r.rol_id = u.rol_id AND r.activo = {true}
                    JOIN {schema}.roles_permisos rp ON rp.rol_id = r.rol_id AND rp.activo = {true}
                    JOIN {schema}.permisos p ON p.permiso_id = rp.permiso_id AND p.activo = {true}
                    WHERE u.usuario_id = @actor AND u.activo = {true}
                      AND u.requiere_cambio_password = @change_required AND p.nombre_permiso = @permission)
                """;
            var keys = input.Select(value => value.Name).ToArray();
            string sql;
            if (id is null)
            {
                var columns = string.Join(", ", keys);
                var values = string.Join(", ", keys.Select(key => "@" + key));
                if (module.Table == "facturas")
                {
                    columns += ", hospital_id";
                    values += ", (SELECT hospital_id FROM {schema}.cuentas_pacientes WHERE cuenta_paciente_id = @cuenta_paciente_id AND activo = {true})";
                }
                sql = $"INSERT INTO {{schema}}.{module.Table} ({columns}, creado_por) SELECT {values}, @actor WHERE {allowed}";
            }
            else
            {
                var assignments = string.Join(", ", keys.Select(key => $"{key} = @{key}"));
                sql = $"UPDATE {{schema}}.{module.Table} SET {assignments}, modificado_por = @actor, fecha_modificacion = CURRENT_TIMESTAMP WHERE {module.Id} = @row AND activo = {{true}} AND {allowed}";
            }

            var parameters = input.Concat([
                new SqlValue("actor", DbType.Int32, actor),
                new SqlValue("permission", DbType.String, permission),
                new SqlValue("change_required", DbType.Boolean, false)
            ]).ToList();
            if (id is not null) parameters.Add(new("row", DbType.Int32, id));
            if (await connections.WriteAsync(db, engine, tx, sql, parameters.ToArray(), ct) <= 0) return false;
            await tx.CommitAsync(ct);
            return true;
        }, ct);

    public Task<bool> SetActiveAsync(DatabaseEngine engine, Module module, int id, int actor,
        bool active, DateTime? modified, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            var sql = $$"""
                UPDATE {schema}.{{module.Table}}
                SET activo = @active, modificado_por = @actor, fecha_modificacion = CURRENT_TIMESTAMP
                WHERE {{module.Id}} = @row AND activo = @previous AND {{ActiveStatus.SameVersion}}
                  AND {{AccessStore.CanManage}}
                """;
            await using var tx = await db.BeginTransactionAsync(ct);
            var updated = await connections.WriteAsync(db, engine, tx, sql, [
                new("row", DbType.Int32, id), new("actor", DbType.Int32, actor),
                new("active", DbType.Boolean, active), new("previous", DbType.Boolean, !active),
                new("modified", DbType.DateTime2, modified), new("permission", DbType.String, WebAccess.ManageRoles),
                new("already_changed", DbType.Boolean, false)], ct);
            if (updated == 0) return false;
            await tx.CommitAsync(ct);
            return true;
        }, ct);

    private async Task<RecordInput?> OpenAsync(DbConnection db, DatabaseEngine engine, Module module, RecordForm form,
        int id, DbTransaction? tx, CancellationToken ct)
    {
        var projection = string.Join(", ", form.Fields.Select(field => field.Key));
        var hint = tx is not null && engine == DatabaseEngine.SqlServer ? " WITH (UPDLOCK, ROWLOCK)" : "";
        var suffix = tx is not null && engine == DatabaseEngine.PostgreSql ? " FOR UPDATE" : "";
        var sql = $"SELECT {projection}, fecha_modificacion FROM {{schema}}.{module.Table}{hint} WHERE {module.Id} = @row AND activo = {{true}}{suffix}";
        await using var command = connections.Command(db, engine, sql, tx, new SqlValue("row", DbType.Int32, id));
        await using var row = await command.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return null;

        var values = new Dictionary<string, string>();
        for (var i = 0; i < form.Fields.Length; i++)
        {
            var value = row.GetValue(i);
            values[form.Fields[i].Key] = value switch
            {
                DBNull => "",
                DateTime date => date.ToString(form.Fields[i].Type == DbType.Date ? "yyyy-MM-dd" : "yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
                bool flag => flag ? "true" : "false",
                _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
            };
        }
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            values,
            modified = row.IsDBNull(form.Fields.Length) ? (DateTime?)null : row.GetDateTime(form.Fields.Length)
        })));
        return new(values, token);
    }
}
