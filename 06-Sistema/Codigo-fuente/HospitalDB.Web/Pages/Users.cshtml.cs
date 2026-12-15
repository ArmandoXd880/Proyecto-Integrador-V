using System.ComponentModel.DataAnnotations;
using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HospitalDB.Web.Pages;

public sealed record AccountDraft(string? Name, int RoleId, string? Email, int? EmployeeId, int? PatientId);

public sealed class UsersModel(AccessStore store) : PageModel
{
    public IReadOnlyList<UserRole> Users { get; private set; } = [];
    public IReadOnlyList<RoleChoice> Roles { get; private set; } = [];
    public DatabaseEngine Engine => DatabaseConnections.Current(User);
    public bool Inactive { get; private set; }
    public bool SuspensionAvailable { get; private set; }
    public AccountPeople People { get; private set; } = new([], [], false);
    public AccountDraft Draft { get; private set; } = new(null, 0, null, null, null);
    public string? CreateError { get; private set; }
    [TempData] public string? Message { get; set; }
    [TempData] public bool Error { get; set; }

    public async Task<IActionResult> OnGetAsync(bool inactivos, CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.ManageRoles)) return Forbid();
        Inactive = inactivos;
        try { await LoadAsync(cancellation); }
        catch (PortalDatabaseException)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            Message = "No se pudieron consultar las cuentas.";
            Error = true;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostStatusAsync(int id, string motor, AccountState? anterior, AccountState? nuevo, string? version,
        CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.ManageRoles)) return Forbid();
        if (!ModelState.IsValid || id <= 0 || id == User.UserId() || Engine.ToString() != motor
            || anterior is not { } previous || nuevo is not { } next || !AllowedTransition(previous, next)
            || !ActiveStatus.TryReadVersion(version, out var modified))
            return BadRequest();
        try
        {
            var result = await store.SetStatusAsync(Engine, User.UserId(), id, previous, next, modified, cancellation);
            Error = result != AccountStatusResult.Saved;
            Message = (result, next) switch
            {
                (AccountStatusResult.Saved, AccountState.Active) => "Cuenta reactivada.",
                (AccountStatusResult.Saved, AccountState.Suspended) => "Cuenta suspendida.",
                (AccountStatusResult.Saved, AccountState.Deactivated) => "Cuenta dada de baja.",
                (AccountStatusResult.SuspensionUnavailable, _) => "Ejecuta preparar-permisos en esta base para habilitar la suspensión.",
                _ => "La cuenta cambió o el permiso dejó de estar disponible."
            };
        }
        catch (PortalDatabaseException)
        {
            Error = true;
            Message = "No se pudo cambiar el estado de la cuenta. Vuelve a consultar el listado.";
        }
        return RedirectToPage(new { inactivos = previous != AccountState.Active });
    }

    private static bool AllowedTransition(AccountState previous, AccountState next) => (previous, next) switch
    {
        (AccountState.Active, AccountState.Suspended or AccountState.Deactivated) => true,
        (AccountState.Suspended, AccountState.Active or AccountState.Deactivated) => true,
        (AccountState.Deactivated, AccountState.Active) => true,
        _ => false
    };

    public async Task<IActionResult> OnPostAsync(int id, int? anterior, int? nuevo, string motor, CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.ManageRoles)) return Forbid();
        if (!ModelState.IsValid || id <= 0 || id == User.UserId() || Engine.ToString() != motor)
            return BadRequest();
        try
        {
            var saved = await store.ChangeRoleAsync(Engine, User.UserId(), id, anterior, nuevo, cancellation);
            Error = !saved;
            Message = saved ? "Rol actualizado en la base seleccionada."
                : "No se guardó el rol. Revisa la cuenta y el rol vigentes. El rol Paciente requiere un expediente activo vinculado.";
        }
        catch (PortalDatabaseException)
        {
            Error = true;
            Message = "No se pudo guardar la reasignación. Revisa la conexión y vuelve a cargar las cuentas.";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCreateAsync(string? nombre, int rol, string? clave, string? confirmar,
        string? correo, int? empleadoId, int? pacienteId, string motor, CancellationToken cancellation)
    {
        if (!User.Can(WebAccess.ManageRoles)) return Forbid();
        if (Engine.ToString() != motor) return BadRequest();

        nombre = nombre?.Trim();
        correo = string.IsNullOrWhiteSpace(correo) ? null : correo.Trim();
        Draft = new(nombre, rol, correo, empleadoId, pacienteId);

        try
        {
            await LoadAsync(cancellation);
            var role = Roles.FirstOrDefault(item => item.Id == rol);
            if (!ModelState.IsValid || !AccessStore.ValidUserName(nombre) || role is null
                || !AccessStore.ValidNewPassword(clave) || clave != confirmar)
                CreateError = "Revisa el usuario, el rol y la contraseña temporal. Usa 12 caracteres como mínimo y confirma que las dos contraseñas coincidan.";
            else if (correo is not null && (correo.Length > 150 || !new EmailAddressAttribute().IsValid(correo)))
                CreateError = "Captura un correo válido de hasta 150 caracteres.";
            else if (empleadoId is not null && !People.Employees.Any(person => person.Id == empleadoId))
                CreateError = "Selecciona un empleado activo.";
            else if (role.Name.Equals(WebAccess.PatientRole, StringComparison.OrdinalIgnoreCase)
                && (empleadoId is not null || !People.Patients.Any(person => person.Id == pacienteId)))
                CreateError = "El rol Paciente requiere un paciente activo sin cuenta y admite únicamente ese vínculo.";
            else if (!role.Name.Equals(WebAccess.PatientRole, StringComparison.OrdinalIgnoreCase) && pacienteId is not null)
                CreateError = "Selecciona el rol Paciente para vincular un expediente.";
            else
            {
                var saved = await store.CreateAsync(Engine, User.UserId(), nombre!, rol, clave!, correo, empleadoId, pacienteId, cancellation);
                if (saved)
                {
                    Error = false;
                    Message = "Cuenta creada. Su titular cambiará la contraseña al iniciar sesión.";
                    return RedirectToPage();
                }
                CreateError = "No se pudo crear la cuenta. Revisa si el usuario ya existe o si el rol y la persona siguen disponibles.";
            }
        }
        catch (PortalDatabaseException)
        {
            CreateError = "No se pudo crear la cuenta. Revisa la conexión y vuelve a cargar el listado.";
        }
        return Page();
    }

    private async Task LoadAsync(CancellationToken cancellation)
    {
        (Users, Roles, SuspensionAvailable) = await store.ListAsync(Engine, !Inactive, cancellation);
        if (!Inactive && Roles.Count > 0)
            People = await store.PeopleAsync(Engine, cancellation);
    }
}
