# 02 · Arquitectura general

*Proyecto Inventario del Hogar · Documento 02 de 15 · v0.2 · 9 de diciembre de 2026*

## 1. Visión general

Arquitectura **local-first**: los datos viven en la PC del usuario. La PC ejecuta la aplicación de escritorio y, dentro del mismo proceso, la evaluación periódica de alertas y el asistente opcional de Telegram. El acceso desde el celular se hace solo con ese bot; la PC no abre puertos ni expone una API HTTP (ADR-024).

```mermaid
flowchart LR
  subgraph PC[PC con Windows]
    UI[Desktop WPF] --> APP[Application]
    BG[Evaluación de alertas] --> APP
    BOT[Asistente Telegram] --> APP
    APP --> DOM[Domain]
    APP --> INF[Infrastructure]
    INF --> DB[(SQLite cifrada)]
    INF --> FS[Fotos cifradas]
  end
  BOT -.->|long polling HTTPS| TG[Telegram Bot API]
  BOT -.->|HTTPS| GEM[Gemini API]
  CEL[Celular con Telegram] -.-> TG
```

## 2. Capas y responsabilidades

| Capa | Proyecto | Responsabilidad | Documento |
|---|---|---|---|
| Dominio | `HomeInventory.Domain` | Entidades, reglas de negocio, valores, eventos. No depende de nada | 03 |
| Aplicación | `HomeInventory.Application` | Casos de uso, validación, puertos (interfaces), DTO | 04 |
| Infraestructura | `HomeInventory.Infrastructure` | EF Core, SQLite cifrada, fotos, claves, Telegram y Gemini por HTTP, reloj | 05 |
| Escritorio | `HomeInventory.Desktop` | WPF, MVVM, plano 2D, vista 3D, evaluación de alertas y host del asistente de Telegram | 07 |
| Transversal | conectividad, notificaciones, seguridad, calidad, DevOps | Conexiones salientes, alertas, cifrado, pruebas, CI | 06, 09 a 12 |

## 3. Reglas de dependencia

- `Domain` no referencia nada.
- `Application` referencia solo `Domain`.
- `Infrastructure` referencia `Application` y `Domain`, e implementa los puertos definidos en `Application`.
- `Desktop` usa `Application`; `Infrastructure` solo se referencia en la **raíz de composición** (donde se arman los servicios).
- El escritorio y el asistente llaman a los casos de uso **directamente**, en el mismo proceso, y ejecutan exactamente la misma lógica.

## 4. Organización interna: capas con carpetas por funcionalidad

Se usa Clean Architecture simplificada: capas separadas, pero dentro de `Application` el código se agrupa por funcionalidad (vertical slices) para no saltar entre carpetas.

```text
HomeInventory.Application/
  Spaces/        CreateSpace, MoveSpace, GetSpaceTree ...
  Items/         CreateItem, UpdateItem, GetItemDetail ...
  Stock/         AddStock, RemoveStock, TransferLot ...
  Loans/         LendItem, ReturnLoan ...
  Notifications/ EvaluateAlerts, MarkAsRead ...
  Users/         Login, Register ...
  Assistant/     Intenciones, orquestador y puertos del bot (F14)
  Common/        Result, errores, abstracciones (IClock, ICurrentUser)
```

El asistente de Telegram (F14) es opcional y sigue la misma regla: `Application` define las intenciones y los puertos; `Infrastructure` implementa el transporte de Telegram, el cliente de Gemini y el almacenamiento DPAPI de secretos; `Desktop` aloja el ciclo de vida y conecta el asistente con los casos de uso existentes.

No se usa MediatR (pasó a licencia comercial). Cada caso de uso es una clase con un método `HandleAsync`.

## 5. Estructura de la solución

```text
home-inventory-desktop/
  AGENTS.md  CLAUDE.md  memory.md
  .github/workflows/ci.yml
  docs/  00-indice.md ... 15-adr.md  adr/
  src/
    HomeInventory.Domain/
    HomeInventory.Application/
    HomeInventory.Infrastructure/
    HomeInventory.Desktop/        WPF (alertas periódicas y asistente de F14)
  tests/
    HomeInventory.Domain.Tests/
    HomeInventory.Desktop.Tests/
  HomeInventory.sln  Directory.Build.props  Directory.Packages.props
  global.json  .editorconfig
```

Proyectos de prueba por capas adicionales y benchmarks siguen siendo posibilidades futuras; no forman parte de la solución actual.

## 6. Flujo de ejemplo: cargar un artículo desde el celular

1. El usuario envía una foto o un texto al bot de Telegram desde un chat autorizado.
2. `AssistantHostService` recibe el mensaje por long polling y comprueba la lista blanca.
3. El asistente interpreta el pedido (búsqueda local primero; Gemini solo si hace falta) y muestra en el chat nombre, cantidad y destino.
4. Tras la confirmación con botones, se llama al caso de uso correspondiente (por ejemplo, `CreateItemHandler`) en el mismo proceso.
5. Se guardan el artículo, el lote y el movimiento en una sola transacción; el escritorio ve el cambio al refrescar.

## 7. Decisiones transversales

- **Errores esperados** con `Result<T>`; excepciones solo para fallos inesperados.
- **Identificadores** `Guid` v7 (ordenables y generables sin servidor).
- **Fechas** siempre en UTC mediante `IClock`.
- **Eliminación lógica** (`DeletedAtUtc`) y control de versiones por registro (`Version`).
- **Todo dato pertenece a un hogar** (`HouseholdId`) desde el día uno, aunque hoy haya uno solo.
- **Registros** de errores locales (Serilog en `logs` de la carpeta de datos, T-12.02, y auditoría del asistente), sin telemetría hacia terceros.
- **Textos de interfaz** en español.
- **Integraciones externas** solo salientes (Telegram y Gemini por HTTPS); no abren puertos. La salida del modelo es datos no confiables: se valida contra un esquema cerrado y nunca escribe en la base sin confirmación humana.

## 8. Stack tecnológico (todo gratuito)

| Área | Tecnología | Motivo |
|---|---|---|
| Plataforma | .NET 10 (LTS), C# | Versión de soporte largo vigente |
| Escritorio | WPF + CommunityToolkit.Mvvm | Madura, estable, ideal para Windows |
| 2D | WPF (Canvas) y SkiaSharp si hiciera falta | Simple para empezar |
| 3D | HelixToolkit.Wpf | 3D sin salir de C# |
| Datos | EF Core + SQLite + SQLCipher | Archivo único, cifrado, rápido |
| Búsqueda | SQLite FTS5 | Texto completo integrado |
| Tareas | `PeriodicTimer` en `AlertEvaluationService` | Sin dependencias extra |
| Asistente | Telegram Bot API y Google Gemini API por `HttpClient` | Long polling y visión sin SDK ni puertos públicos |
| Imágenes | SkiaSharp | Miniaturas y dibujo, licencia MIT |
| Pruebas | xUnit, Shouldly, NSubstitute, Coverlet | Gratuitas y activas |
| CI/CD | GitHub Actions | Gratis para uso personal |

## 9. Escalabilidad prevista

| Hoy | Cuando crezca |
|---|---|
| SQLite en la PC | PostgreSQL (cambia el proveedor de EF Core, la búsqueda y el cifrado) |
| Asistente dentro de la app de escritorio | Worker o servicio aparte que reutiliza Application |
| Un hogar | Multihogar (ya existe `HouseholdId` en todo) |

## 10. Documentos relacionados

00 Índice · 03 Dominio · 04 Aplicación · 05 Datos · 06 Conectividad · 15 Registro de decisiones
