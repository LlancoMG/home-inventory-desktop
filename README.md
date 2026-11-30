# Inventario del Hogar

Base inicial del cliente de escritorio para el inventario doméstico local-first.

## Estado actual

- Solución separada en `Domain`, `Application`, `Infrastructure`, `Api` y `Desktop`.
- Dominio inicial con jerarquía de espacios y reglas de lotes.
- Catálogo de espacios en memoria para validar el flujo de la interfaz.
- Ventana WPF inicial con buscador, árbol de espacios, plano 2D de demostración y panel de detalle.
- Endpoint de salud preparado en `/api/v1/health`.
- Pruebas unitarias xUnit para las reglas iniciales de espacios y lotes.
- Categorías con campos dinámicos y artículos con creación obligatoria del primer lote.
- Traslados parciales, fusión de lotes compatibles y movimientos de stock inmutables.
- Objetos de valor para dimensiones, posiciones y cantidades, con layout espacial absoluto.
- Persistencia inicial con EF Core y SQLite, filtros por hogar, eliminación lógica y concurrencia optimista.
- Spike SQLCipher/FTS5 verificado con búsqueda tolerante a tildes.
- Migración inicial EF Core y seeder idempotente de categorías del sistema.
- Búsqueda FTS5 indexada por hogar, con ranking y tolerancia a tildes.
- Base Application con resultados tipados, errores, usuario actual y puerto de datos.
- Gestor de clave maestra Windows con DPAPI y recuperación exportable.
- Casos de uso de espacios CU-01 a CU-07 (crear, actualizar, mover, eliminar con cascada opcional, árbol jerárquico, contenido y layout 2D/3D).
- Casos de uso de categorías CU-10 a CU-13 (crear, actualizar, definir campos dinámicos y listar con campos).

La preparación inicial todavía requiere completar Visual Studio Community con las cargas de escritorio y MAUI, Android SDK, Git/repositorios, ejercicios de aprendizaje, CI y hooks locales. Esas tareas permanecen sin marcar en `docs/13-planificacion.md` porque no hay evidencia ejecutable de que estén completas.

La persistencia SQLite cifrada, autenticación, casos de uso completos y la API alojada se incorporarán en las tareas siguientes del plan. La demostración actual no guarda datos.

## Requisitos

- SDK de .NET 10.
- Windows 10/11 para ejecutar el proyecto WPF.

## UX/UI

La guía reutilizable para mejorar la interfaz WPF está disponible en
`../../.github/skills/desktop-ux-ui/SKILL.md`. Define tokens visuales, estados de
interacción, accesibilidad y validaciones sin añadir dependencias de pago.

## Comandos

```powershell
dotnet build -warnaserror
dotnet run --project src/HomeInventory.Desktop
dotnet test --collect:"XPlat Code Coverage"
dotnet format --verify-no-changes
```

Para abrir el escritorio sin mostrar una consola, ejecuta
`ejecutar_escritorio.vbs`. Si necesitas compilar, usa antes
`ejecutar_escritorio.bat`.

La validación actual se ejecutó con .NET SDK 10.0.402: compilación completa sin warnings, 97 pruebas correctas y 88,33 % de cobertura de líneas, excluyendo migraciones generadas.

La arquitectura sigue los documentos de `docs/02-arquitectura.md`, `docs/03-dominio.md` y `docs/04-aplicacion.md`.