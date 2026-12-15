using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HospitalDB.Web.Pages;

public sealed class IndexModel(PortalQueries queries) : PageModel
{
    public Overview? Overview { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellation)
    {
        if (User.IsInRole(WebAccess.PatientRole)) return RedirectToPage("/Patient");
        try
        {
            Overview = await queries.ReadOverviewAsync(DatabaseConnections.Current(User), key => User.Can(WebAccess.Read(key)), cancellation);
        }
        catch (PortalDatabaseException)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
        return Page();
    }
}
