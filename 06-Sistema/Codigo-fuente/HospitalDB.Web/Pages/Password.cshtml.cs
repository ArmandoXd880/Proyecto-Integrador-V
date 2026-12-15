using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace HospitalDB.Web.Pages;

[EnableRateLimiting("acceso")]
public sealed class PasswordModel(AccessStore accounts) : PageModel
{
    public async Task<IActionResult> OnPostAsync(string? actual, string? nueva, string? confirmar, CancellationToken cancellation)
    {
        var engine = DatabaseConnections.Current(User);
        if (!AccessStore.ValidNewPassword(nueva) || nueva != confirmar || actual == nueva)
        {
            ModelState.AddModelError("", "La nueva contraseña debe ser distinta, tener al menos 12 caracteres, ocupar hasta 72 bytes y coincidir con la confirmación.");
            return Page();
        }
        try
        {
            if (!await accounts.SetPasswordAsync(engine, User.UserId(), actual, nueva, cancellation))
            {
                ModelState.AddModelError("", "No se pudo verificar la contraseña actual.");
                return Page();
            }
            var account = await accounts.FindByIdAsync(engine, User.UserId(), cancellation);
            if (account is null) return RedirectToPage("/Login");
            await WebAccess.SignInAsync(HttpContext, engine, account);
            return RedirectToPage("/Index");
        }
        catch (PortalDatabaseException)
        {
            ModelState.AddModelError("", "La base de datos no respondió. Vuelve a consultar tu cuenta.");
            return Page();
        }
    }
}
