# Acueducto Comunitario

Sistema para organizar y facturar los cobros de un acueducto comunitario. Un solo código que corre como sitio multi-acueducto en la nube (gratis hasta 20 suscriptores) y como instalación local en el servidor del acueducto.

Diseño aprobado el 27 de diciembre de 2026; este repositorio es la **fase 0: cimientos**.

## Stack

.NET 9 · Blazor Web App (oficina y portal) · Blazor WebAssembly PWA (campo) · EF Core · SQL Server · MudBlazor · xUnit.

Solo dependencias con licencia permisiva o comunitaria verificada; la integración continua falla si entra una licencia AGPL, GPL, Polyform o comercial.

## Estructura

| Proyecto | Responsabilidad |
| --- | --- |
| `AcueductoComunitario.Dominio` | Entidades y reglas de negocio. No depende de EF Core ni de Blazor. |
| `AcueductoComunitario.Aplicacion` | Casos de uso (comandos y consultas con handlers propios), validación, interfaces de servicios. |
| `AcueductoComunitario.Infraestructura` | EF Core, Identity, aislamiento multi-acueducto, auditoría, archivos, licencias. |
| `AcueductoComunitario.Api` | REST con JWT para la PWA de campo, el portal y terceros. |
| `AcueductoComunitario.Web` | Oficina y portal público (Blazor, MudBlazor). |
| `AcueductoComunitario.Campo` | PWA de lecturas sin señal (fase 2). |
| `AcueductoComunitario.Compartido` | Contratos y DTOs comunes. |
| `AcueductoComunitario.Trabajos` | Tareas programadas como servicio de Windows. |
| `AcueductoComunitario.Pruebas` | Pruebas del dominio, de aislamiento y de auditoría. |

## Aislamiento entre acueductos: tres barreras

1. **Resolución**: `IAcueductoActual` se fija al inicio de cada petición (`MiddlewareAcueducto`): en modo Local desde `appsettings`, en Nube desde el claim de la sesión o el subdominio.
2. **EF Core**: toda entidad `IDeAcueducto` lleva un filtro global por `AcueductoId`; `InterceptorAislamientoEscritura` asigna el valor al insertar y rechaza cambios sobre filas ajenas.
3. **SQL Server**: `InterceptorSesionSql` fija `SESSION_CONTEXT('AcueductoId')` al abrir cada conexión y la política de Row-Level Security de `Persistencia/Sql/rls.sql` filtra y bloquea filas ajenas, incluso ante SQL crudo.

## Auditoría inmutable

`InterceptorAuditoria` escribe un registro por cada inserción, modificación o eliminación con los valores antes y después y un hash SHA-256 encadenado con el registro anterior del acueducto. La aplicación rechaza modificar o borrar la bitácora; en SQL Server un trigger lo impide además por SQL crudo. `Trabajos` verifica la cadena a diario.

## Ejecutar

```bash
dotnet build
dotnet test                      # 28 pruebas; la de RLS necesita Docker (Testcontainers) y se omite sin él
dotnet run --project src/AcueductoComunitario.Web
```

Configuración en `appsettings.json`, sección `AcueductoComunitario`: `Modo` (`Local` o `Nube`), `AcueductoLocalId`, `DominioBase`, `RutaArchivos`. La cadena de conexión es `ConnectionStrings:Acueducto`.

Las migraciones (esquema y Row-Level Security) se aplican solas al arrancar Api, Web o Trabajos; `dotnet AcueductoComunitario.Api.dll --solo-migrar` las aplica y termina. Instalación local mínima: `instalador/Instalar-Local.ps1`.

Ingreso: la primera vez `/ingresar` lleva a `/configuracion-inicial`, que crea el primer administrador (y en modo Nube, el acueducto). La API emite JWT en `POST /api/v1/sesion` (acceso 15 min, refresh 30 días con rotación).

## Hoja de ruta

| Fase | Fechas | Entrega |
| --- | --- | --- |
| 0 · Cimientos | 27 dic 2026 a 16 ene 2027 | Solución, multi-acueducto, Identity, auditoría, Ley 1581, CI, instalador mínimo |
| 1 · Ciclo comercial | 18 ene a 27 feb 2027 | Predios, tarifas por rangos, planillas, lecturas, factura PDF con QR, recaudo, caja |
| 2 · Campo | 1 mar a 10 abr 2027 | PWA sin señal con foto, GPS, cola idempotente y OCR |
| 3 · Suscriptor y cobro | 12 abr a 22 may 2027 | Portal, página pública, cartera, comunicaciones, Wompi |
| 4 · Operación | 24 may a 3 jul 2027 | PQRS, órdenes de trabajo, mantenimiento, inventario, mapa, calidad del agua |
| 5 · Finanzas y cumplimiento | 5 jul a 28 ago 2027 | Contabilidad PUC, presupuesto, PUEAA, SUI, actas, gestión documental |
| 6 · Empaquetado y nube | 30 ago a 2 oct 2027 | Instalador, respaldos cifrados, licencia, migrador, paso de nube a local, panel del proveedor |

Piloto: Acueducto Comunitario de la Junta de Acción Comunal de Tobía Chica.

## Pendiente de la fase 0

- MFA con TOTP para administradores en nube.
- Prototipo de la PWA de campo (cámara y GPS) en dos celulares reales.
