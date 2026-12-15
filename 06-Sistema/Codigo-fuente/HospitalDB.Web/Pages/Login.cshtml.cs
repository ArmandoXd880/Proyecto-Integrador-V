using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace HospitalDB.Web.Pages;

[EnableRateLimiting("acceso")]
public sealed class LoginModel(DatabaseConnections connections, AccessStore accounts) : PageModel
{
    [BindProperty] public string? Nombre { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToPage("/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? clave, CancellationToken cancellation)
    {
        var engine = connections.IsConfigured(DatabaseEngine.SqlServer)
            ? DatabaseEngine.SqlServer : DatabaseEngine.PostgreSql;
        const string unavailable = "El inicio de sesión no está disponible en este momento.";
        if (!connections.IsConfigured(engine))
        {
            ModelState.AddModelError("", unavailable);
            return Page();
        }
        try
        {
            var account = await accounts.AuthenticateAsync(engine, Nombre, clave, cancellation);
            if (account is null)
            {
                ModelState.AddModelError("", "Usuario o contraseña incorrectos.");
                return Page();
            }
            await WebAccess.SignInAsync(HttpContext, engine, account);
            if (account.MustChange) return RedirectToPage("/Password");
            if (Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl!);
            return RedirectToPage("/Index");
        }
        catch (PortalDatabaseException)
        {
            ModelState.AddModelError("", unavailable);
            return Page();
        }
    }
}
