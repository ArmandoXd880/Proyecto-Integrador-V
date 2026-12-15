-- Ejecutar en la misma instancia que se usará para la demostración de HospitalDB.
-- Consulta de solo lectura. Guardar una captura de la fila de resultados.
SELECT
    CONVERT(nvarchar(128), SERVERPROPERTY('Edition')) AS edicion,
    CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')) AS version_completa,
    CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) AS version_mayor;
