using System.Globalization;

namespace HospitalDB.Web.Data;

public static class ActiveStatus
{
    public const string SameVersion =
        "(fecha_modificacion = @modified OR (fecha_modificacion IS NULL AND @modified IS NULL))";

    public static string Version(DateTime? modified) =>
        modified?.ToString("O", CultureInfo.InvariantCulture) ?? "-";

    public static bool TryReadVersion(string? token, out DateTime? modified)
    {
        modified = null;
        if (token == "-") return true;
        if (!DateTime.TryParseExact(token, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return false;
        modified = date;
        return true;
    }
}
