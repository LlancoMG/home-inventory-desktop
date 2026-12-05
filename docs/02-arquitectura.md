# 02 · Arquitectura general

*Proyecto Inventario del Hogar · Documento 02 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Visión general

Arquitectura **local-first**: los datos viven en la PC del usuario. La PC ejecuta la aplicación de escritorio y, dentro del mismo proceso, un servidor HTTP ligero. El celular se conecta a ese servidor a través de una red privada (Tailscale). Si la PC está apagada, el celular muestra un error de conexión.

```mermaid
flowchart LR
  subgraph PC[PC con Windows]
    UI[Desktop WPF] --> APP[Application]
    API[Api Kestrel] --> APP
    BG[Tareas en segundo plano] --> APP
    APP --> DOM[Domain]
    APP --> INF[Infrastructure]
    INF --> DB[(SQLite cifrada)]
    INF --> FS[Fotos cifradas]
  end
  MOB[Movil Android MAUI] -->|HTTPS por Tailscale| API
```

## 2. Capas y responsabilidades

| Capa | Proyecto | Responsabilidad | Documento |
|---|---|---|---|
| Dominio | `HomeInventory.Domain` | Entidades, reglas de negocio, valores, eventos. No depende de nada | 03 |
| Aplicación | `HomeInventory.Application` | Casos de uso, validación, puertos (interfaces), DTO | 04 |
| Infraestructura | `HomeInventory.Infrastructure` | EF Core, SQLite cifrada, fotos, claves, Open Food Facts, reloj | 05 |
| API | `HomeInventory.Api` | Endpoints HTTP, autenticación JWT, contrato OpenAPI | 06 |
| Escritorio | `HomeInventory.Desktop` | WPF, MVVM, plano 2D, vista 3D, host de la API | 07 |
| Móvil | `HomeInventory.Mobile` (repo aparte, esperado) | Cliente Android MAUI de la API; las fuentes no están presentes en el checkout actual | 08 |
| Transversal | notificaciones, seguridad, calidad, DevOps | Alertas, cifrado, pruebas, CI | 09 a 12 |

## 3. Reglas de dependencia

- `Domain` no referencia nada.
- `Application` referencia solo `Domain`.
- `Infrastructure` referencia `Application` y `Domain`, e implementa los puertos definidos en `Application`.
- `Api` y `Desktop` usan `Application`; `Infrastructure` solo se referencia en la **raíz de composición** (donde se registra la inyección de dependencias).
- `Mobile` no referencia código del escritorio: solo conoce el contrato OpenAPI.
- El escritorio llama a los casos de uso **directamente** (en el mismo proceso); el móvil lo hace por HTTP. Ambos ejecutan exactamente la misma lógica.

## 4. Organización interna: capas con carpetas por funcionalidad

Se usa Clean Architecture simplificada: capas separadas, pero dentro de `Application` el código se agrupa por funcionalidad (vertical slices) para no saltar entre carpetas.

```text
HomeInventory.Application/
  Spaces/        CreateSpace, MoveSpace, GetSpaceTree ...
  Items/         CreateItem, UpdateItem, GetItemDetail ...
  Stock/         AddStock, RemoveStock, TransferLot ...
  Loans/         LendItem, ReturnLoan ...
  Notifications/ EvaluateAlerts, MarkAsRead ...
  Auth/          Login, Register ...
  Common/        Result, errores, abstracciones (IClock, ICurrentUser)
```

No se usa MediatR (pasó a licencia comercial). Cada caso de uso es una clase con un método `HandleAsync`, registrada en la inyección de dependencias.

## 5. Estructura de la solución (repo escritorio)

