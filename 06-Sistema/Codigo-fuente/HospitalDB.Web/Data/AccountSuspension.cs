using System.Data.Common;

namespace HospitalDB.Web.Data;

public enum AccountState { Active, Suspended, Deactivated }

internal static class AccountSuspension
{
    public static Task<bool> IsInstalledAsync(DatabaseConnections connections, DbConnection db,
        DatabaseEngine engine, DbTransaction? tx, CancellationToken ct) =>
        connections.HasUserColumnAsync(db, engine, tx, "suspendido", ct);

    public static async Task PrepareAsync(DatabaseConnections connections, DbConnection db,
        DatabaseEngine engine, DbTransaction tx, CancellationToken ct)
    {
        if (await IsInstalledAsync(connections, db, engine, tx, ct)) return;

        var definition = engine == DatabaseEngine.SqlServer
            ? "bit NOT NULL CONSTRAINT DF_usuarios_suspendido DEFAULT (0)"
            : "boolean NOT NULL DEFAULT FALSE";
        await using (var add = connections.Command(db, engine, $"ALTER TABLE {{schema}}.usuarios ADD suspendido {definition}", tx))
            await add.ExecuteNonQueryAsync(ct);

        const string restriction = """
            ALTER TABLE {schema}.usuarios ADD CONSTRAINT ck_usuarios_suspendido
            CHECK (activo = {false} OR suspendido = {false})
            """;
        await using var check = connections.Command(db, engine, restriction, tx);
        await check.ExecuteNonQueryAsync(ct);
    }
}
