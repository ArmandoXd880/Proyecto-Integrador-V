using System.Data;
using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HospitalDB.Web.Pages;

public sealed record PersonalAppointment(DateTime Date, string Hospital, string Status);

public sealed class PatientModel(DatabaseConnections connections) : PageModel
{
    public string? PatientName { get; private set; }
    public List<PersonalAppointment> Appointments { get; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellation)
    {
        if (!User.IsInRole(WebAccess.PatientRole)) return Forbid();

        var engine = DatabaseConnections.Current(User);
        var userId = User.UserId();
        const string sql = """
            SELECT CONCAT(p.nombre, ' ', p.apellido_paterno), c.fecha_hora, h.nombre_hospital, s.nombre
            FROM {schema}.usuarios u
            JOIN {schema}.roles r ON r.rol_id = u.rol_id AND r.activo = {true}
            JOIN {schema}.pacientes p ON p.paciente_id = u.paciente_portal_id AND p.activo = {true}
            LEFT JOIN {schema}.citas c ON c.paciente_id = p.paciente_id AND c.activo = {true}
            LEFT JOIN {schema}.hospitales h ON h.hospital_id = c.hospital_id
            LEFT JOIN {schema}.estatus_citas s ON s.estatus_cita_id = c.estatus_cita_id
            WHERE u.usuario_id = @user AND u.activo = {true} AND LOWER(r.nombre_rol) = LOWER(@role)
            ORDER BY c.fecha_hora DESC, c.cita_id DESC
            """;
        try
        {
            await connections.ExecuteAsync(engine, async db =>
            {
                await using var command = connections.Command(db, engine, sql, null,
                    new("user", DbType.Int32, userId), new("role", DbType.String, WebAccess.PatientRole));
                await using var rows = await command.ExecuteReaderAsync(cancellation);
                while (await rows.ReadAsync(cancellation))
                {
                    PatientName = rows.GetString(0);
                    if (!rows.IsDBNull(1))
                        Appointments.Add(new(rows.GetDateTime(1), rows.GetString(2), rows.GetString(3)));
                }
                return true;
            }, cancellation);
        }
        catch (PortalDatabaseException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return Page();
    }
}
