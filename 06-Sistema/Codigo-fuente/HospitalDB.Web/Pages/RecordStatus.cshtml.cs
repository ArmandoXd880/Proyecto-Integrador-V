using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace HospitalDB.Web.Pages;

public sealed class RecordStatusModel(PortalQueries queries, RecordWrites writer) : PageModel
{
    public Module Section { get; private set; } = null!;
    public RecordStatus Record { get; private set; } = null!;
    public DatabaseEngine Engine => DatabaseConnections.Current(User);
    public bool Reactivate { get; private set; }

    public async Task<IActionResult> OnGetAsync(string module, int id, string motor, bool reactivar, CancellationToken cancellation)
    {
        var error = Check(module, id, motor);
        if (error is not null) return error;
        try
        {
            var record = await queries.ReadStatusAsync(Engine, Section, id, !reactivar, cancellation);
            if (record is null) return NotFound();
            Record = record;
            Reactivate = reactivar;
            return Page();
        }
        catch (PortalDatabaseException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    public async Task<IActionResult> OnPostAsync(string module, int id, string motor, bool reactivar, string? version,
        CancellationToken cancellation)
    {
        var error = Check(module, id, motor);
        if (error is not null) return error;
        if (!ModelState.IsValid || !ActiveStatus.TryReadVersion(version, out var modified)) return BadRequest();
        try
        {
            var saved = await writer.SetActiveAsync(Engine, Section, id, User.UserId(), reactivar, modified, cancellation);
            TempData["RegistroAviso"] = saved
                ? (reactivar ? "Registro reactivado." : "Registro dado de baja.")
                : "El registro cambió o el permiso dejó de estar disponible. Revisa el listado.";
        }
        catch (PortalDatabaseException databaseError)
        {
            var activePayments = databaseError.InnerException is SqlException { Number: 51127 }
                || databaseError.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation } postgres
                    && postgres.MessageText.StartsWith("51127:", StringComparison.Ordinal);
            TempData["RegistroAviso"] = activePayments
                ? "La factura tiene pagos activos. Revisa el estado de los pagos antes de darla de baja."
                : "No se pudo cambiar el estado. Revisa la conexión y las relaciones del registro.";
        }
        return RedirectToPage("/Records", new { module, inactivos = reactivar });
    }

    private IActionResult? Check(string module, int id, string motor)
    {
        var section = Modules.All.FirstOrDefault(item => item.Key == module);
        if (section is null || id <= 0) return NotFound();
        if (!User.Can(WebAccess.Read(section.Key)) || !User.Can(WebAccess.ManageRoles)) return Forbid();
        if (Engine.ToString() != motor)
        {
            TempData["RegistroAviso"] = "El motor cambió. Abre el registro en la base activa.";
            return RedirectToPage("/Records", new { module });
        }
        Section = section;
        return null;
    }
}
