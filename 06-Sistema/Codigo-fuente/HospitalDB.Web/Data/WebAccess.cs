using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace HospitalDB.Web.Data;

public static class WebAccess
{
    public const string EngineClaim = "hospitaldb.motor";
    public const string PermissionClaim = "hospitaldb.permiso";
    public const string CredentialClaim = "hospitaldb.credencial";
    public const string ChangePasswordClaim = "hospitaldb.cambiar_clave";
    public const string PatientRole = "Paciente";
    public const string ManageRoles = "web.usuarios.roles";
    public const string SwitchEngine = "web.sistema.motor";

    public static string Read(string module) => $"web.{module}.ver";
    public static string Create(string module) => $"web.{module}.crear";
    public static string Edit(string module) => $"web.{module}.editar";
    public static bool Can(this ClaimsPrincipal user, string permission) =>
        !user.IsInRole(PatientRole) && !user.HasClaim(ChangePasswordClaim, "1") && user.HasClaim(PermissionClaim, permission);
    public static int UserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);
    private static string CredentialStamp(Account account)
    {
        var revision = account.LastStatusChange == 0 ? account.Hash : $"{account.Hash}:{account.LastStatusChange}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(revision)));
    }

    public static bool HasCurrentCredentials(this ClaimsPrincipal principal, Account account) =>
        principal.HasClaim(CredentialClaim, CredentialStamp(account));

    public static ClaimsPrincipal Principal(DatabaseEngine engine, Account account)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()), new(ClaimTypes.Name, account.Name),
            new(ClaimTypes.Role, account.Role.Equals(PatientRole, StringComparison.OrdinalIgnoreCase) ? PatientRole : account.Role), new(EngineClaim, engine.ToString()),
            new(CredentialClaim, CredentialStamp(account))
        };
        if (account.MustChange)
            claims.Add(new(ChangePasswordClaim, "1"));
        else
            claims.AddRange(account.Permissions.Select(key => new Claim(PermissionClaim, key)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static Task SignInAsync(HttpContext http, DatabaseEngine engine, Account account) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Principal(engine, account));
}

public sealed class DatabaseCookieEvents(AccessStore accounts) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal!;
        if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            context.RejectPrincipal();
            return;
        }

        var engine = DatabaseConnections.Current(principal);
        try
        {
            var account = await accounts.FindByIdAsync(engine, id, context.HttpContext.RequestAborted);
            if (account is not null && principal.HasCurrentCredentials(account))
            {
                context.ReplacePrincipal(WebAccess.Principal(engine, account));
                return;
            }

            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
        }
        catch (PortalDatabaseException)
        {
            context.RejectPrincipal();
        }
    }
}
