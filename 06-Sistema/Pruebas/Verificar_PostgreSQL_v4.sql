/* Solo lectura. Ejecutar en hospitaldb_normalizada después de la carga
   y de crear-perfiles-demo. Se presenta el formato, nunca el hash completo. */
SELECT current_database() AS base_activa,
       current_setting('server_version') AS version_completa;

SELECT count(*) AS tablas_dbo
FROM information_schema.tables
WHERE table_schema = 'dbo' AND table_type = 'BASE TABLE';

SELECT count(*) AS columnas_dbo
FROM information_schema.columns AS c
JOIN information_schema.tables AS t
  ON (t.table_schema, t.table_name) = (c.table_schema, c.table_name)
WHERE (t.table_schema, t.table_type) = ('dbo', 'BASE TABLE');

SELECT contype AS tipo, count(*) AS cantidad
FROM pg_catalog.pg_constraint
WHERE connamespace = 'dbo'::regnamespace AND contype IN ('p', 'f', 'u', 'c')
GROUP BY contype
ORDER BY contype;

SELECT count(*) AS fks_no_validadas
FROM pg_catalog.pg_constraint
WHERE connamespace = 'dbo'::regnamespace AND contype = 'f' AND NOT convalidated;

SELECT nombre_usuario, length(contrasena_hash) AS longitud_hash,
       (length(contrasena_hash) = 60
        AND left(contrasena_hash, 4) IN ('$2a$', '$2b$', '$2y$')) AS formato_bcrypt
FROM dbo.usuarios
WHERE nombre_usuario = 'admin.demo';
