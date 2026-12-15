# HospitalDB Web v4

Portal académico con C#, ASP.NET Core Razor Pages y .NET 8 para Visual Studio 2022. Incluye la solución web y los dos scripts de estructura v4.

## 1. Abrir el portal con la base existente

Si la versión anterior ya funcionaba con `HospitalDB` en `.\SQLEXPRESS`, detén la versión que esté ejecutándose, abre `HospitalDB.sln` de este paquete y presiona F5. Entra con tu usuario y contraseña habituales del portal. La configuración inicial usa la misma instancia, la misma base y tu cuenta de Windows. Puedes usar los registros y perfiles que ya tienes.

Si ya guardaste una cadena de conexión de SQL Server en **Administrar secretos de usuario**, esa cadena sigue teniendo prioridad. Para volver a la base anterior, comprueba que contenga `Database=HospitalDB`.

Se requiere el SDK de .NET 8 y la carga de trabajo **Desarrollo de ASP.NET y web** de Visual Studio. El perfil de inicio escucha en `https://localhost:7086`.

## 2. Instalar las bases v4 para la demostración

Instala los scripts en bases de prueba nuevas. El esquema se llama `dbo` en ambos motores. Ejecuta cada archivo completo con un usuario autorizado.

| Motor | Cliente | Base | Archivos, en orden |
|---|---|---|---|
| SQL Server | SSMS | `HospitalDB_Demo_SQL` | En `Base_de_Datos/SQL_Server`, ejecuta `HospitalDB_v4_SQLServer_Sin_Datos.sql`, que crea y selecciona la base. |
| PostgreSQL | pgAdmin o DBeaver | `hospitaldb_normalizada` | Crea la base vacía en UTF-8. Abre una conexión a esa base. Desde `Base_de_Datos/PostgreSQL` ejecuta `HospitalDB_v4_PostgreSQL_Sin_Datos.sql`. |

Los esquemas de esta entrega parten vacíos. Las pruebas con filas requieren registros ficticios en las bases locales.

## 3. Configurar PostgreSQL o seleccionar la base SQL Server v4

En Visual Studio, haz clic derecho en el proyecto **HospitalDB.Web** y abre **Administrar secretos de usuario**. Agrega el valor `PostgreSql` a `ConnectionStrings` con los datos de la misma conexión que usas en pgAdmin. `Database` es el nombre real de la base donde instalaste los scripts. `Username` y `Password` son los de la cuenta del motor PostgreSQL. Si tus secretos ya tienen otras entradas, consérvalas.

```json
{
  "ConnectionStrings": {
    "PostgreSql": "Host=localhost;Port=5432;Database=hospitaldb_normalizada;Username=usuario_local;Password=contraseña_local;Timeout=5"
  }
}
```

Si también vas a usar `HospitalDB_Demo_SQL` en SQL Server, agrega el valor `SqlServer` dentro de la misma sección con la cadena `Server=.\\SQLEXPRESS;Database=HospitalDB_Demo_SQL;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5`. En el archivo JSON la barra invertida se escribe dos veces. Si trabajas con otra instancia, ajusta `Server` y `Database`. Los secretos tienen prioridad sobre la conexión inicial de `appsettings.json`.

Guarda y reinicia la aplicación con F5. **PostgreSQL** aparece en **Conexión de datos** para los usuarios con permiso de cambiar de motor. Cuando diga **sin configurar**, revisa la clave del secreto y el perfil de inicio. La cuenta del motor necesita permisos para la preparación de roles y del vínculo paciente–cuenta.

## 4. Crear los perfiles en una base nueva y entrar

Desde la carpeta de la solución, prepara los perfiles en los motores que tengas configurados.

```powershell
dotnet run --project HospitalDB.Web -- crear-perfiles-demo SqlServer
dotnet run --project HospitalDB.Web -- crear-perfiles-demo PostgreSql
```

Cada comando solicita una contraseña de demostración y la aplica a las cuentas nuevas del motor seleccionado. Usa al menos 12 caracteres y hasta 72 bytes UTF-8. Los usuarios existentes conservan su contraseña. Esta preparación agrega los permisos y, cuando corresponde, la relación opcional `usuarios.paciente_portal_id` como extensión del esquema base.

Selecciona **HospitalDB.Web** como proyecto de inicio y presiona F5. Inicia sesión con el perfil de práctica. El servidor elige SQL Server si está configurado. Si solo PostgreSQL está configurado, lo usa para el acceso inicial.

