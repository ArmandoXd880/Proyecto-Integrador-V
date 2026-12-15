# Matriz de las 112 relaciones físicas de HospitalDB v4

A = compatible con 3FN y FNBC para las dependencias documentadas. C = evaluación condicionada. R = excepción identificada.

| Tabla | Autor | Estado v4 | Evidencia |
|---|---|---|---|
| `roles` | Josué | A | El nivel de acceso pertenece al rol. Validar si nombre_rol debe ser único. |
| `permisos` | Josué | A | Validar la unicidad de nombre o del par módulo y nombre. |
| `roles_permisos` | Josué | A | El par rol_id y permiso_id puede repetirse. Definir si la fecha distingue asignaciones. |
| `usuarios` | Josué | A | nombre_usuario es clave alternativa. empleado_id puede repetirse y rol_id es opcional. |
| `bitacora_auditoria` | Josué | A | Varios eventos pueden afectar al mismo registro. detalle guarda una evidencia JSON por evento. |
| `paises` | Josué | A | codigo_iso es opcional y el DDL admite repetirlo. |
| `estados` | Josué | A | La fila conserva pais_id. Validar unicidad de codigo_estado dentro del país. |
| `ciudades` | Josué | A | ciudad_id → estado_id. El país se obtiene mediante estados. |
| `codigos_postales` | Josué | A | El valor codigo puede repetirse. Verificar el alcance de un identificador postal natural. |
| `hospitales` | Josué | C | codigo_postal_id → ciudad_id aplica si se informan ambos campos (51100). |
| `edificios` | Josué | A | Validar nombre dentro de la sede. num_pisos se declara sin derivación del registro de pisos. |
| `pisos` | Josué | A | (edificio_id, numero_piso) es un par por evaluar. Falta unicidad declarada. |
| `areas` | Josué | A | El piso vincula el área con su edificio. El nombre puede repetirse en el esquema. |
| `consultorios` | Josué | A | Validar el ámbito del número de consultorio antes de tratarlo como clave. |
| `quirofanos` | Josué | A | tipo_quirofano y equipado_para describen la sala. Validar el ámbito de su número. |
| `habitaciones` | Josué | A | capacidad_camas expresa capacidad. El DDL no la deriva del número de camas registradas. |
| `camas` | Josué | A | La ocupación actual se sincroniza con hospitalizaciones. El estado también contempla mantenimiento. |
| `almacenes` | Josué | A | Nombre y tipo describen el almacén. Validar la unicidad del nombre por sede. |
| `departamentos_rh` | Armando | A | departamento_id → hospital_id. Validar la unicidad del nombre por sede. |
| `puestos` | Armando | A | El nivel jerárquico describe el puesto. El DDL admite repetir el nombre. |
| `generos` | Armando | A | Nombre y abreviatura pueden repetirse según el DDL. |
| `empleados` | Armando | C | Si hay departamento, departamento_id → hospital_id (51101). CURP no tiene UNIQUE. |
| `doctores` | Armando | A | empleado_id es clave alternativa. La procedencia de la cédula se revisa aparte. |
| `especialidades_medicas` | Armando | A | El indicador de subespecialidad pertenece al registro de especialidad. |
| `doctores_especialidades` | Armando | A | Par repetible en v3. es_principal pertenece a la fila. Revisar la regla de especialidad principal. |
| `cedulas_profesionales` | Armando | A | numero_cedula admite repeticiones. Falta definir el alcance de su unicidad y la selección principal. |
| `turnos` | Armando | A | El horario previsto se describe con dos horas. Validar el alcance del nombre del turno. |
| `horarios_empleados` | Armando | A | Empleado, turno y día son candidatos a validación. Las horas permiten guardar el horario asignado. |
| `tipos_contrato` | Armando | A | duracion_meses pertenece al tipo. Las fechas de cada contrato se registran aparte. |
| `monedas` | Josué | A | codigo_iso es obligatorio. El DDL admite repetirlo. |
| `contratos_laborales` | Armando | A | El tipo y la moneda se referencian. Las fechas y salario pertenecen al contrato. |
| `nominas` | Armando | A | El campo neto_pagar se obtiene en dbo.v_norm_nominas como percepciones - deducciones, convertido a decimal(12,2). |
| `asistencias` | Armando | A | El par empleado y fecha admite repeticiones. Confirmar si se registran varios turnos por día. |
| `vacaciones_permisos` | Armando | A | Tipo, intervalo y estatus describen la solicitud. El empleado puede tener varias. |
| `capacitaciones` | Armando | A | Curso e institución se registran por participación. Validar si se necesita un catálogo de cursos. |
| `tipos_sangre` | Armando | A | tipo puede repetirse según el DDL. La descripción y el indicador residen en el catálogo. |
| `estados_civiles` | Armando | A | Nombre y abreviatura describen el valor. El DDL admite repetirlos. |
| `ocupaciones` | Josué | A | El sector describe la ocupación. El paciente referencia el catálogo en forma opcional. |
| `pacientes` | Armando | A | CURP y número de identificación son opcionales y carecen de unicidad declarada. |
| `contactos_emergencia` | Armando | A | El paciente puede tener varias filas. El teléfono identifica un dato del contacto, no su PK. |
| `alergias` | Armando | A | Nombre, tipo y descripción pertenecen al catálogo. La severidad individual vive en la asociación. |
| `pacientes_alergias` | Armando | A | (paciente_id, alergia_id) puede repetirse. La severidad y la fecha describen cada fila. |
| `antecedentes_medicos_familiares` | Armando | A | Cada antecedente registra un parentesco y una enfermedad. La combinación puede repetirse. |
| `aseguradoras` | Armando | A | Nombre, teléfono y sitio pertenecen a la aseguradora. Las pólizas se registran aparte. |
| `polizas_seguro` | Armando | A | (aseguradora_id, numero_poliza) es un par por validar. Revisar renovaciones antes de exigir unicidad. |
| `pacientes_seguros` | Armando | A | es_titular y parentesco describen el vínculo. El par de FK admite repeticiones. |
| `discapacidades` | Armando | A | Tipo y descripción viven en el catálogo. El grado por paciente se guarda en la asociación. |
| `pacientes_discapacidades` | Armando | A | El par de FK puede repetirse. Grado y observaciones corresponden al registro individual. |
| `tutores_responsables` | Armando | A | El DDL admite múltiples tutores y repetir un número de identificación. |
| `tipos_cita` | Armando | A | tipo_cita_id → duracion_minutos en el catálogo. La cita guarda su duración asignada. |
| `estatus_citas` | Armando | A | bloquea_agenda es propiedad del estatus. La cita referencia su identificador. |
| `citas` | Armando | R | (fecha_hora, duracion_minutos) → fecha_hora_fin. Si hay consultorio, este determina la sede (51103). |
| `motivos_consulta` | Armando | A | Categoría y descripción corresponden al motivo. La consulta referencia el registro. |
| `consultas` | Armando | C | Si hay cita, cita_id → paciente_id, doctor_id, consultorio_id (51104). Puede haber varias consultas por cita. |
| `catalogo_cie10` | Armando | A | codigo es clave alternativa obligatoria y única. Descripción y categoría dependen de ambas claves. |
| `diagnosticos` | Armando | A | El par consulta y CIE-10 puede repetirse. Tipo y observaciones son del diagnóstico registrado. |
| `signos_vitales` | Armando | A | Una fila por toma. presion_arterial es una lectura textual dentro del dominio utilizado. |
| `notas_medicas` | Armando | A | Cada fila tiene exactamente uno de consulta_id y paciente_directo_id. dbo.v_norm_notas_medicas obtiene el paciente de la referencia aplicable. |
| `expedientes_clinicos` | Armando | A | expediente_id → paciente_id, hospital_id. Revisar el ámbito de numero_expediente. |
| `admisiones` | Armando | A | El expediente obligatorio resuelve el paciente y la sede en dbo.v_norm_admisiones. Un expediente con admisiones no puede cambiar de paciente ni sede. |
| `tipos_alta` | Armando | A | requiere_seguimiento pertenece al tipo de alta. La fecha efectiva corresponde al evento. |
| `altas_medicas` | Armando | A | admision_id puede repetirse. La fecha del alta se valida contra la de admisión (51110). |
| `hospitalizaciones` | Armando | A | La exclusión de intervalos de cama es una regla temporal. cama_id puede repetirse en el historial. |
| `tipos_cirugia` | Armando | A | Duración estimada y riesgo describen el tipo. La intervención almacena sus tiempos reales. |
| `cirugias` | Armando | C | Con estancia vinculada, hospitalizacion_id → paciente_id vía admisión (51112). |
| `procedimientos_medicos` | Armando | C | Con consulta vinculada, consulta_id → paciente_id (51106). El doctor del acto tiene su propia FK. |
| `consentimientos_informados` | Armando | C | cirugia_id y procedimiento_id determinan paciente_id en sus respectivos subconjuntos (51113 y 51114). |
| `evolucion_pacientes` | Armando | A | Hospitalización y doctor pueden repetirse. La fecha y la nota pertenecen al registro de evolución. |
| `unidades_medida` | Josué | A | Abreviatura y tipo describen la unidad. Falta una regla de unicidad por abreviatura. |
| `tipos_estudio_laboratorio` | Armando | A | La unidad y referencia describen el tipo. La unidad observada se registra con el resultado. |
| `estudios_laboratorio` | Armando | A | Paciente, doctor y tipo se referencian. La toma de muestra pertenece a la solicitud. |
| `resultados_laboratorio` | Armando | A | Cada fila guarda una observación con unidad opcional. estudio_lab_id admite varios resultados. |
| `tipos_estudio_imagenologia` | Armando | A | Modalidad y contraste corresponden al tipo. Las fechas clínicas pertenecen al estudio. |
| `estudios_imagenologia` | Armando | A | La solicitud y realización describen la instancia. Paciente, doctor y tipo se referencian. |
| `resultados_imagenologia` | Armando | A | estudio_img_id admite varios resultados. El archivo se referencia por URL en la fila. |
| `ordenes_medicas` | Armando | A | Cada fila tiene exactamente uno de consulta_id y paciente_directo_id. dbo.v_norm_ordenes_medicas obtiene el paciente de la referencia aplicable. |
| `detalle_ordenes_medicas` | Armando | A | Las cuatro FK de detalle son opcionales y excluyentes en conjunto. La concordancia es entre tablas. |
| `laboratorios_farmaceuticos` | Josué | A | El país se referencia por pais_id. Los datos de contacto describen el laboratorio. |
| `categorias_medicamentos` | Josué | A | requiere_refrigeracion pertenece a la categoría. El medicamento guarda la FK. |
| `medicamentos` | Josué | A | Categoría y laboratorio se referencian. Las presentaciones tienen filas propias. |
| `presentaciones_medicamentos` | Josué | A | Forma, concentración y envase distinguen presentaciones posibles del mismo medicamento. |
| `interacciones_medicamentos` | Josué | A | Los medicamentos deben ser distintos. Los pares repetidos o invertidos son admisibles en v3. |
| `recetas_medicas` | Josué | C | Si hay consulta, consulta_id → paciente_id (51107). Las líneas se guardan en detalle_recetas. |
| `detalle_recetas` | Josué | A | Dosis y frecuencia pertenecen a la línea. El par receta y presentación puede repetirse. |
| `proveedores` | Josué | A | El RFC es opcional y no es único declarado. Compras y lotes apuntan al proveedor. |
| `lotes_medicamentos` | Josué | A | numero_lote debe evaluarse junto con su ámbito. El DDL admite repetirlo. |
| `inventario_farmacia` | Josué | A | El par almacén y lote puede repetirse. El saldo se actualiza por movimientos, con saldo inicial. |
| `tipos_movimiento_inventario` | Josué | A | afecta_signo reside en el tipo. El movimiento conserva tipo_movimiento_id. |
| `movimientos_inventario_farmacia` | Josué | A | Cantidad y fecha pertenecen al movimiento. El sentido se obtiene del catálogo. |
| `devoluciones_farmacia` | Josué | A | Cantidad, motivo y fecha describen la devolución. El paciente es opcional. |
| `compras_farmacia` | Josué | A | total es la suma mantenida desde los detalles activos. El número de factura puede repetirse. |
| `detalle_compras_farmacia` | Josué | A | El campo subtotal se obtiene en dbo.v_norm_detalle_compras_farmacia como cantidad * costo_unitario, convertido a decimal(12,2). |
| `fabricantes_insumos` | Josué | A | El país es una referencia opcional. El nombre puede repetirse según el DDL. |
| `categorias_insumos` | Josué | A | es_material_curacion describe la categoría. El insumo conserva la FK. |
| `insumos_medicos` | Josué | A | Categoría, fabricante y unidad se referencian por sus propias claves. |
| `proveedores_insumos` | Josué | A | RFC y correo son opcionales. El DDL admite repetir el RFC. |
| `lotes_insumos` | Josué | A | Validar el ámbito de numero_lote y las reglas por proveedor antes de buscar una clave natural. |
| `inventario_insumos` | Josué | A | El par almacén y lote puede repetirse. Los movimientos actualizan el saldo registrado. |
| `movimientos_inventario_insumos` | Josué | A | Tipo de movimiento y posición se referencian. Cantidad y fecha pertenecen al evento. |
| `compras_insumos` | Josué | A | total es la suma materializada de detalles activos. El número de factura carece de unicidad declarada. |
| `detalle_compras_insumos` | Josué | A | El campo subtotal se obtiene en dbo.v_norm_detalle_compras_insumos como cantidad * costo_unitario, convertido a decimal(12,2). |
| `equipos_medicos` | Josué | A | El área es opcional. La concordancia sede–área debe evaluarse como regla de dominio. |
| `mantenimientos_equipos` | Josué | A | El equipo puede tener varios mantenimientos. Tipo, fecha y costo describen la intervención. |
| `servicios_hospitalarios` | Josué | A | hospital_id es opcional y distingue el ámbito de sede cuando se informa. |
| `precios_servicios` | Josué | C | Si el servicio tiene sede fija, servicio_id → hospital_id en ese subconjunto (51116). |
| `convenios_empresariales` | Josué | A | Validar la combinación empresa, sede y vigencia. El DDL modela el descuento sin aplicarlo a la factura. |
| `cuentas_pacientes` | Josué | C | Con admisión, admision_id → paciente_id, hospital_id (51115). saldo_actual es un agregado mantenido. |
| `cargos_cuenta_paciente` | Josué | A | El campo subtotal se obtiene en dbo.v_norm_cargos_cuenta_paciente como cantidad * precio_unitario, convertido a decimal(12,2). |
| `facturas` | Josué | R | cuenta_paciente_id → hospital_id (51118). (subtotal, impuestos) → total. |
| `detalle_facturas` | Josué | R | (cantidad, precio_unitario) → subtotal. El cargo asociado debe ser de la misma cuenta de la factura. |
| `metodos_pago` | Josué | A | requiere_referencia pertenece al método. Su aplicación se valida al registrar pagos activos. |
| `pagos` | Josué | A | La referencia puede ser obligatoria según el método para pagos activos (51126). No se declara única. |
