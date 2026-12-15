/* HospitalDB v4 | Q01 a Q10. Conectarse a la base PostgreSQL v4.
   Consultas de lectura. Para reproducir los conteos del informe se necesita la muestra de prueba. */

-- Q01 | Estancias hospitalarias abiertas
SELECT hospitalizacion_id, admision_id, cama_id, fecha_ingreso
FROM dbo.hospitalizaciones
WHERE activo IS TRUE AND fecha_egreso IS NULL
ORDER BY fecha_ingreso, hospitalizacion_id;

-- Q02 | Agenda de citas por hospital y médico
SELECT c.cita_id, c.fecha_hora, h.nombre_hospital, d.doctor_id,
       e.nombre AS nombre_medico, e.apellido_paterno, s.nombre AS estado
FROM dbo.citas AS c
INNER JOIN dbo.hospitales AS h ON c.hospital_id = h.hospital_id
INNER JOIN dbo.doctores AS d ON c.doctor_id = d.doctor_id
INNER JOIN dbo.empleados AS e ON d.empleado_id = e.empleado_id
INNER JOIN dbo.estatus_citas AS s ON c.estatus_cita_id = s.estatus_cita_id
WHERE c.activo IS TRUE AND h.activo IS TRUE AND d.activo IS TRUE
  AND e.activo IS TRUE AND s.activo IS TRUE
ORDER BY c.fecha_hora, c.cita_id;

-- Q03 | Pacientes con ocupación registrada u omitida
SELECT p.paciente_id, p.nombre, p.apellido_paterno,
       COALESCE(o.nombre, 'No registrada') AS ocupacion
FROM dbo.pacientes AS p
LEFT JOIN dbo.ocupaciones AS o
    ON p.ocupacion_id = o.ocupacion_id AND o.activo IS TRUE
WHERE p.activo IS TRUE
ORDER BY p.paciente_id;

-- Q04 | Pacientes con laboratorio o imagenología
SELECT paciente_id
FROM dbo.estudios_laboratorio
WHERE activo IS TRUE
UNION
SELECT paciente_id
FROM dbo.estudios_imagenologia
WHERE activo IS TRUE
ORDER BY paciente_id;

-- Q05 | Pacientes activos sin citas activas
SELECT paciente_id
FROM dbo.pacientes
WHERE activo IS TRUE
EXCEPT
SELECT paciente_id
FROM dbo.citas
WHERE activo IS TRUE
ORDER BY paciente_id;

-- Q06 | Pacientes con citas y recetas médicas
SELECT paciente_id
FROM dbo.citas
WHERE activo IS TRUE
INTERSECT
SELECT paciente_id
FROM dbo.recetas_medicas
WHERE activo IS TRUE
ORDER BY paciente_id;

-- Q07 | Médicos con dos o más citas que bloquean agenda
SELECT c.doctor_id, e.nombre, e.apellido_paterno,
       COUNT(c.cita_id) AS citas_agenda
FROM dbo.citas AS c
INNER JOIN dbo.estatus_citas AS s ON c.estatus_cita_id = s.estatus_cita_id
INNER JOIN dbo.doctores AS d ON c.doctor_id = d.doctor_id
INNER JOIN dbo.empleados AS e ON d.empleado_id = e.empleado_id
WHERE c.activo IS TRUE AND s.activo IS TRUE AND d.activo IS TRUE AND e.activo IS TRUE
  AND s.bloquea_agenda IS TRUE
GROUP BY c.doctor_id, e.nombre, e.apellido_paterno
HAVING COUNT(c.cita_id) >= 2
ORDER BY citas_agenda DESC, c.doctor_id;

-- Q08 | Alertas de existencias en farmacia e insumos
SELECT 'Farmacia' AS tipo, i.inventario_farmacia_id AS inventario_id,
       a.nombre_almacen AS almacen, m.nombre_comercial AS producto,
       i.cantidad_disponible AS disponible, i.cantidad_minima AS minimo
FROM dbo.inventario_farmacia AS i
INNER JOIN dbo.almacenes AS a ON i.almacen_id = a.almacen_id
INNER JOIN dbo.lotes_medicamentos AS l ON i.lote_id = l.lote_id
INNER JOIN dbo.presentaciones_medicamentos AS p ON l.presentacion_id = p.presentacion_id
INNER JOIN dbo.medicamentos AS m ON p.medicamento_id = m.medicamento_id
WHERE i.activo IS TRUE AND a.activo IS TRUE AND l.activo IS TRUE AND p.activo IS TRUE AND m.activo IS TRUE
  AND i.cantidad_disponible < i.cantidad_minima
UNION
SELECT 'Insumos', j.inventario_insumo_id, a.nombre_almacen, n.nombre,
       j.cantidad_disponible, j.cantidad_minima
FROM dbo.inventario_insumos AS j
INNER JOIN dbo.almacenes AS a ON j.almacen_id = a.almacen_id
INNER JOIN dbo.lotes_insumos AS k ON j.lote_insumo_id = k.lote_insumo_id
INNER JOIN dbo.insumos_medicos AS n ON k.insumo_id = n.insumo_id
WHERE j.activo IS TRUE AND a.activo IS TRUE AND k.activo IS TRUE AND n.activo IS TRUE
  AND j.cantidad_disponible < j.cantidad_minima
ORDER BY tipo, inventario_id;

-- Q09 | Facturas superiores al importe promedio
SELECT f.factura_id, f.folio_fiscal, f.total
FROM dbo.facturas AS f
WHERE f.activo IS TRUE AND LOWER(BTRIM(f.estatus)) NOT IN ('cancelada', 'cancelado')
  AND f.total > (
      SELECT AVG(x.total)
      FROM dbo.facturas AS x
      WHERE x.activo IS TRUE AND LOWER(BTRIM(x.estatus)) NOT IN ('cancelada', 'cancelado')
  )
ORDER BY f.total DESC, f.factura_id;

-- Q10 | Saldo calculado por factura con o sin pagos
;WITH pagos_agrupados AS (
    SELECT factura_id, CAST(SUM(monto) AS DECIMAL(19,2)) AS total_pagado
    FROM dbo.pagos
    WHERE activo IS TRUE
    GROUP BY factura_id
)
SELECT f.factura_id, f.folio_fiscal, f.total,
       COALESCE(g.total_pagado, CAST(0 AS DECIMAL(19,2))) AS total_pagado,
       f.total - COALESCE(g.total_pagado, CAST(0 AS DECIMAL(19,2))) AS saldo_factura
FROM dbo.facturas AS f
LEFT JOIN pagos_agrupados AS g ON f.factura_id = g.factura_id
WHERE f.activo IS TRUE AND LOWER(BTRIM(f.estatus)) NOT IN ('cancelada', 'cancelado')
ORDER BY f.factura_id;