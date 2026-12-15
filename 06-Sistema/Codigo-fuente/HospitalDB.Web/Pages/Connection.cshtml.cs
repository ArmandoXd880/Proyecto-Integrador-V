using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace HospitalDB.Web.Pages;

[EnableRateLimiting("acceso")]
public sealed class ConnectionModel(DatabaseConnections connections, PortalQueries queries, AccessStore accounts) : PageModel
{
    public DatabaseEngine ActiveEngine => DatabaseConnections.Current(User);
    public (string Database, string ServerVersion)? ActiveConnection { get; private set; }
    public bool ConfigurationAvailable(DatabaseEngine engine) => connections.IsConfigured(engine);
    [TempData] public string? Feedback { get; set; }
    [TempData] public bool FeedbackError { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.SwitchEngine)) return Forbid();
        try { ActiveConnection = await queries.VerifyAsync(ActiveEngine, cancellation); }
        catch (PortalDatabaseException) { }
        return Page();
    }

    public async Task<IActionResult> OnPostSelectAsync(string motor, string? nombre, string? clave, CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.SwitchEngine)) return Forbid();
        var engine = DatabaseConnections.Parse(motor);
        if (engine is null) return BadRequest();
        var name = DatabaseConnections.Name(engine.Value);
        if (!ConfigurationAvailable(engine.Value))
        {
            Feedback = $"{name} está sin configurar. Agrega su cadena de conexión en los secretos del proyecto HospitalDB.Web.";
            FeedbackError = true;
            return RedirectToPage();
        }
        try
        {
            (string Database, string ServerVersion) target;
            if (engine != ActiveEngine)
            {
                var account = await accounts.AuthenticateAsync(engine.Value, nombre, clave, cancellation);
                if (account is null)
                {
                    Feedback = $"Usuario o contraseña incorrectos en {name}.";
                    FeedbackError = true;
                    return RedirectToPage();
                }

                target = await queries.VerifyAsync(engine.Value, cancellation);
                await WebAccess.SignInAsync(HttpContext, engine.Value, account);
                if (account.MustChange) return RedirectToPage("/Password");
                if (!account.Permissions.Contains(WebAccess.SwitchEngine)) return RedirectToPage("/Index");
            }
            else
            {
                target = await queries.VerifyAsync(engine.Value, cancellation);
            }

            Feedback = $"Conexión verificada. Estás consultando {target.Database} en {name}.";
            FeedbackError = false;
        }
        catch (PortalDatabaseException error)
        {
            Feedback = DatabaseConnections.FailureMessage(engine.Value, error);
            FeedbackError = true;
        }
        return RedirectToPage();
    }
}
