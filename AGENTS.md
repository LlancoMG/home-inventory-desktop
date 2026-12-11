# AGENTS.md — Inventario del Hogar

Instrucciones para agentes de IA (GitHub Copilot, Claude y otros). Léelo completo antes de tocar código.
Las reglas detalladas están en `docs/14-reglas-agentes.md`. Si hay conflicto, prevalece ese documento.

## Proyecto

App de inventario doméstico: espacios jerárquicos (casa → habitación → mueble → estante → caja), artículos con lotes,
vencimientos, stock mínimo, préstamos y notificaciones dentro de la app. Plano principal 2D y editor 3D.
Cliente de escritorio (Windows, WPF) con datos en SQLite cifrada. El acceso desde el celular es el asistente de Telegram alojado en la app; no hay app móvil ni API HTTP (ADR-024).

- Índice de documentación: `docs/00-indice.md`
- Plan y tareas: `docs/13-planificacion.md` (cada tarea tiene un ID, por ejemplo `T-2.04`)
- Decisiones: `docs/15-adr.md` y `docs/adr/`

## Repositorios

| Repositorio | Contenido |
|---|---|
| `home-inventory-desktop` | Domain, Application, Infrastructure, Desktop (WPF), tests, docs |

El repositorio `home-inventory-mobile` y la API HTTP se retiraron el 2026-12-09 (ADR-024). No los vuelvas a introducir sin una decisión nueva del usuario.

## Stack (todo gratuito, no agregar nada de pago)

.NET 10 LTS · C# · WPF · CommunityToolkit.Mvvm · EF Core + SQLite + SQLCipher ·
SkiaSharp · HelixToolkit.Wpf · Telegram Bot API y Gemini por `HttpClient` ·
xUnit + Shouldly + NSubstitute + Coverlet.
Evitar: MediatR, AutoMapper, FluentAssertions 8+, cualquier librería con licencia comercial.

## Comandos (desde la raíz de `home-inventory-desktop`)

```
dotnet build HomeInventory.sln -warnaserror
dotnet test HomeInventory.sln
dotnet format HomeInventory.sln --verify-no-changes
```

Última validación registrada (2026-12-11, T-11.07): .NET SDK 10.0.402; 1.922 pruebas (1.078 Domain, 844 Desktop), en `Release` con `-m:1`; todas correctas salvo `AssistantHostServiceTests.Running_DailySummaryDue_SendsPendingAlertsOncePerDay`, que falla después de las 9:00 desde T-14.14 (pendiente). Las pruebas Desktop corren en serie (`TestAssemblySettings.cs`) porque las vistas WPF/Helix en paralelo fallaban de forma intermitente. Esa ejecución no recopiló cobertura.

## Reglas esenciales

1. Trabaja UNA tarea a la vez (salvo tareas muy relacionadas donde agrupar sea más eficiente; decláralo).
2. Flujo: leer tarea → implementar → probar la función → repetir hasta completarla → recién entonces actualizar documentación y marcar la tarea.
3. Nunca hagas commit ni push a `main`. Trabaja en ramas `tipo/T-X.XX-descripcion` y abre PR.
4. Commits convencionales: `tipo(alcance): descripción en español`. Ejemplo: `feat(app): agrega traslado de lotes entre espacios`.
5. No borres nada (archivos, código funcional, tests, migraciones, datos, secciones de docs) sin autorización explícita.
6. Los tests existentes no se borran; solo se modifican cuando se te pida.
7. Pide aprobación antes de: agregar paquetes, cambiar arquitectura, crear migraciones destructivas, tocar CI o seguridad.
8. Respeta las capas: Domain no depende de nada; Application depende de Domain; Infrastructure implementa puertos de Application; Desktop usa Application.
9. Toda la documentación y los comentarios van en español. Los identificadores van en inglés.
10. Ante la duda, pregunta antes de implementar.
11. Valida con pruebas automatizadas, build y análisis estático, y pide al usuario la comprobación visual.
12. Si una tarea necesita una skill (Claude Code, catálogo de plugins o `.github/skills/`), instálala o cárgala directamente sin pedir permiso y sigue trabajando; solo gratuitas y de fuentes oficiales, y nómbralas en el informe final.
13. Toda interfaz nueva usa los estilos y colores de `Themes/` (`PrimaryButton`, `BaseButton`, `GhostButton`, `IconButton`, `DangerButton`, `PageTitle`, `SectionTitle`…; ver `docs/07-escritorio-2d-3d.md` §8.1). Nada de colores fijos ni plantillas de botón propias en las vistas.

## Nomenclatura

| Elemento | Estilo | Ejemplo |
|---|---|---|
| Variables locales y parámetros | `snake_case` descriptivo | `expiry_date`, `low_stock_items` |
| Campos privados | `_snake_case` | `_db_context` |
| Clases, propiedades, métodos, enums, interfaces | `PascalCase` (interfaces con `I`) | `StockLot`, `ExpiryDate`, `IClock` |
| Constantes | minúsculas con `_` (PENDIENTE DE CONFIRMAR, ver reglas §5) | `default_expiry_alert_days` |
| Métodos asíncronos | sufijo `Async` | `HandleAsync` |

Nombres descriptivos y ligados a su uso, sin abreviaturas. Comentarios solo cuando aclaren algo no obvio (el porqué), en español.

## Definición de terminado (resumen)

Compila sin warnings · tests pasan · cobertura del código nuevo ≥ 80 % · formato verificado · sin secretos · documentación actualizada ·
tarea marcada con fecha en `docs/13-planificacion.md` · commit convencional · informe final entregado.

## Contexto acumulativo (memory.md)

El archivo `memory.md` en la raíz del repositorio contiene el contexto acumulado del proyecto: qué se hizo, qué queda pendiente, decisiones clave y estado de la cobertura. Léelo al iniciar una sesión para orientarte rápidamente.

> **REGLA 12 — `memory.md`:** Al terminar cualquier tarea significativa (nueva función, decisión de arquitectura, refactor importante) **debes actualizar `memory.md`**. Agrega una línea en el historial y ajusta las secciones afectadas (casos de uso, infraestructura, próximas tareas, cobertura). El archivo **no puede superar 8.000 caracteres** (sin contar el encabezado con la regla). Si una actualización lo excedería, condensa o elimina detalles de versiones ya superadas antes de agregar.

