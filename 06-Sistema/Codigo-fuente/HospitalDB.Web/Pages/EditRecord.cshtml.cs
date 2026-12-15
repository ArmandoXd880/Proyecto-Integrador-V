using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Globalization;
using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HospitalDB.Web.Pages;

public sealed class EditRecordModel(RecordWrites writer) : PageModel
{
    public Module Section { get; private set; } = null!;
    public RecordForm Form { get; private set; } = null!;
    public int? RowId { get; private set; }
    public DatabaseEngine Engine => DatabaseConnections.Current(User);
    public Dictionary<string, List<Choice>> Choices { get; private set; } = [];
    private IReadOnlyDictionary<string, string>? originalValues;
    [BindProperty] public Dictionary<string, string?> Values { get; set; } = [];
    [BindProperty] public string? Version { get; set; }
    [BindProperty] public string? Motor { get; set; }

    public async Task<IActionResult> OnGetAsync(string module, int? id, CancellationToken cancellation)
    {
        var error = AuthorizeModule(module, id);
        if (error is not null) return error;
        try
        {
            if (id is null)
            {
                foreach (var field in Form.Fields)
                {
                    var value = field.Initial;
                    if (field.Type == DbType.DateTime2)
                        value = field.Required ? DateTime.Now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) : null;
                    Values[field.Key] = value;
                }
            }
            else
            {
                var row = await writer.OpenAsync(Engine, Section, Form, id.Value, cancellation);
                if (row is null) return NotFound();
                Values = row.Values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);
                originalValues = row.Values;
                Version = row.Version;
            }
            Motor = Engine.ToString();
            Choices = await writer.OptionsAsync(Engine, Form, cancellation);
            return Page();
        }
        catch (PortalDatabaseException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    public async Task<IActionResult> OnPostAsync(string module, int? id, CancellationToken cancellation)
    {
        var error = AuthorizeModule(module, id);
        if (error is not null) return error;
        if (Motor != Engine.ToString())
        {
            TempData["RegistroAviso"] = "El motor de datos cambió. Abre el formulario en el motor activo.";
            return RedirectToPage("/Records", new { module });
        }

        try
        {
            RecordInput? previous = null;
            if (id is not null)
            {
                previous = await writer.OpenAsync(Engine, Section, Form, id.Value, cancellation);
                if (previous is null) return NotFound();
                originalValues = previous.Values;
                if (previous.Version != Version)
                {
                    TempData["RegistroAviso"] = "El registro cambió en otra sesión. Revisa los datos actualizados antes de editarlo.";
                    return RedirectToPage("/Records", new { module });
                }
            }
            Choices = await writer.OptionsAsync(Engine, Form, cancellation);
            var input = new List<SqlValue>();
            foreach (var field in Form.Fields)
            {
                if (id is not null && field.CreateOnly) continue;
                var raw = Values.GetValueOrDefault(field.Key, originalValues?.GetValueOrDefault(field.Key))?.Trim();
                var unchanged = IsOriginal(field.Key, raw);
                if (string.IsNullOrEmpty(raw))
                {
                    if (field.Required) ModelState.AddModelError("", $"Completa «{field.Label}».");
                    input.Add(new(field.Key, field.Type, null));
                    continue;
                }
                if (Choices.TryGetValue(field.Key, out var choices) && !unchanged && choices.All(option => option.Value != raw))
                {
                    ModelState.AddModelError("", $"Selecciona una opción válida para «{field.Label}».");
                    continue;
                }

                var value = Parse(field, raw);
                if (value is null)
                    ModelState.AddModelError("", $"Revisa el valor de «{field.Label}».");
                input.Add(new(field.Key, field.Type, value));
            }
            if (!ModelState.IsValid) return Page();
            ValidateRelatedFields(input.ToDictionary(value => value.Name, value => value.Value));
            if (!ModelState.IsValid) return Page();

            var permission = id is null ? WebAccess.Create(module) : WebAccess.Edit(module);
            var saved = await writer.SaveAsync(Engine, Section, Form, id, Version, User.UserId(), permission, input, cancellation);
            TempData["RegistroAviso"] = saved ? $"Registro guardado en {DatabaseConnections.Name(Engine)}."
                : "El registro cambió o el permiso dejó de estar disponible. Revisa los datos actualizados.";
            return RedirectToPage("/Records", new { module });
        }
        catch (PortalDatabaseException)
        {
            ModelState.AddModelError("", "La base rechazó el cambio. Revisa las relaciones, las fechas y la disponibilidad del registro.");
            return Page();
        }
    }

    public string DisplayValue(string key) => Values.GetValueOrDefault(key, originalValues?.GetValueOrDefault(key)) ?? "";

    public bool IsOriginal(string key, string? value) =>
        originalValues is not null && string.Equals(originalValues.GetValueOrDefault(key), value, StringComparison.Ordinal);

    private void ValidateRelatedFields(IReadOnlyDictionary<string, object?> input)
    {
        if (input.GetValueOrDefault("fecha_nacimiento") is DateTime birth && birth > DateTime.Today)
            ModelState.AddModelError("", "La fecha de nacimiento no puede ser posterior a hoy.");

        if (Section.Table == "empleados")
        {
            ValidateDateOrder(input, "fecha_nacimiento", "fecha_ingreso",
                "La fecha de ingreso laboral no puede ser anterior a la fecha de nacimiento.");
            if (input.GetValueOrDefault("departamento_id") is int department && input.GetValueOrDefault("hospital_id") is int hospital
                && Choices["departamento_id"].Find(choice => choice.Value == department.ToString(CultureInfo.InvariantCulture))?.HospitalId is int parent
                && parent != hospital)
                ModelState.AddModelError("", "El departamento debe pertenecer al hospital seleccionado.");
        }

        if (Section.Table is "pacientes" or "empleados")
        {
            var kind = input.GetValueOrDefault("tipo_identificacion") as string;
            var number = input.GetValueOrDefault("numero_identificacion") as string;
            if ((kind is null) != (number is null)
                && !(IsOriginal("tipo_identificacion", kind ?? "") && IsOriginal("numero_identificacion", number ?? "")))
                ModelState.AddModelError("", "Captura el tipo y número de identificación juntos.");
        }

        if (Section.Table == "hospitalizaciones")
            ValidateDateOrder(input, "fecha_ingreso", "fecha_egreso",
                "La fecha de egreso no puede ser anterior a la fecha de ingreso.");
        if (Section.Table == "estudios_laboratorio")
            ValidateDateOrder(input, "fecha_solicitud", "fecha_toma_muestra",
                "La toma de muestra no puede ser anterior a la solicitud.");
    }

    private void ValidateDateOrder(IReadOnlyDictionary<string, object?> input, string first, string last, string message)
    {
        if (input.GetValueOrDefault(first) is DateTime start && input.GetValueOrDefault(last) is DateTime end && end < start)
            ModelState.AddModelError("", message);
    }

    private IActionResult? AuthorizeModule(string module, int? id)
    {
        var section = Modules.All.FirstOrDefault(item => item.Key == module);
        if (section is null || id <= 0 || !RecordForms.ByModule.TryGetValue(module, out var form)) return NotFound();
        var permission = id is null ? WebAccess.Create(module) : WebAccess.Edit(module);
        if (!User.Can(WebAccess.Read(module)) || !User.Can(permission)) return Forbid();
        Section = section;
        Form = form;
        RowId = id;
        return null;
    }

    private static object? Parse(Field field, string raw)
    {
        return field.Type switch
        {
            DbType.String when raw.Length <= field.MaxLength &&
                (field.Key != "correo" || new EmailAddressAttribute().IsValid(raw)) => raw,
            DbType.Int32 when int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 => id,
            DbType.Decimal when decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                && amount is >= 0 and <= 9999999999.99m && amount == decimal.Round(amount, 2) => amount,
            DbType.Boolean when bool.TryParse(raw, out var flag) => flag,
            DbType.Date when DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date,
            DbType.DateTime2 when DateTime.TryParseExact(raw, ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamp) => stamp,
            _ => null
        };
    }
}
