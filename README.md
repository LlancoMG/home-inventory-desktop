# Inventario del Hogar

Aplicación local-first de inventario doméstico para Windows. La solución reúne dominio, casos de uso, persistencia y cliente WPF. El acceso desde el celular se hace con el asistente opcional de Telegram alojado en la app; no hay app móvil ni API HTTP (ADR-024).

## Estado actual

- Escritorio WPF con SQLite cifrada, cuentas del hogar, evaluación periódica de alertas y asistente de Telegram con Gemini en el mismo proceso.
- Casos de uso de espacios, categorías, artículos, lotes y movimientos de stock, búsqueda FTS5, adjuntos, préstamos y notificaciones.
- Plano principal 2D y escena/editor 3D con paredes, puertas y aberturas persistentes. La búsqueda resalta el contenedor en el plano principal, sin navegar a subplanos.
- Migraciones EF Core incrementales, pruebas de dominio y escritorio, y workflow de CI en GitHub Actions.
- El plan, los requisitos y la documentación de arquitectura están en [`docs/00-indice.md`](docs/00-indice.md) y [`docs/13-planificacion.md`](docs/13-planificacion.md).

## Requisitos

- Windows 10/11 para ejecutar WPF.
- .NET SDK 10; `global.json` selecciona la línea 10.0.

## UX/UI

La guía reutilizable para la interfaz WPF está en
[`../../.github/skills/desktop-ux-ui/SKILL.md`](../../.github/skills/desktop-ux-ui/SKILL.md).

## Comandos

Ejecuta desde la raíz de este repositorio:

```powershell
dotnet build HomeInventory.sln -warnaserror
dotnet test HomeInventory.sln
dotnet format HomeInventory.sln --verify-no-changes
dotnet run --project src/HomeInventory.Desktop
```

Para abrir el escritorio sin mostrar una consola, ejecuta `ejecutar_escritorio.vbs`. Si necesitas compilar primero, usa `ejecutar_escritorio.bat`.

### Validación registrada

El 2026-12-09, con .NET SDK 10.0.402, tras retirar la API y el móvil, `dotnet test HomeInventory.sln -c Release -m:1` pasó las 1.474 pruebas: Domain 886 y Desktop 588. Esta ejecución no recopiló cobertura; consulta CI para una medición de cobertura vigente.
