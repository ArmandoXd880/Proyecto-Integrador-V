namespace HospitalDB.Web.Data;

public enum CellKind { Text, Id, DateTime, Money, Status, Boolean }

public sealed record Column(string Heading, string Missing = "No registrado", CellKind Kind = CellKind.Text);

public sealed record Module(
    string Key, string Title, string Description, string SearchHint,
    string Table, string Id, string Projection, string Tables, string SearchField, IReadOnlyList<Column> Columns)
{
    public string Query => QueryFor(active: true);
    public string QueryFor(bool active) =>
        $"SELECT {Projection} FROM {Tables} WHERE m.activo = {(active ? "{true}" : "{false}")}";
}

public static class Modules
{
    private static string FullName(string alias) =>
        $"LTRIM(RTRIM(CONCAT({alias}.nombre, ' ', {alias}.apellido_paterno, ' ', COALESCE({alias}.apellido_materno, ''))))";

    private static readonly string PatientName = FullName("p");
    private static readonly string EmployeeName = FullName("e");
    private static readonly string DirectoryName = FullName("m");

    public static readonly Module Patients = new(
        "pacientes", "Pacientes", "Directorio de pacientes registrados.", "Nombre, correo u ocupación",
        "pacientes", "paciente_id",
        $"m.paciente_id, {DirectoryName}, m.correo, o.nombre",
        "{schema}.pacientes m LEFT JOIN {schema}.ocupaciones o ON o.ocupacion_id = m.ocupacion_id",
        $"CONCAT({DirectoryName}, ' ', COALESCE(m.correo, ''), ' ', COALESCE(o.nombre, ''))",
        [new("ID", Kind: CellKind.Id), new("Paciente"), new("Correo", "Sin correo registrado"),
         new("Ocupación", "No registrada")]);

    public static readonly Module Appointments = new(
        "citas", "Agenda", "Citas de consulta externa por paciente, sede y consultorio.", "Paciente, sede o estado",
        "citas", "cita_id",
        $"m.cita_id, m.fecha_hora, {PatientName}, h.nombre_hospital, {EmployeeName}, c.numero_consultorio, s.nombre",
        """
        {schema}.citas m
        JOIN {schema}.pacientes p ON p.paciente_id = m.paciente_id
        JOIN {schema}.hospitales h ON h.hospital_id = m.hospital_id
        JOIN {schema}.doctores d ON d.doctor_id = m.doctor_id
        JOIN {schema}.empleados e ON e.empleado_id = d.empleado_id
        JOIN {schema}.estatus_citas s ON s.estatus_cita_id = m.estatus_cita_id
        LEFT JOIN {schema}.consultorios c ON c.consultorio_id = m.consultorio_id
        """,
        $"CONCAT({PatientName}, ' ', h.nombre_hospital, ' ', s.nombre)",
        [new("ID", Kind: CellKind.Id), new("Fecha y hora", Kind: CellKind.DateTime),
         new("Paciente"), new("Sede"), new("Profesional"), new("Consultorio", "No asignado"),
         new("Estado", Kind: CellKind.Status)]);

    public static readonly Module Stays = new(
        "hospitalizaciones", "Hospitalización", "Ingresos, asignación de cama y egresos.", "Paciente, sede o cama",
        "hospitalizaciones", "hospitalizacion_id",
        $"m.hospitalizacion_id, {PatientName}, h.nombre_hospital, c.numero_cama, m.fecha_ingreso, m.fecha_egreso",
        """
        {schema}.hospitalizaciones m
        JOIN {schema}.admisiones a ON a.admision_id = m.admision_id
        JOIN {schema}.expedientes_clinicos ex ON ex.expediente_id = a.expediente_id
        JOIN {schema}.pacientes p ON p.paciente_id = ex.paciente_id
        JOIN {schema}.hospitales h ON h.hospital_id = ex.hospital_id
        LEFT JOIN {schema}.camas c ON c.cama_id = m.cama_id
        """,
        $"CONCAT({PatientName}, ' ', h.nombre_hospital, ' ', COALESCE(c.numero_cama, ''))",
        [new("ID", Kind: CellKind.Id), new("Paciente"), new("Sede"), new("Cama", "No asignada"),
         new("Ingreso", Kind: CellKind.DateTime), new("Egreso", "Sin egreso", CellKind.DateTime)]);

