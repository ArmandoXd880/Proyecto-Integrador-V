using System.Data;

namespace HospitalDB.Web.Data;

public sealed record Choice(string Value, string Label, int? HospitalId = null);
public sealed record Field(string Key, string Label, DbType Type, bool Required = false,
    int MaxLength = 0, string? OptionsSql = null, Choice[]? Options = null, string? Initial = null,
    bool CreateOnly = false, string? Group = null);
public sealed record RecordForm(Field[] Fields);

public static class RecordForms
{
    private const string Patients = "SELECT paciente_id, CONCAT(nombre, ' ', apellido_paterno) FROM {schema}.pacientes WHERE activo = {true} ORDER BY apellido_paterno, nombre";
    private const string Doctors = """
        SELECT d.doctor_id, CONCAT(e.nombre, ' ', e.apellido_paterno)
        FROM {schema}.doctores d JOIN {schema}.empleados e ON e.empleado_id = d.empleado_id
        WHERE d.activo = {true} AND e.activo = {true} ORDER BY e.apellido_paterno, e.nombre
        """;
    private const string Accounts = """
        SELECT a.cuenta_paciente_id, CONCAT('Cuenta ', a.cuenta_paciente_id, ' · ', p.nombre, ' ', p.apellido_paterno)
        FROM {schema}.cuentas_pacientes a JOIN {schema}.pacientes p ON p.paciente_id = a.paciente_id
        WHERE a.activo = {true} AND p.activo = {true} ORDER BY a.cuenta_paciente_id
        """;
    private const string Admissions = """
        SELECT a.admision_id, CONCAT('Admisión ', a.admision_id, ' · ', p.nombre, ' ', p.apellido_paterno)
        FROM {schema}.admisiones a
        JOIN {schema}.expedientes_clinicos ex ON ex.expediente_id = a.expediente_id
        JOIN {schema}.pacientes p ON p.paciente_id = ex.paciente_id
        WHERE a.activo = {true} AND p.activo = {true} ORDER BY a.admision_id DESC
        """;
    private const string Departments = """
        SELECT d.departamento_id, CONCAT(d.nombre_departamento, ' · ', h.nombre_hospital), d.hospital_id
        FROM {schema}.departamentos_rh d JOIN {schema}.hospitales h ON h.hospital_id = d.hospital_id
        WHERE d.activo = {true} AND h.activo = {true}
        ORDER BY h.nombre_hospital, d.nombre_departamento
        """;
    private const string Cities = """
        SELECT c.ciudad_id, CONCAT(c.nombre_ciudad, ', ', e.nombre_estado, ', ', p.nombre_pais)
        FROM {schema}.ciudades c JOIN {schema}.estados e ON e.estado_id = c.estado_id
        JOIN {schema}.paises p ON p.pais_id = e.pais_id
        WHERE c.activo = {true} ORDER BY c.nombre_ciudad, e.nombre_estado, p.nombre_pais
        """;
    private const string Nationalities = """
        SELECT pais_id, COALESCE(NULLIF(nacionalidad, ''), nombre_pais)
        FROM {schema}.paises WHERE activo = {true}
        ORDER BY COALESCE(NULLIF(nacionalidad, ''), nombre_pais), pais_id
        """;

    private static Field Text(string key, string label, int length, bool required = false) =>
        new(key, label, DbType.String, required, length);
    private static Field Date(string key, string label, bool required = true, bool withTime = true) =>
        new(key, label, withTime ? DbType.DateTime2 : DbType.Date, required);
    private static string Catalog(string table, string id, string label = "nombre") =>
        $"SELECT {id}, {label} FROM {{schema}}.{table} WHERE activo = {{true}} ORDER BY {label}, {id}";
    private static Field Select(string key, string label, string sql, bool required = true, bool createOnly = false) =>
        new(key, label, DbType.Int32, required, OptionsSql: sql, CreateOnly: createOnly);
    private static Field[] PersonalDetails(bool dateRequired) =>
    [
        Text("nombre", "Nombre", 100, true) with { Group = "Datos personales" },
        Text("apellido_paterno", "Apellido paterno", 100, true),
        Text("apellido_materno", "Apellido materno", 100),
        Date("fecha_nacimiento", "Fecha de nacimiento", dateRequired, withTime: false),
        Select("genero_id", "Género", Catalog("generos", "genero_id", "nombre_genero"), false)
    ];

    private static Field[] Contact =>
    [
        Text("telefono", "Teléfono", 20) with { Group = "Contacto y domicilio" },
        Text("correo", "Correo electrónico", 150),
        Text("direccion", "Dirección", 250)
    ];

    private static Field[] Identification =>
    [
        Text("curp", "CURP", 18) with { Group = "Identificación" },
        Text("rfc", "RFC", 13),
        Text("tipo_identificacion", "Tipo de identificación", 50),
        Text("numero_identificacion", "Número de identificación", 50)
    ];

