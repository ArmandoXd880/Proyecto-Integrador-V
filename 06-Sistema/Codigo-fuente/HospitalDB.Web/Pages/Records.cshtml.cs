using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HospitalDB.Web.Pages;

public sealed class RecordsModel(PortalQueries queries) : PageModel
{
    public Module Section { get; private set; } = null!;
    public QueryPage? Result { get; private set; }
    public string Search { get; private set; } = "";
    public int CurrentPage { get; private set; } = 1;
    public bool Inactive { get; private set; }

    public async Task<IActionResult> OnGetAsync(string module, string? buscar, int? pagina, bool inactivos, CancellationToken cancellation)
    {
        var section = Modules.All.FirstOrDefault(item => item.Key == module);
        if (section is null)
        {
            return NotFound();
        }

        if (!User.Can(WebAccess.Read(section.Key))) return Forbid();
        if (inactivos && !User.Can(WebAccess.ManageRoles)) return Forbid();
        Section = section;
        Inactive = inactivos;
        Search = (buscar ?? "").Trim();
        if (Search.Length > 120)
        {
            Search = Search[..120];
        }
        CurrentPage = Math.Clamp(pagina ?? 1, 1, int.MaxValue / PortalQueries.PageSize);
        try
        {
            Result = await queries.ReadAsync(
                DatabaseConnections.Current(User), section, Search, CurrentPage, !Inactive, cancellation);
        }
        catch (PortalDatabaseException)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
        return Page();
    }
}
