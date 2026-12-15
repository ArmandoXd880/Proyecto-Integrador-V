using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HospitalDB.Web.Data;

public sealed record Account(int Id, string Name, string Role, string Hash, bool MustChange, IReadOnlySet<string> Permissions, int LastStatusChange);
public sealed record UserRole(int Id, string Name, int? RoleId, string Role, string Kind, AccountState State, string Version,
    string? Email);
public sealed record RoleChoice(int Id, string Name);
public sealed record AccountPerson(int Id, string Name);
public sealed record AccountPeople(IReadOnlyList<AccountPerson> Employees, IReadOnlyList<AccountPerson> Patients, bool PatientLinksAvailable);
public enum AccountStatusResult { Saved, Changed, SuspensionUnavailable }

public sealed class AccessStore(DatabaseConnections connections)
{
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)), 12);

    public static bool ValidNewPassword(string? password) =>
        password is { Length: >= 12 } && Encoding.UTF8.GetByteCount(password) <= 72;

    private static bool Verify(string? password, string hash)
    {
        if (string.IsNullOrEmpty(password) || Encoding.UTF8.GetByteCount(password) > 72 ||
            !Regex.IsMatch(hash, @"\A\$2[aby]\$(0[4-9]|1[0-5])\$[./A-Za-z0-9]{53}\z"))
            return false;
        try { return BCrypt.Net.BCrypt.Verify(password, hash); }
        catch (BCrypt.Net.SaltParseException) { return false; }
    }

    public async Task<Account?> AuthenticateAsync(DatabaseEngine engine, string? name, string? password, CancellationToken ct)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 50)
            return null;

        var account = await FindAsync(engine, "LOWER(u.nombre_usuario) = LOWER(@value)",
            new("value", DbType.String, name), ct);
        return Verify(password, account?.Hash ?? DummyHash) ? account : null;
    }

    public Task<Account?> FindByIdAsync(DatabaseEngine engine, int id, CancellationToken ct) =>
        FindAsync(engine, "u.usuario_id = @value", new("value", DbType.Int32, id), ct);

    private Task<Account?> FindAsync(DatabaseEngine engine, string condition, SqlValue value, CancellationToken ct) =>
        connections.ExecuteAsync<Account?>(engine, async db =>
        {
            var sql = $$"""
                SELECT u.usuario_id, u.nombre_usuario, r.nombre_rol, u.contrasena_hash,
                       u.requiere_cambio_password, p.nombre_permiso,
                       COALESCE((SELECT MAX(b.bitacora_id) FROM {schema}.bitacora_auditoria b
                                 WHERE b.tabla_afectada = 'usuarios' AND b.registro_id = u.usuario_id
                                   AND b.accion IN ('BAJA_LOGICA', 'REACTIVACION')), 0)
                FROM {schema}.usuarios u
                JOIN {schema}.roles r ON r.rol_id = u.rol_id AND r.activo = {true}
                LEFT JOIN {schema}.roles_permisos rp ON rp.rol_id = r.rol_id AND rp.activo = {true}
                LEFT JOIN {schema}.permisos p ON p.permiso_id = rp.permiso_id AND p.activo = {true}
                WHERE u.activo = {true} AND {{condition}}
                """;
            await using var command = connections.Command(db, engine, sql, null, value);
            await using var rows = await command.ExecuteReaderAsync(ct);
            if (!await rows.ReadAsync(ct)) return null;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var account = new Account(rows.GetInt32(0), rows.GetString(1), rows.GetString(2),
                rows.GetString(3), rows.GetBoolean(4), keys, rows.GetInt32(6));
            do
            {
                if (rows.GetInt32(0) != account.Id) return null;
                if (!rows.IsDBNull(5)) keys.Add(rows.GetString(5));
            }
            while (await rows.ReadAsync(ct));
            return account;
        }, ct);

    public async Task<bool> SetPasswordAsync(DatabaseEngine engine, int actor, string? current, string? replacement, CancellationToken ct)
    {
        var account = await FindByIdAsync(engine, actor, ct);
        if (account is null || !ValidNewPassword(replacement) || current == replacement || !Verify(current, account.Hash))
            return false;
        return await connections.ExecuteAsync(engine, async db =>
        {
            const string sql = """
                UPDATE {schema}.usuarios
                SET contrasena_hash = @hash, requiere_cambio_password = @must_change,
                    fecha_modificacion = CURRENT_TIMESTAMP, modificado_por = @actor
                WHERE usuario_id = @actor AND contrasena_hash = @previous AND activo = {true}
                """;
            await using var tx = await db.BeginTransactionAsync(ct);
            var updated = await connections.WriteAsync(db, engine, tx, sql, [
                new("hash", DbType.String, BCrypt.Net.BCrypt.HashPassword(replacement!, 12)),
                new("must_change", DbType.Boolean, false), new("actor", DbType.Int32, actor),
                new("previous", DbType.String, account.Hash)], ct);
            if (updated == 0) return false;
            await tx.CommitAsync(ct);
            return true;
        }, ct);
    }

    public Task<(List<UserRole> Users, List<RoleChoice> Roles, bool SuspensionAvailable)> ListAsync(
        DatabaseEngine engine, bool active, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            var users = new List<UserRole>();
            var roles = new List<RoleChoice>();
            var suspensionAvailable = await AccountSuspension.IsInstalledAsync(connections, db, engine, null, ct);
            var suspended = suspensionAvailable ? "u.suspendido" : "{false}";
            var sql = $$"""
                SELECT u.usuario_id, u.nombre_usuario, u.rol_id, r.nombre_rol, u.fecha_modificacion,
                       CASE WHEN u.empleado_id IS NOT NULL THEN 'Empleado'
                            WHEN LOWER(r.nombre_rol) = 'paciente' THEN 'Paciente'
                            ELSE 'Usuario' END,
                       CASE WHEN {{suspended}} = {true} THEN 1 ELSE 0 END, u.correo
                FROM {schema}.usuarios u LEFT JOIN {schema}.roles r ON r.rol_id = u.rol_id AND r.activo = {true}
                WHERE u.activo = @active ORDER BY u.nombre_usuario, u.usuario_id;
                SELECT rol_id, nombre_rol FROM {schema}.roles WHERE activo = {true} ORDER BY nombre_rol, rol_id;
                """;
            await using var command = connections.Command(db, engine, sql, null, new SqlValue("active", DbType.Boolean, active));
            await using var rows = await command.ExecuteReaderAsync(ct);
            while (await rows.ReadAsync(ct))
                users.Add(new(rows.GetInt32(0), rows.GetString(1), rows.IsDBNull(2) ? null : rows.GetInt32(2),
                    rows.IsDBNull(3) ? "Sin rol activo" : rows.GetString(3), rows.GetString(5),
                    active ? AccountState.Active : rows.GetInt32(6) == 1 ? AccountState.Suspended : AccountState.Deactivated,
                    ActiveStatus.Version(rows.IsDBNull(4) ? null : rows.GetDateTime(4)),
                    rows.IsDBNull(7) ? null : rows.GetString(7)));
            await rows.NextResultAsync(ct);
            while (await rows.ReadAsync(ct)) roles.Add(new(rows.GetInt32(0), rows.GetString(1)));
            return (users, roles, suspensionAvailable);
        }, ct);

    internal const string CanManage = """
        EXISTS (
            SELECT 1 FROM {schema}.usuarios a
            JOIN {schema}.roles r ON r.rol_id = a.rol_id AND r.activo = {true}
            JOIN {schema}.roles_permisos rp ON rp.rol_id = r.rol_id AND rp.activo = {true}
            JOIN {schema}.permisos p ON p.permiso_id = rp.permiso_id AND p.activo = {true}
            WHERE a.usuario_id = @actor AND a.activo = {true} AND LOWER(r.nombre_rol) <> 'paciente'
              AND a.requiere_cambio_password = @already_changed AND p.nombre_permiso = @permission)
        """;

    public Task<AccountStatusResult> SetStatusAsync(DatabaseEngine engine, int actor, int target,
        AccountState previous, AccountState next, DateTime? modified, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var suspensionAvailable = await AccountSuspension.IsInstalledAsync(connections, db, engine, tx, ct);
            if (!suspensionAvailable && (previous == AccountState.Suspended || next == AccountState.Suspended))
                return AccountStatusResult.SuspensionUnavailable;

            var setSuspension = suspensionAvailable ? ", suspendido = @suspended" : "";
            var matchSuspension = suspensionAvailable ? "AND suspendido = @was_suspended" : "";
            var sql = $$"""
                UPDATE {schema}.usuarios
                SET activo = @active, modificado_por = @actor, fecha_modificacion = CURRENT_TIMESTAMP{{setSuspension}}
                WHERE usuario_id = @target AND usuario_id <> @actor AND activo = @previous
                  {{matchSuspension}} AND {{ActiveStatus.SameVersion}} AND {{CanManage}}
                """;
            var updated = await connections.WriteAsync(db, engine, tx, sql, [
                new("active", DbType.Boolean, next == AccountState.Active),
                new("previous", DbType.Boolean, previous == AccountState.Active),
                new("suspended", DbType.Boolean, next == AccountState.Suspended),
                new("was_suspended", DbType.Boolean, previous == AccountState.Suspended),
                new("modified", DbType.DateTime2, modified), new("target", DbType.Int32, target),
                new("actor", DbType.Int32, actor), new("permission", DbType.String, WebAccess.ManageRoles),
                new("already_changed", DbType.Boolean, false)], ct);
            if (updated == 0) return AccountStatusResult.Changed;
            await tx.CommitAsync(ct);
            return AccountStatusResult.Saved;
        }, ct);

    public static bool ValidUserName(string? name) =>
        name is not null && Regex.IsMatch(name, @"\A[A-Za-z0-9._-]{3,50}\z");

    public Task<AccountPeople> PeopleAsync(DatabaseEngine engine, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            var canLinkPatient = await connections.HasUserColumnAsync(db, engine, null, "paciente_portal_id", ct);
            const string employeesSql = """
                SELECT empleado_id, CONCAT(nombre, ' ', apellido_paterno, ' ', COALESCE(apellido_materno, ''))
                FROM {schema}.empleados WHERE activo = {true} ORDER BY apellido_paterno, nombre, empleado_id
                """;
            const string patientsSql = """
                SELECT p.paciente_id, CONCAT(p.nombre, ' ', p.apellido_paterno, ' ', COALESCE(p.apellido_materno, ''))
                FROM {schema}.pacientes p WHERE p.activo = {true}
                  AND NOT EXISTS (SELECT 1 FROM {schema}.usuarios u WHERE u.paciente_portal_id = p.paciente_id)
                ORDER BY p.apellido_paterno, p.nombre, p.paciente_id
                """;
            await using var command = connections.Command(db, engine, canLinkPatient ? employeesSql + ";\n" + patientsSql : employeesSql);
            await using var rows = await command.ExecuteReaderAsync(ct);
            var employees = await ReadPeopleAsync(rows, ct);
            var patients = await rows.NextResultAsync(ct) ? await ReadPeopleAsync(rows, ct) : [];
            return new AccountPeople(employees, patients, canLinkPatient);
        }, ct);

    private static async Task<List<AccountPerson>> ReadPeopleAsync(DbDataReader rows, CancellationToken ct)
    {
        var people = new List<AccountPerson>();
        while (await rows.ReadAsync(ct))
            people.Add(new(rows.GetInt32(0), rows.GetString(1).Trim()));
        return people;
    }

    public Task<bool> CreateAsync(DatabaseEngine engine, int actor, string name, int roleId, string password,
        string? email, int? employeeId, int? patientId, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var canLinkPatient = await connections.HasUserColumnAsync(db, engine, tx, "paciente_portal_id", ct);
            if (patientId is not null && !canLinkPatient) return false;

            var patientColumn = canLinkPatient ? ", paciente_portal_id" : "";
            var patientValue = canLinkPatient ? ", @patient" : "";
            var patientAvailable = canLinkPatient ? """
                AND (@patient IS NULL OR (
                    EXISTS (SELECT 1 FROM {schema}.pacientes WHERE paciente_id = @patient AND activo = {true})
                    AND NOT EXISTS (SELECT 1 FROM {schema}.usuarios WHERE paciente_portal_id = @patient)))
                """ : "";
            var sql = $$"""
                INSERT INTO {schema}.usuarios (nombre_usuario, rol_id, contrasena_hash, requiere_cambio_password,
                    correo, empleado_id, creado_por{{patientColumn}})
                SELECT @name, @role, @hash, @temporary, @email, @employee, @actor{{patientValue}}
                WHERE {{CanManage}}
                  AND EXISTS (SELECT 1 FROM {schema}.roles WHERE rol_id = @role AND activo = {true}
                      AND ((LOWER(nombre_rol) = LOWER(@patient_role) AND @patient IS NOT NULL AND @employee IS NULL)
                        OR (LOWER(nombre_rol) <> LOWER(@patient_role) AND @patient IS NULL)))
                  AND (@employee IS NULL OR EXISTS (
                      SELECT 1 FROM {schema}.empleados WHERE empleado_id = @employee AND activo = {true}))
                  {{patientAvailable}}
                  AND NOT EXISTS (SELECT 1 FROM {schema}.usuarios WHERE LOWER(nombre_usuario) = LOWER(@name))
                """;
            var hash = BCrypt.Net.BCrypt.HashPassword(password, 12);
            var updated = await connections.WriteAsync(db, engine, tx, sql, [
                new("name", DbType.String, name), new("patient_role", DbType.String, WebAccess.PatientRole), new("role", DbType.Int32, roleId),
                new("hash", DbType.String, hash), new("temporary", DbType.Boolean, true),
                new("email", DbType.String, email), new("employee", DbType.Int32, employeeId), new("patient", DbType.Int32, patientId),
                new("actor", DbType.Int32, actor), new("permission", DbType.String, WebAccess.ManageRoles),
                new("already_changed", DbType.Boolean, false)], ct);
            if (updated == 0) return false;
            await tx.CommitAsync(ct);
            return true;
        }, ct);

    public Task<bool> ChangeRoleAsync(DatabaseEngine engine, int actor, int target, int? previous, int? next, CancellationToken ct) =>
        connections.ExecuteAsync(engine, async db =>
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var canLinkPatient = await connections.HasUserColumnAsync(db, engine, tx, "paciente_portal_id", ct);
            var patientEligible = canLinkPatient ? """
                OR EXISTS (
                    SELECT 1 FROM {schema}.usuarios titular
                    JOIN {schema}.pacientes p ON p.paciente_id = titular.paciente_portal_id AND p.activo = {true}
                    WHERE titular.usuario_id = @target AND titular.empleado_id IS NULL)
                """ : "";
            var sql = $$"""
                UPDATE {schema}.usuarios
                SET rol_id = @next, modificado_por = @actor, fecha_modificacion = CURRENT_TIMESTAMP
                WHERE usuario_id = @target AND usuario_id <> @actor AND activo = {true}
                  AND (rol_id = @previous OR (rol_id IS NULL AND @previous IS NULL))
                  AND (@next IS NULL OR EXISTS (
                      SELECT 1 FROM {schema}.roles WHERE rol_id = @next AND activo = {true}
                        AND (LOWER(nombre_rol) <> LOWER(@patient_role) {{patientEligible}})))
                  AND {{CanManage}}
                """;
            var updated = await connections.WriteAsync(db, engine, tx, sql, [
                new("next", DbType.Int32, next), new("previous", DbType.Int32, previous),
                new("actor", DbType.Int32, actor), new("target", DbType.Int32, target),
                new("patient_role", DbType.String, WebAccess.PatientRole),
                new("permission", DbType.String, WebAccess.ManageRoles), new("already_changed", DbType.Boolean, false)], ct);
            if (updated == 0) return false;
            await tx.CommitAsync(ct);
            return true;
        }, ct);
}
