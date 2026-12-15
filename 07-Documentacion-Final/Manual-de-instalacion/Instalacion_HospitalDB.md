# Instalación de HospitalDB desde Visual Studio

Usa Visual Studio 2022 con la carga de trabajo **Desarrollo de ASP.NET y web** y el SDK de .NET 8. Para los dos motores del ensayo se usaron SQL Server 2022 Express y PostgreSQL 17.12.

1. En SSMS ejecuta el [DDL de SQL Server](../../03-Base-de-Datos/SQL-Server/HospitalDB_v4_SQLServer_Sin_Datos.sql). Crea y selecciona `HospitalDB_Demo_SQL`.
2. Desde pgAdmin crea `hospitaldb_normalizada` en UTF-8 y ejecuta el [DDL de PostgreSQL](../../03-Base-de-Datos/Motor-Libre/HospitalDB_v4_PostgreSQL_Sin_Datos.sql) completo en esa base.
3. Abre [HospitalDB.sln](../../06-Sistema/Codigo-fuente/HospitalDB.sln). En **HospitalDB.Web → Administrar secretos de usuario**, configura `ConnectionStrings:SqlServer` y `ConnectionStrings:PostgreSql` con los nombres de base del paso anterior y los datos de tu instancia local. La [guía del código](../../06-Sistema/Codigo-fuente/README.md) incluye ejemplos.
4. Desde la carpeta de la solución, ejecuta `dotnet run --project HospitalDB.Web -- crear-perfiles-demo Ambos`. El comando solicita y confirma una contraseña local. Para crear la cuenta de demostración de paciente, registra primero una ficha ficticia activa y vuelve a ejecutar el comando.
5. Selecciona el perfil **HospitalDB.Web** y presiona F5. Entra como `admin.demo`. En **Conexión de datos**, selecciona el segundo motor con su cuenta de administración y confirma el cambio.

Los esquemas del ZIP empiezan vacíos. Usa datos inventados si necesitas probar altas o reproducir las consultas con filas. El [resumen del ensayo](../../06-Sistema/Pruebas/Resultados_Q01_Q10.md) registra los recuentos obtenidos con las muestras originales.
