using System.Data;
using System.Data.Common;
using System.Text;

namespace HospitalDB.Web.Data;

public sealed class AccessSetup(DatabaseConnections connections)
{
    private sealed record Profile(string Name, int Level, string[] Reads, string[] Writes, bool Admin = false);
    private static readonly Profile[] Profiles =
    [
        new("Administración del sistema", 5, [], [], true),
        new("Personal médico", 4, ["pacientes", "citas", "hospitalizaciones", "laboratorio"], ["hospitalizaciones", "laboratorio"]),
        new("Recepción hospitalaria", 2, ["pacientes", "citas"], ["pacientes", "citas"]),
        new("Recursos Humanos", 2, ["recursos-humanos"], ["recursos-humanos"]),
        new("Enfermería", 3, ["hospitalizaciones", "laboratorio"], []),
        new(WebAccess.PatientRole, 1, [], []),
        new("Caja y facturación", 2, ["facturacion"], ["facturacion"]),
        new("Almacén y suministros", 2, ["farmacia"], ["farmacia"])
    ];

    private static readonly (string Name, string Role)[] DemoAccounts =
    [
        ("admin.demo", "Administración del sistema"), ("doctor.demo", "Personal médico"),
        ("paciente.demo", WebAccess.PatientRole), ("rh.demo", "Recursos Humanos"),
        ("enfermeria.demo", "Enfermería"), ("recepcion.demo", "Recepción hospitalaria"),
        ("caja.demo", "Caja y facturación"), ("farmacia.demo", "Almacén y suministros")
    ];

    public async Task<int> RunAsync(string[] args)
    {
        var engine = DatabaseConnections.Parse(args.ElementAtOrDefault(1));
        var both = args is ["crear-perfiles-demo", "Ambos"];
        if ((!both && engine is null) || args.Length != (args[0] == "crear-usuario" ? 4 : 2))
        {
            Console.Error.WriteLine("Uso: crear-perfiles-demo SqlServer|PostgreSql|Ambos · preparar-permisos SqlServer|PostgreSql · crear-usuario SqlServer|PostgreSql usuario \"rol\"");
            return 1;
        }

        try
        {
            if (args[0] == "preparar-permisos")
            {
                await PrepareAsync(engine!.Value);
                Console.WriteLine($"Permisos preparados en {DatabaseConnections.Name(engine.Value)}.");
            }
            else if (args[0] == "crear-perfiles-demo")
            {
                var password = ReadPassword("Contraseña de demostración para las cuentas nuevas: ");
                if (!AccessStore.ValidNewPassword(password) || password != ReadPassword("Confirma la contraseña: "))
                    throw new SetupException("Usa al menos 12 caracteres, hasta 72 bytes UTF-8, y confirma la contraseña.");
                var targets = both ? Enum.GetValues<DatabaseEngine>() : [engine!.Value];
                foreach (var target in targets)
                {
                    Console.WriteLine(DatabaseConnections.Name(target));
                    await PrepareAsync(target);
                    var report = await CreateDemoAsync(target, password);
                    foreach (var message in report) Console.WriteLine(message);
                }
            }
            else
            {
                if (!AccessStore.ValidUserName(args[2]))
                    throw new SetupException("Usa un nombre de 3 a 50 caracteres: letras, números, punto, guion o guion bajo.");
                var password = ReadPassword("Contraseña nueva: ");
                if (!AccessStore.ValidNewPassword(password) || password != ReadPassword("Confirma la contraseña: "))
                    throw new SetupException("Usa al menos 12 caracteres, hasta 72 bytes UTF-8, y confirma la contraseña.");
                await CreateUserAsync(engine!.Value, args[2], args[3], password);
                Console.WriteLine($"Cuenta creada en {DatabaseConnections.Name(engine.Value)}.");
            }
            return 0;
        }
        catch (SetupException error)
        {
            Console.Error.WriteLine(error.Message);
        }
        catch (PortalDatabaseException error)
        {
            Console.Error.WriteLine($"No se pudo completar la operación ({error.InnerException?.GetType().Name}). Revisa la conexión y el esquema.");
        }
        return 1;
    }