```text
home-inventory-desktop/
AGENTS.md  CLAUDE.md
.github/workflows/ci.yml
contract/openapi.json  scripts/export-openapi.ps1
docs/  00-indice.md ... 15-adr.md  adr/
  src/
    HomeInventory.Domain/
    HomeInventory.Application/
    HomeInventory.Infrastructure/
    HomeInventory.Api/            biblioteca con los endpoints
    HomeInventory.Desktop/        WPF (host de la API)
  tests/
  HomeInventory.Domain.Tests/
  HomeInventory.Api.TestHost/
  HomeInventory.Api.Tests/
  HomeInventory.Desktop.Tests/
HomeInventory.sln  Directory.Build.props  Directory.Packages.props
  global.json  .editorconfig

home-inventory-mobile/             repositorio separado
.gitignore  AGENTS.md  README.md
# El checkout actual aún no contiene la solución, el código, las pruebas ni el contrato móvil.
```

`HomeInventory.Server`, proyectos de prueba por capas adicionales y benchmarks siguen siendo posibilidades futuras; no forman parte de la solución actual.

## 6. Flujo de ejemplo: mover un artículo desde el celular

1. La app móvil envía `POST /api/v1/stock-lots/{id}/transfer` con el token JWT.
2. La API valida el token y construye el comando.
3. `TransferLotHandler` valida las reglas del dominio (jerarquía, cantidades).
4. Se guardan el lote y el movimiento en una sola transacción.
5. La capa de aplicación crea un aviso `ChangedByOther` para cada uno de los demás miembros del hogar.
6. La respuesta vuelve al celular; el escritorio ve el cambio al refrescar.

## 7. Decisiones transversales

- **Errores esperados** con `Result<T>`; excepciones solo para fallos inesperados.
- **Identificadores** `Guid` v7 (ordenables y generables sin servidor, clave para la sincronización futura).
- **Fechas** siempre en UTC mediante `IClock`.
- **Eliminación lógica** (`DeletedAtUtc`) y control de versiones por registro (`Version`).
- **Todo dato pertenece a un hogar** (`HouseholdId`) desde el día uno, aunque hoy haya uno solo.
- **Inyección de dependencias** con `Microsoft.Extensions.DependencyInjection`.
- **Registros** con Serilog en archivos locales rotativos.
- **Textos de interfaz** en archivos de recursos (`.resx`) para poder traducir.

## 8. Stack tecnológico (todo gratuito)

| Área | Tecnología | Motivo |
|---|---|---|
| Plataforma | .NET 10 (LTS), C# | Versión de soporte largo vigente |
| Escritorio | WPF + CommunityToolkit.Mvvm | Madura, estable, ideal para Windows |
| 2D | WPF (Canvas) y SkiaSharp si hiciera falta | Simple para empezar |
| 3D | HelixToolkit.Wpf | 3D sin salir de C# |
| Móvil | .NET MAUI (solo Android) | Misma tecnología y lenguaje |
| Datos | EF Core + SQLite + SQLCipher | Archivo único, cifrado, rápido |
| Búsqueda | SQLite FTS5 | Texto completo integrado |
| API | ASP.NET Core Minimal APIs + OpenAPI | Contrato claro para el móvil |
| Autenticación | JWT Bearer + PBKDF2 existente | Reutiliza las cuentas del escritorio |
| Tareas | `BackgroundService` + `PeriodicTimer` | Sin dependencias extra |
| Validación | FluentValidation | Reglas legibles |
| Imágenes | SkiaSharp | Miniaturas y dibujo, licencia MIT |
| Pruebas | xUnit, Shouldly, NSubstitute, Coverlet | Gratuitas y activas |
| Red privada | Tailscale (plan personal) | Sin abrir puertos del router |
| CI/CD | GitHub Actions | Gratis para uso personal |

## 9. Escalabilidad prevista

| Hoy | Cuando crezca |
|---|---|
| SQLite en la PC | PostgreSQL (cambia el proveedor de EF Core, la búsqueda y el cifrado) |
| API dentro de la app de escritorio | Proyecto `Server` como servicio o contenedor Docker |
| Un hogar | Multihogar (ya existe `HouseholdId` en todo) |
| Tailscale | Dominio con HTTPS y proveedor en la nube |
| Sin conexión: no soportado | Sincronización con cola de cambios (documento 06) |

## 10. Documentos relacionados

00 Índice · 03 Dominio · 04 Aplicación · 05 Datos · 15 Registro de decisiones