| Cuenta | Perfil |
|---|---|
| `admin.demo` | Administración del sistema |
| `doctor.demo` | Personal médico |
| `paciente.demo` | Paciente con acceso a sus citas |
| `rh.demo` | Recursos Humanos |
| `enfermeria.demo` | Enfermería |
| `recepcion.demo` | Recepción hospitalaria |
| `caja.demo` | Caja y facturación |
| `farmacia.demo` | Almacén y suministros |

También están disponibles los comandos `preparar-permisos` y `crear-usuario`. Por ejemplo, `dotnet run --project HospitalDB.Web -- crear-usuario SqlServer admin.web "Administración del sistema"` crea una cuenta administrativa con la contraseña que se captura en la consola.

## 5. Demostrar Hospitalización y el cambio de motor

1. Con `admin.demo` abre **Hospitalización**. El listado obtiene paciente y sede mediante el expediente asociado a cada admisión. Abre **Nuevo registro** para comprobar el selector de admisiones.
2. En **Pacientes**, crea un registro ficticio y comprueba el ID en el cliente del motor activo. Modifica su correo desde el cliente y recarga el listado para ver el cambio. El listado también se actualiza periódicamente mientras la pestaña es visible.
3. Abre **Conexión de datos**. La tarjeta activa muestra el nombre real de la base y la versión del motor. Introduce la cuenta y contraseña del destino y pulsa **Usar este motor**. El portal valida la cuenta y el esquema antes de cambiar.
4. Repite la escritura de prueba en el segundo motor y regresa al primero para recuperar el registro original. Cada base conserva sus propios registros y cuentas.
5. En **Usuarios y roles**, la administración puede crear una cuenta o cambiar el rol de otra. El servidor aplica los permisos vigentes al volver a consultar.

Los campos opcionales se presentan con etiquetas como **Sin correo**, **No asignado** y **Sin egreso**, según el atributo. Los tipos de los datos se conservan en el esquema.

### Altas y edición de fichas

- **Pacientes.** El alta y la edición incluyen tipo de sangre, estado civil, nacionalidad, ocupación, ciudad, dirección, identificación, CURP, RFC, teléfono y correo, además de los datos personales. Las listas usan los catálogos de la base activa. Un dato opcional desconocido puede quedar sin registrar.
- **Recursos Humanos.** El alta y la edición de empleados incluyen hospital, departamento, puesto, fecha de ingreso y los datos personales, de contacto, domicilio e identificación. El departamento debe pertenecer al hospital seleccionado.
- **Usuarios y roles.** Primero registra la ficha de paciente o empleado en su módulo. En **Nueva cuenta** ingresa el nombre de usuario, el rol, la contraseña temporal y el correo si está disponible. Escoge el expediente para el rol **Paciente**, o vincula un empleado si la cuenta corresponde al personal. El portal comprueba que el paciente esté activo y disponible para vincularse.
- **Facturación.** La factura permite capturar impuestos y estado. La sede se obtiene de la cuenta del paciente y los importes calculados se conservan bajo las reglas de la base.

Los identificadores internos, la bitácora, las fechas de auditoría y el estado de alta o baja se gestionan en el sistema. Si una base existente aún no muestra las opciones de captura para Recursos Humanos o de vinculación de pacientes, ejecuta `preparar-permisos` con el motor correspondiente según la sección 6.

## 6. Administrar el acceso y dar de baja registros

- **Registros.** Con una cuenta administradora, abre un módulo y elige **Dar de baja** en la fila. Revisa el registro en la pantalla de confirmación. Para recuperarlo, abre **Ver inactivos** y selecciona **Reactivar**. Aplica a Pacientes, Agenda, Hospitalización, Laboratorio, Farmacia, Facturación y Recursos Humanos.
- **Cuentas.** En **Usuarios y roles**, administración elige **Cambiar estado** en la fila de otra cuenta. **Suspender** bloquea temporalmente el acceso. **Dar de baja** deja la cuenta en estado **Baja**. En **Ver suspendidas y bajas**, administración puede reactivar ambos estados o dar de baja una cuenta suspendida. Las acciones afectan la cuenta de acceso en la base activa. El perfil de paciente o empleado y sus registros se conservan. Una reactivación requiere iniciar sesión de nuevo.

El booleano `activo` controla el acceso y la columna `suspendido` distingue los dos motivos del bloqueo.

| Estado de la cuenta | `activo` | `suspendido` |
|---|---|---|
| Activa | Sí | No |
| Suspendida | No | Sí |
| Baja | No | No |

