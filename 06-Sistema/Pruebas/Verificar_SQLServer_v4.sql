/* Solo lectura. Ejecutar en HospitalDB_Demo_SQL después de la carga
   y de crear-perfiles-demo. Se presenta el formato, nunca el hash completo. */
SET NOCOUNT ON;

SELECT DB_NAME() AS base_activa,
       CONVERT(nvarchar(128), SERVERPROPERTY('Edition')) AS edicion,
       CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')) AS version_completa;

SELECT COUNT(*) AS tablas_dbo
FROM sys.tables
WHERE schema_id = SCHEMA_ID(N'dbo');

SELECT COUNT(*) AS columnas_dbo
FROM sys.columns AS c
JOIN sys.tables AS t ON t.object_id = c.object_id
WHERE t.schema_id = SCHEMA_ID(N'dbo');

SELECT type AS tipo, COUNT(*) AS cantidad
FROM sys.objects
WHERE schema_id = SCHEMA_ID(N'dbo') AND type IN ('PK', 'F', 'UQ', 'C')
GROUP BY type
ORDER BY type;

SELECT COUNT(*) AS fks_deshabilitadas_o_no_confiables
FROM sys.foreign_keys
WHERE schema_id = SCHEMA_ID(N'dbo') AND (is_disabled = 1 OR is_not_trusted = 1);

IF COL_LENGTH(N'dbo.usuarios', N'contrasena_hash') IS NOT NULL
BEGIN
    SELECT nombre_usuario, LEN(contrasena_hash) AS longitud_hash,
           CASE WHEN LEN(contrasena_hash) = 60
                 AND LEFT(contrasena_hash, 4) IN ('$2a$', '$2b$', '$2y$')
                THEN 1 ELSE 0 END AS formato_bcrypt
    FROM dbo.usuarios
    WHERE nombre_usuario = N'admin.demo';
END;