    public static readonly IReadOnlyDictionary<string, RecordForm> ByModule = new Dictionary<string, RecordForm>
    {
        ["pacientes"] = new([
            .. PersonalDetails(dateRequired: true),
            Select("estado_civil_id", "Estado civil", Catalog("estados_civiles", "estado_civil_id"), false),
            Select("pais_nacionalidad_id", "Nacionalidad", Nationalities, false),
            Select("ocupacion_id", "Ocupación", Catalog("ocupaciones", "ocupacion_id"), false),
            Select("tipo_sangre_id", "Tipo de sangre", Catalog("tipos_sangre", "tipo_sangre_id", "tipo"), false)
                with { Group = "Datos clínicos" },
            .. Contact,
            Select("ciudad_id", "Ciudad de residencia", Cities, false),
            .. Identification]),
        ["recursos-humanos"] = new([
            .. PersonalDetails(dateRequired: false),
            Select("hospital_id", "Hospital", Catalog("hospitales", "hospital_id", "nombre_hospital"))
                with { Group = "Datos laborales" },
            Select("departamento_id", "Departamento", Departments, false),
            Select("puesto_id", "Puesto", Catalog("puestos", "puesto_id", "nombre_puesto"), false),
            Date("fecha_ingreso", "Fecha de ingreso laboral", false, withTime: false),
            .. Contact,
            .. Identification]),
        ["citas"] = new([
            Select("paciente_id", "Paciente", Patients), Select("doctor_id", "Médico", Doctors),
            Select("hospital_id", "Sede", Catalog("hospitales", "hospital_id", "nombre_hospital")),
            Select("consultorio_id", "Consultorio", Catalog("consultorios", "consultorio_id", "numero_consultorio"), false),
            Select("tipo_cita_id", "Tipo de cita", Catalog("tipos_cita", "tipo_cita_id")),
            Select("estatus_cita_id", "Estado", Catalog("estatus_citas", "estatus_cita_id")),
            Date("fecha_hora", "Fecha y hora"), new("duracion_minutos", "Duración en minutos", DbType.Int32, Initial: "30"),
            Text("motivo", "Motivo", 250)]),
        ["hospitalizaciones"] = new([
            Select("admision_id", "Admisión", Admissions), Select("doctor_id", "Médico", Doctors),
            Select("cama_id", "Cama", Catalog("camas", "cama_id", "numero_cama")),
            Date("fecha_ingreso", "Ingreso"), Date("fecha_egreso", "Egreso", false),
            Text("diagnostico_ingreso", "Diagnóstico de ingreso", 300)]),
        ["laboratorio"] = new([
            Select("paciente_id", "Paciente", Patients), Select("doctor_id", "Médico", Doctors),
            Select("tipo_estudio_lab_id", "Estudio", Catalog("tipos_estudio_laboratorio", "tipo_estudio_lab_id")),
            Date("fecha_solicitud", "Fecha de solicitud"), Date("fecha_toma_muestra", "Toma de muestra", false),
            new("estatus", "Estado", DbType.String, true, 20, Options: [
                new("pendiente", "Pendiente"), new("en_proceso", "En proceso"),
                new("completado", "Completado"), new("cancelado", "Cancelado")], Initial: "pendiente")]),
        ["farmacia"] = new([
            Text("nombre_comercial", "Medicamento", 150, true), Text("nombre_generico", "Nombre genérico", 150, true),
            Select("categoria_medicamento_id", "Categoría", Catalog("categorias_medicamentos", "categoria_medicamento_id"), false),
            Select("laboratorio_farmaceutico_id", "Laboratorio", Catalog("laboratorios_farmaceuticos", "laboratorio_farmaceutico_id"), false),
            Text("via_administracion", "Vía de administración", 50),
            new("requiere_receta", "Requiere receta", DbType.Boolean, true, Options: [new("true", "Sí"), new("false", "No")], Initial: "true"),
            new("controlado", "Medicamento controlado", DbType.Boolean, true, Options: [new("true","Sí"), new("false","No")], Initial: "false"),
            Text("descripcion", "Descripción", 300)]),
        ["facturacion"] = new([
            Select("cuenta_paciente_id", "Cuenta del paciente", Accounts, createOnly: true),
            Text("folio_fiscal", "Folio fiscal", 50), Date("fecha_emision", "Fecha de emisión"),
            new("impuestos", "Impuestos (MXN)", DbType.Decimal, Required: true, Initial: "0.00"),
            new("estatus", "Estado", DbType.String, true, 20, Options: [
                new("emitida", "Emitida"), new("parcial", "Parcial"), new("pagada", "Pagada"),
                new("cancelada", "Cancelada")], Initial: "emitida")])
    };
}
