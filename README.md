# Inventario del Hogar

Aplicación local-first de inventario doméstico para Windows. La solución reúne dominio, casos de uso, persistencia, API HTTP y cliente WPF; el cliente Android se mantiene en un repositorio separado.

## Estado actual

- Escritorio WPF con API ASP.NET Core alojada en el mismo proceso, acceso a SQLite cifrada y autenticación por cuentas del hogar.
- Casos de uso de espacios, categorías, artículos, lotes y movimientos de stock, búsqueda FTS5, adjuntos, préstamos y notificaciones.
- Plano principal 2D y escena/editor 3D con paredes, puertas y aberturas persistentes. La búsqueda resalta el contenedor en el plano principal, sin navegar a subplanos.
- Migraciones EF Core incrementales, pruebas de dominio, API y escritorio, y workflow de CI en GitHub Actions.
- El plan, los requisitos y la documentación de arquitectura están en [`docs/00-indice.md`](docs/00-indice.md) y [`docs/13-planificacion.md`](docs/13-planificacion.md).

### Estado del repositorio móvil

La documentación conserva el historial de implementación móvil, pero el checkout disponible de `home-inventory-mobile` no contiene una solución MAUI, código fuente, pruebas ni copia versionada del contrato OpenAPI. Por eso no se puede compilar ni validar el cliente móvil desde este workspace. Verifica [`docs/08-movil.md`](docs/08-movil.md) y el README de ese repositorio antes de asumir que esos artefactos están disponibles.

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

El 2026-12-04, con .NET SDK 10.0.402, `dotnet test HomeInventory.sln --no-restore` compiló la solución y pasó las 1.200 pruebas: Domain 558, API 73 y Desktop 569. Esta ejecución no recopiló cobertura; consulta CI para una medición de cobertura vigente.
