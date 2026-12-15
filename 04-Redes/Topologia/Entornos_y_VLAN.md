# Entornos de despliegue

| Entorno | Punto de acceso | Alcance |
|---|---|---|
| Cisco Packet Tracer | HTTP en 192.168.40.101:80 y DNS en 192.168.40.101:53 | El Server-PT simula los dos servicios. La captura y el archivo de simulación documentan VLAN y enrutamiento. |
| Montaje físico de laboratorio | HTTP en 192.168.40.99:7086, según el equipo | La aplicación se ejecutó en el servidor con una configuración de laboratorio. El acceso desde los departamentos se acredita con fotografías y video. |
| Web v4 Formularios Completos | HTTPS en https://localhost:7086 en el perfil de Visual Studio | La aplicación usa Kestrel y requiere las conexiones a las bases instaladas. La conexión SQL Server incluida apunta a HospitalDB_Normalizada. |

El informe de simulación usa la siguiente asignación.

| VLAN | Área | Subred |
|---|---|---|
| 10 | Sistemas | 192.168.40.96/28 |
| 20 | Finanzas | 192.168.40.64/27 |
| 30 | Personal médico | 192.168.40.0/26 |

Usen esta numeración al presentar el reporte y `ProyectoV.pkt`. Las direcciones y los equipos de la práctica física se documentan con su propia evidencia.