    public static readonly Module Lab = new(
        "laboratorio", "Laboratorio", "Solicitudes de estudios y seguimiento de la toma de muestras.", "Paciente, estudio o estado",
        "estudios_laboratorio", "estudio_lab_id",
        $"m.estudio_lab_id, t.nombre, {PatientName}, m.fecha_solicitud, m.fecha_toma_muestra, m.estatus",
        """
        {schema}.estudios_laboratorio m
        JOIN {schema}.tipos_estudio_laboratorio t ON t.tipo_estudio_lab_id = m.tipo_estudio_lab_id
        JOIN {schema}.pacientes p ON p.paciente_id = m.paciente_id
        """,
        $"CONCAT({PatientName}, ' ', t.nombre, ' ', m.estatus)",
        [new("ID", Kind: CellKind.Id), new("Estudio"), new("Paciente"),
         new("Solicitud", Kind: CellKind.DateTime), new("Toma de muestra", "Por realizar", CellKind.DateTime),
         new("Estado", Kind: CellKind.Status)]);

    public static readonly Module Pharmacy = new(
        "farmacia", "Farmacia", "Catálogo de medicamentos y requisitos de dispensación.", "Medicamento, genérico o categoría",
        "medicamentos", "medicamento_id",
        "m.medicamento_id, m.nombre_comercial, m.nombre_generico, c.nombre, m.via_administracion, m.requiere_receta",
        """
        {schema}.medicamentos m
        LEFT JOIN {schema}.categorias_medicamentos c
          ON c.categoria_medicamento_id = m.categoria_medicamento_id
        """,
        "CONCAT(m.nombre_comercial, ' ', COALESCE(m.nombre_generico, ''), ' ', COALESCE(c.nombre, ''))",
        [new("ID", Kind: CellKind.Id), new("Medicamento"), new("Nombre genérico"), new("Categoría", "Sin categoría"),
         new("Vía de administración"), new("Requiere receta", Kind: CellKind.Boolean)]);

    public static readonly Module Billing = new(
        "facturacion", "Facturación", "Facturas e importes registrados por sede.", "Paciente, folio, sede o estado",
        "facturas", "factura_id",
        $"m.factura_id, m.folio_fiscal, {PatientName}, h.nombre_hospital, m.fecha_emision, m.total, m.estatus",
        """
        {schema}.facturas m
        JOIN {schema}.cuentas_pacientes a ON a.cuenta_paciente_id = m.cuenta_paciente_id
        JOIN {schema}.pacientes p ON p.paciente_id = a.paciente_id
        JOIN {schema}.hospitales h ON h.hospital_id = m.hospital_id
        """,
        $"CONCAT({PatientName}, ' ', COALESCE(m.folio_fiscal, ''), ' ', h.nombre_hospital, ' ', m.estatus)",
        [new("ID", Kind: CellKind.Id), new("Folio", "Sin folio"), new("Paciente"), new("Sede"),
         new("Emisión", Kind: CellKind.DateTime), new("Total (MXN)", Kind: CellKind.Money), new("Estado", Kind: CellKind.Status)]);

    public static readonly Module Employees = new(
        "recursos-humanos", "Recursos Humanos", "Directorio de personal hospitalario.", "Nombre, puesto o sede",
        "empleados", "empleado_id",
        $"m.empleado_id, {DirectoryName}, h.nombre_hospital, p.nombre_puesto",
        """
        {schema}.empleados m
        LEFT JOIN {schema}.hospitales h ON h.hospital_id = m.hospital_id
        LEFT JOIN {schema}.puestos p ON p.puesto_id = m.puesto_id
        """,
        $"CONCAT({DirectoryName}, ' ', COALESCE(p.nombre_puesto, ''), ' ', COALESCE(h.nombre_hospital, ''))",
        [new("ID", Kind: CellKind.Id), new("Empleado"), new("Sede", "No asignada"), new("Puesto", "No asignado")]);

    public static IReadOnlyList<Module> All { get; } = [Patients, Appointments, Stays, Lab, Pharmacy, Billing, Employees];
}