    private Task<bool> PrepareAsync(DatabaseEngine engine) => connections.ExecuteAsync(engine, async db =>
    {
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
        await EnsurePatientLinkAsync(db, engine, tx);
        await AccountSuspension.PrepareAsync(connections, db, engine, tx, CancellationToken.None);
        foreach (var profile in Profiles)
        {
            var roleId = await FindIdAsync(db, engine, tx, "roles", "rol_id", "nombre_rol", profile.Name);
            if (roleId is null)
            {
                await ExecuteAsync(db, engine, tx,
                    "INSERT INTO {schema}.roles (nombre_rol, nivel_acceso) VALUES (@name, @level)",
                    new("name", DbType.String, profile.Name), new("level", DbType.Int32, profile.Level));
                roleId = await FindIdAsync(db, engine, tx, "roles", "rol_id", "nombre_rol", profile.Name);
            }

            var reads = profile.Admin ? Modules.All.Select(module => module.Key).ToArray() : profile.Reads;
            var writes = profile.Admin ? reads.Where(RecordForms.ByModule.ContainsKey).ToArray() : profile.Writes;
            var grants = reads.Select(WebAccess.Read)
                .Concat(writes.SelectMany(key => new[] { WebAccess.Create(key), WebAccess.Edit(key) }));
            if (profile.Admin) grants = grants.Concat([WebAccess.ManageRoles, WebAccess.SwitchEngine]);
            foreach (var key in grants)
            {
                var permission = await FindIdAsync(db, engine, tx, "permisos", "permiso_id", "nombre_permiso", key);
                if (permission is null)
                {
                    await ExecuteAsync(db, engine, tx,
                        "INSERT INTO {schema}.permisos (nombre_permiso, modulo) VALUES (@name, @module)",
                        new("name", DbType.String, key), new("module", DbType.String, key.Split('.')[1]));
                    permission = await FindIdAsync(db, engine, tx, "permisos", "permiso_id", "nombre_permiso", key);
                }

                const string grant = """
                    INSERT INTO {schema}.roles_permisos (rol_id, permiso_id)
                    SELECT @role, @permission WHERE NOT EXISTS (
                        SELECT 1 FROM {schema}.roles_permisos WHERE rol_id = @role AND permiso_id = @permission)
                    """;
                await ExecuteAsync(db, engine, tx, grant,
                    new("role", DbType.Int32, roleId), new("permission", DbType.Int32, permission));
            }
        }

        await tx.CommitAsync();
        return true;
    }, CancellationToken.None);

    private async Task EnsurePatientLinkAsync(DbConnection db, DatabaseEngine engine, DbTransaction tx)
    {
        string[] statements = engine == DatabaseEngine.SqlServer ?
        [
            "IF COL_LENGTH(N'dbo.usuarios', N'paciente_portal_id') IS NULL ALTER TABLE {schema}.usuarios ADD paciente_portal_id INT NULL;",
            "IF OBJECT_ID(N'dbo.FK_usuarios_paciente_portal', N'F') IS NULL ALTER TABLE {schema}.usuarios ADD CONSTRAINT FK_usuarios_paciente_portal FOREIGN KEY (paciente_portal_id) REFERENCES {schema}.pacientes(paciente_id);",
            "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.usuarios') AND name = N'UX_usuarios_paciente_portal') CREATE UNIQUE INDEX UX_usuarios_paciente_portal ON {schema}.usuarios(paciente_portal_id) WHERE paciente_portal_id IS NOT NULL;"
        ] :
        [
            "ALTER TABLE {schema}.usuarios ADD COLUMN IF NOT EXISTS paciente_portal_id INT REFERENCES {schema}.pacientes(paciente_id);",
            "CREATE UNIQUE INDEX IF NOT EXISTS ux_usuarios_paciente_portal ON {schema}.usuarios(paciente_portal_id) WHERE paciente_portal_id IS NOT NULL;"
        ];
        foreach (var sql in statements)
            await ExecuteAsync(db, engine, tx, sql);
    }

