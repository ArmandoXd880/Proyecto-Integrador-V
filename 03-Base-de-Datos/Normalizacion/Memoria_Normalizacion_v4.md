# Memoria de normalización de HospitalDB v4

Proyecto Integrador V · Instituto Tecnológico Superior de Monclova  
Armando y Josué · Actualización de la sección 3.3

La rúbrica establece un mínimo de 50 tablas normalizadas por integrante (§2.1) y pide una demostración desde 1FN hasta FNBC (§4.2). Esta revisión cubre siete relaciones adicionales y actualiza la evaluación de las 112 tablas en la matriz. El análisis usa las dependencias declaradas y las reglas de negocio identificadas.

| Autor | Asignadas | Compatibles v3 | Corregidas en v4 | Compatibles v4 | Condicionadas | Excepciones |
|---|---:|---:|---:|---:|---:|---:|
| Armando | 56 | 46 | 4 | **50** | 5 | 1 |
| Josué | 56 | 47 | 3 | **50** | 4 | 2 |
| Total | 112 | 93 | 7 | **100** | 9 | 3 |

## Primera y segunda forma normal

Cada fila conserva una sola unidad de registro. Importes, cantidades, fechas e identificadores se mantienen en atributos escalares. Las referencias de origen clínico permanecen como identificadores individuales y un CHECK exige exactamente uno por fila. En las siete relaciones corregidas, cada clave primaria es simple. Frente a las claves documentadas, una clave simple no tiene un subconjunto propio no vacío que pueda determinar un atributo no primo. La matriz mantiene separada la evaluación de posibles claves naturales pendientes de validación.

## Dependencias que elimina la revisión v4

Para cada dependencia funcional no trivial X → A, 3FN exige que X sea superclave o que A sea un atributo primo. FNBC exige que X sea superclave. La siguiente tabla muestra los determinantes que antes podían repetirse en filas con distintas claves primarias y cómo se resuelve su resultado en v4.

| Autor | Tabla y PK | Dependencia evaluada en v3 | Cambio en la relación física v4 |
|---|---|---|---|
| Armando | `nominas`, `nomina_id` | Descuento y percepciones determinaban `neto_pagar`. | Se retira `neto_pagar` y se calcula `percepciones - deducciones` en la vista. |
| Armando | `admisiones`, `admision_id` | `expediente_id → paciente_id, hospital_id`. | Se retiran las dos copias y se resuelven desde el expediente obligatorio. |
| Armando | `notas_medicas`, `nota_id` | Con consulta vinculada, `consulta_id → paciente_id`. | En notas vinculadas se guarda solo la consulta. Para notas independientes se guarda `paciente_directo_id`. |
| Armando | `ordenes_medicas`, `orden_id` | Con consulta vinculada, `consulta_id → paciente_id`. | En órdenes vinculadas se guarda solo la consulta. Para órdenes independientes se guarda `paciente_directo_id`. |
| Josué | `detalle_compras_farmacia`, `detalle_compra_farmacia_id` | `(cantidad, costo_unitario) → subtotal`. | Se retira el subtotal físico y se calcula en la vista. |
| Josué | `detalle_compras_insumos`, `detalle_compra_insumo_id` | `(cantidad, costo_unitario) → subtotal`. | Se retira el subtotal físico y se calcula en la vista. |
| Josué | `cargos_cuenta_paciente`, `cargo_id` | `(cantidad, precio_unitario) → subtotal`. | Se retira el subtotal físico y se calcula en la vista. |

Los cuatro cálculos se exponen con su precisión original `decimal(12,2)`. Los CHECK de rango mantienen el límite que antes imponía la conversión de la columna persistida. Los agregados operativos existentes leen los subtotales de las vistas.

En `admisiones`, la FK obligatoria a `expedientes_clinicos.expediente_id` garantiza que cada fila encuentre un solo expediente. La relación de expedientes conserva la dependencia de paciente y sede bajo su propia clave. Una vez que un expediente tiene admisiones, su paciente y sede se protegen contra cambios que antes contradecían la regla de concordancia.

En `notas_medicas` y `ordenes_medicas` la fuente del paciente es excluyente:

| Caso | Valor almacenado | Cómo se obtiene el paciente |
|---|---|---|
| Vinculado | `consulta_id` | La PK de `consultas` identifica un solo paciente. |
| Independiente | `paciente_directo_id` | La FK apunta directamente a `pacientes`. |

La vista de cada relación reconstruye un paciente por fila con una unión izquierda y `COALESCE`. El CHECK impide tanto perder la referencia como almacenar dos referencias simultáneas. Las consultas que ya originaron notas u órdenes conservan su paciente para evitar cambios retrospectivos de identidad. En las siete relaciones, la PK determina los atributos restantes para las dependencias documentadas. Los determinantes adicionales analizados ya no tienen su resultado redundante en la misma tabla física. Las vistas son proyecciones de lectura y quedan fuera del conteo de tablas físicas.

## Alcance y comprobación

Las tres excepciones restantes son `citas`, `facturas` y `detalle_facturas`. Las nueve evaluaciones condicionadas restantes se identifican en la matriz. El resultado acredita el mínimo de 100 en el análisis documentado. Los otros casos conservan su clasificación y requieren otra revisión si se busca acreditar las 112.

Los dos DDL incluyen la comprobación de 112 tablas, 1226 atributos físicos, 112 PK, 394 FK, 3 UNIQUE, 69 CHECK y 3 columnas calculadas persistidas. Se mantuvieron las claves y las 112 tablas. Se retiraron dos FK redundantes de admisiones y las otras referencias se conservaron, incluida la FK renombrada de paciente directo en notas y órdenes.

El DDL de PostgreSQL se verificó primero en una base vacía. En una prueba aparte se cargaron 629 registros ficticios para confirmar que las vistas reconstruyen los campos derivados y que las claves y restricciones se mantienen activas. La versión sin datos se distribuye por separado. El portal y SQL Server requieren pruebas en ejecución antes de presentar evidencia de ambos motores.
