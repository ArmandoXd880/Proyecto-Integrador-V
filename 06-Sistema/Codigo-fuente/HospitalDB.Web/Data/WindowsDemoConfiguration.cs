using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace HospitalDB.Web.Data;

internal static class WindowsDemoConfiguration
{
    private const string ConfigFile = "configuracion-local.json";
    private const string PointerFile = "configuracion-activa.txt";

    public static void Apply(IConfiguration config, string projectPath)
    {
        if (!OperatingSystem.IsWindows())
            throw new InvalidOperationException("El perfil HospitalDB (demo) usa la configuración guardada en Windows.");

        var path = FindConfig(projectPath) ??
            throw new InvalidOperationException("Ejecuta 1_Preparar_bases.cmd en la carpeta de HospitalDB para guardar la conexión de la demostración.");

        DemoSettings? settings;
        byte[] bytes;
        try
        {
            settings = JsonSerializer.Deserialize<DemoSettings>(File.ReadAllText(path));
            if (settings is null || string.IsNullOrWhiteSpace(settings.InstanciaSQL) ||
                string.IsNullOrWhiteSpace(settings.UsuarioPostgres) || settings.PuertoPostgres is < 1 or > 65535 ||
                string.IsNullOrWhiteSpace(settings.ClavePostgres))
            {
                throw new InvalidOperationException("La configuración guardada está incompleta. Ejecuta 1_Preparar_bases.cmd en esa carpeta.");
            }

            if (settings.MuestraSql != "RedSierraV1")
                throw new InvalidOperationException("Abre una vez 2_Abrir_HospitalDB.cmd para preparar la nueva base de SQL Server.");

            bytes = ProtectedData.Unprotect(Convert.FromHexString(settings.ClavePostgres), null, DataProtectionScope.CurrentUser);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException)
        {
            throw new InvalidOperationException("Windows no pudo abrir la configuración de HospitalDB. Usa la misma cuenta de Windows que preparó las bases.");
        }

        try
        {
            config["ConnectionStrings:SqlServer"] = new SqlConnectionStringBuilder
            {
                DataSource = settings.InstanciaSQL,
                InitialCatalog = "HospitalDB_Demo_SQL",
                IntegratedSecurity = true,
                Encrypt = true,
                TrustServerCertificate = true,
                ConnectTimeout = 8
            }.ConnectionString;
            config["ConnectionStrings:PostgreSql"] = new NpgsqlConnectionStringBuilder
            {
                Host = "127.0.0.1",
                Port = settings.PuertoPostgres,
                Database = "hospitaldb_normalizada",
                Username = settings.UsuarioPostgres,
                Password = Encoding.Unicode.GetString(bytes),
                Timeout = 8,
                SslMode = SslMode.Prefer
            }.ConnectionString;
            config["HospitalDB:PostgreSqlSchema"] = "dbo";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static string? FindConfig(string projectPath)
    {
        for (var dir = new DirectoryInfo(projectPath); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ConfigFile);
            if (File.Exists(candidate)) return candidate;
        }

        var pointer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HospitalDB-Lunes", PointerFile);
        if (!File.Exists(pointer)) return null;
        var referenced = File.ReadAllText(pointer).Trim();
        return Path.GetFileName(referenced).Equals(ConfigFile, StringComparison.OrdinalIgnoreCase) &&
               Path.IsPathFullyQualified(referenced) && File.Exists(referenced) ? referenced : null;
    }

    private sealed record DemoSettings(string? InstanciaSQL, int PuertoPostgres, string? UsuarioPostgres,
        string? ClavePostgres, string? MuestraSql);
}
