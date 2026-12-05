# AGENTS.md — Inventario del Hogar

Instrucciones para agentes de IA (GitHub Copilot, Claude y otros). Léelo completo antes de tocar código.
Las reglas detalladas están en `docs/14-reglas-agentes.md`. Si hay conflicto, prevalece ese documento.

## Proyecto

App de inventario doméstico: espacios jerárquicos (casa → habitación → mueble → estante → caja), artículos con lotes,
vencimientos, stock mínimo, préstamos y notificaciones dentro de la app. Plano principal 2D y editor 3D.
Cliente de escritorio (Windows, WPF) con API local y datos en SQLite cifrada.

- Índice de documentación: `docs/00-indice.md`
- Plan y tareas: `docs/13-planificacion.md` (cada tarea tiene un ID, por ejemplo `T-2.04`)
- Decisiones: `docs/15-adr.md` y `docs/adr/`

## Repositorios

| Repositorio | Contenido |
|---|---|
| `home-inventory-desktop` | Domain, Application, Infrastructure, Api, Desktop (WPF), tests, docs |
| `home-inventory-mobile` | Repositorio previsto para MAUI Android |

El móvil no debe referenciar código del escritorio; su integración es por HTTP y OpenAPI. **Estado verificado 2026-12-04:** el checkout móvil disponible solo versiona `.gitignore`, `AGENTS.md` y `README.md`; no hay solución, fuentes, pruebas ni contrato OpenAPI. La documentación móvil conserva informes históricos que no se pueden validar desde ese checkout. Comprueba siempre los archivos presentes antes de asumir que el cliente es compilable.

## Stack (todo gratuito, no agregar nada de pago)

.NET 10 LTS · C# · WPF · .NET MAUI (solo Android) · CommunityToolkit.Mvvm · EF Core + SQLite + SQLCipher ·
ASP.NET Core Minimal APIs · Serilog · FluentValidation · SkiaSharp · HelixToolkit.Wpf ·
xUnit + Shouldly + NSubstitute + Coverlet.
Evitar: MediatR, AutoMapper, FluentAssertions 8+, cualquier librería con licencia comercial.

## Comandos (desde la raíz de `home-inventory-desktop`)

```
dotnet build HomeInventory.sln -warnaserror
dotnet test HomeInventory.sln
dotnet format HomeInventory.sln --verify-no-changes
```

Última validación registrada: .NET SDK 10.0.402; 1.200 pruebas Desktop correctas (558 Domain, 73 API, 569 Desktop). Esa ejecución no recopiló cobertura.

## Reglas esenciales

1. Trabaja UNA tarea a la vez (salvo tareas muy relacionadas donde agrupar sea más eficiente; decláralo).
2. Flujo: leer tarea → implementar → probar la función → repetir hasta completarla → recién entonces actualizar documentación y marcar la tarea.
3. Nunca hagas commit ni push a `main`. Trabaja en ramas `tipo/T-X.XX-descripcion` y abre PR.
4. Commits convencionales: `tipo(alcance): descripción en español`. Ejemplo: `feat(app): agrega traslado de lotes entre espacios`.
5. No borres nada (archivos, código funcional, tests, migraciones, datos, secciones de docs) sin autorización explícita.
6. Los tests existentes no se borran; solo se modifican cuando se te pida.
7. Pide aprobación antes de: agregar paquetes, cambiar arquitectura o contrato de la API, crear migraciones destructivas, tocar CI o seguridad.
8. Respeta las capas: Domain no depende de nada; Application depende de Domain; Infrastructure implementa puertos de Application; Api y Desktop usan Application.
9. Toda la documentación y los comentarios van en español. Los identificadores van en inglés.
10. Ante la duda, pregunta antes de implementar.
11. La autorización previa para instalar APK solo aplica si el proyecto y un APK nuevo están disponibles. No reconstruyas el cliente desde artefactos ignorados o binarios locales; no hagas pruebas manuales en el dispositivo (usar la app, tomar capturas o manejar la pantalla). Valida con pruebas automatizadas, build y análisis estático, y pide al usuario la comprobación visual.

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