    private Task<List<string>> CreateDemoAsync(DatabaseEngine engine, string password) =>
        connections.ExecuteAsync(engine, async db =>
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
            var messages = new List<string>();
            foreach (var account in DemoAccounts)
            {
                if (await FindIdAsync(db, engine, tx, "usuarios", "usuario_id", "nombre_usuario", account.Name) is not null)
                {
                    messages.Add($"{account.Name} · Ya existe. Conserva su contraseña y rol.");
                    continue;
                }

                var roleId = await FindIdAsync(db, engine, tx, "roles", "rol_id", "nombre_rol", account.Role, true)
                    ?? throw new SetupException($"El rol {account.Role} debe estar activo.");
                int? patientId = null;
                if (account.Role == WebAccess.PatientRole)
                {
                    const string find = """
                        SELECT MIN(p.paciente_id)
                        FROM {schema}.pacientes p
                        WHERE p.activo = {true} AND NOT EXISTS (
                            SELECT 1 FROM {schema}.usuarios u WHERE u.paciente_portal_id = p.paciente_id)
                        """;
                    await using var command = connections.Command(db, engine, find, tx);
                    if (await command.ExecuteScalarAsync() is not int id)
                    {
                        messages.Add($"{account.Name} · Crea primero un paciente de prueba activo sin cuenta.");
                        continue;
                    }
                    patientId = id;
                }

                await ExecuteAsync(db, engine, tx, """
                    INSERT INTO {schema}.usuarios (nombre_usuario, rol_id, contrasena_hash, requiere_cambio_password, paciente_portal_id)
                    VALUES (@name, @role, @hash, @must_change, @patient)
                    """, new("name", DbType.String, account.Name), new("role", DbType.Int32, roleId),
                    new("hash", DbType.String, BCrypt.Net.BCrypt.HashPassword(password, 12)),
                    new("must_change", DbType.Boolean, false), new("patient", DbType.Int32, patientId));
                messages.Add(patientId is null ? $"{account.Name} · {account.Role}" :
                    $"{account.Name} · {account.Role} vinculado al paciente #{patientId}");
            }
            await tx.CommitAsync();
            return messages;
        }, CancellationToken.None);

    private Task<bool> CreateUserAsync(DatabaseEngine engine, string user, string role, string password) =>
        connections.ExecuteAsync(engine, async db =>
        {
            if (role.Equals(WebAccess.PatientRole, StringComparison.OrdinalIgnoreCase))
                throw new SetupException("Para una cuenta paciente vinculada, usa crear-perfiles-demo en la base de pruebas.");
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
            var roleId = await FindIdAsync(db, engine, tx, "roles", "rol_id", "nombre_rol", role, true);
            if (roleId is null) throw new SetupException("No se encontró el rol activo. Ejecuta primero preparar-permisos.");
            if (await FindIdAsync(db, engine, tx, "usuarios", "usuario_id", "nombre_usuario", user) is not null)
                throw new SetupException("Ya existe esa cuenta. Elige un nombre diferente.");

            await ExecuteAsync(db, engine, tx, """
                INSERT INTO {schema}.usuarios (nombre_usuario, rol_id, contrasena_hash, requiere_cambio_password)
                VALUES (@name, @role, @hash, @must_change)
                """, new("name", DbType.String, user), new("role", DbType.Int32, roleId),
                new("hash", DbType.String, BCrypt.Net.BCrypt.HashPassword(password, 12)),
                new("must_change", DbType.Boolean, false));
            await tx.CommitAsync();
            return true;
        }, CancellationToken.None);

    private async Task<int?> FindIdAsync(DbConnection db, DatabaseEngine engine, DbTransaction tx,
        string table, string id, string column, string value, bool activeOnly = false)
    {
        var sql = $"SELECT {id} FROM {{schema}}.{table} WHERE LOWER({column}) = LOWER(@name)";
        if (activeOnly) sql += " AND activo = {true}";
        await using var command = connections.Command(db, engine, sql, tx, new SqlValue("name", DbType.String, value));
        await using var rows = await command.ExecuteReaderAsync();
        if (!await rows.ReadAsync()) return null;
        var result = rows.GetInt32(0);
        if (await rows.ReadAsync()) throw new SetupException($"Hay nombres repetidos en {table}. Resuélvelos antes de preparar el acceso.");
        return result;
    }

    private async Task ExecuteAsync(DbConnection db, DatabaseEngine engine, DbTransaction tx, string sql, params SqlValue[] values)
    {
        await using var command = connections.Command(db, engine, sql, tx, values);
        await command.ExecuteNonQueryAsync();
    }

    private static string ReadPassword(string label)
    {
        Console.Write(label);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var password = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && password.Length > 0) password.Length--;
            if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
        }
        Console.WriteLine();
        return password.ToString();
    }

    private sealed class SetupException(string message) : Exception(message);
}