En una base existente, habilita **Suspender** ejecutando una vez el comando que corresponda desde la carpeta de la solución. Usa la conexión configurada a la base que quieres actualizar.

```powershell
dotnet run --project HospitalDB.Web -- preparar-permisos SqlServer
dotnet run --project HospitalDB.Web -- preparar-permisos PostgreSql
```

El comando agrega la columna `suspendido` a `usuarios` y sus valores iniciales. En una instalación nueva, `crear-perfiles-demo` ya incluye esta preparación. Las cuentas existentes conservan su estado. La baja y la reactivación funcionan también en bases que aún no tienen habilitada la suspensión.

Los cambios quedan en la bitácora con quien los ejecutó. En el resto de los módulos, una baja cambia `activo` a `0` en SQL Server o `false` en PostgreSQL. Se conservan la fila y sus referencias. Por ejemplo, la base impide dar de baja una factura con pagos activos.

## 7. Compartir el portal por enlace

### Desde otra computadora o teléfono con Internet

1. Abre `HospitalDB.sln` en Visual Studio 2022 e inicia sesión en Visual Studio. En el menú junto al botón verde de ejecución, selecciona **Dev Tunnels → Create a Tunnel**.
2. Para probar en tu teléfono con tu propia cuenta, elige **Private** e inicia sesión en el túnel con la misma cuenta. Para compartir con compañeros de una organización admitida, elige **Organization**. Para una demostración temporal con personas externas, usa **Temporary + Public** con una base que contenga únicamente datos ficticios y cuentas de demostración con contraseñas propias.
3. Selecciona el túnel activo y ejecuta el proyecto. Copia la URL HTTPS que abre Visual Studio o que aparece en **Salida → Dev Tunnels**. El portal acepta automáticamente el nombre de ese túnel.
4. Envía la URL. La primera visita puede mostrar una pantalla de Dev Tunnels. Tras pulsar **Continuar**, el visitante verá el inicio de sesión de HospitalDB. Las credenciales del portal son las de las cuentas de la base que usa el proyecto.

El servidor web y la base se ejecutan en la computadora anfitriona. Mantén el proyecto ejecutándose para que el enlace funcione. Solo comparte la URL web.

[Dev Tunnels en Visual Studio](https://learn.microsoft.com/en-us/aspnet/core/test/dev-tunnels?view=aspnetcore-8.0)

### Por Wi-Fi directamente, sin túnel

Usa esta opción si ya tienes un certificado HTTPS en formato PFX para la dirección IP de tu computadora y los dispositivos confían en su emisor. El certificado local para `localhost` que usa Visual Studio no cubre esa IP.

1. Conecta ambos dispositivos a la misma red y busca la dirección IPv4 de la computadora anfitriona con `ipconfig`. Detén el portal si tienes otra instancia ejecutándose.
2. Abre un PowerShell nuevo en la carpeta de `HospitalDB.sln`. Sustituye la IP del ejemplo, proporciona la ruta del PFX y escribe su contraseña cuando se solicite.

```powershell
$ip = "192.168.1.23"
$env:AllowedHosts = "localhost;127.0.0.1;$ip"
$env:Kestrel__Certificates__Default__Path = Read-Host "Ruta del archivo PFX"
$pfxPassword = Read-Host "Contraseña del PFX" -AsSecureString
$env:Kestrel__Certificates__Default__Password = [System.Net.NetworkCredential]::new("", $pfxPassword).Password
try {
    dotnet run --project HospitalDB.Web --launch-profile HospitalDB.Web -- --urls "https://${ip}:7086"
} finally {
    Remove-Item Env:AllowedHosts, Env:Kestrel__Certificates__Default__Path, Env:Kestrel__Certificates__Default__Password
}
```

3. Si Windows bloquea la conexión, permite TCP `7086` de entrada solo en el perfil de red privada y con alcance de subred local. Abre `https://192.168.1.23:7086` desde el otro dispositivo, reemplazando la IP por la que encontraste.

[Configuración de endpoints HTTPS en Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-8.0)

## Comprobar el ensayo

Consulta [Resultados Q01–Q10](../Pruebas/Resultados_Q01_Q10.md) y el [ensayo de cambio de motor](../Pruebas/Ensayo_Hot_Swap.txt). El [manual de instalación](../../07-Documentacion-Final/Manual-de-instalacion/Instalacion_HospitalDB.md) resume el arranque desde Visual Studio en una base vacía.
