namespace HospitalDB.Web.Data;

internal sealed record HotSwapPatient(string Code, string FirstName, string LastName, string Email);

internal static class HotSwapSample
{
    public const string IdentificationType = "Ficha Hot Swap";
    public const string SqlMarker = "HospitalDB_hot_swap_muestra_v1";
    public const string PostgreSqlBaseMarker = "HospitalDB v4: carga academica instalada";
    public const string PostgreSqlMarker = PostgreSqlBaseMarker + "; muestra Hot Swap v1";

    private static readonly HotSwapPatient[] SqlPatients =
    [
        new("HDB-SQL-01", "Alicia", "Montemayor", "hot-swap.sql.01@example.test"),
        new("HDB-SQL-02", "Mateo", "Salinas", "hot-swap.sql.02@example.test")
    ];

    private static readonly HotSwapPatient[] PostgreSqlPatients =
    [
        new("HDB-PG-01", "Bruno", "Villarreal", "hot-swap.pg.01@example.test"),
        new("HDB-PG-02", "Camila", "Ríos", "hot-swap.pg.02@example.test")
    ];

    public static IReadOnlyList<HotSwapPatient> For(DatabaseEngine engine) =>
        engine == DatabaseEngine.SqlServer ? SqlPatients : PostgreSqlPatients;
}
