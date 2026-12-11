# Inventario del Hogar

Aplicación local-first de inventario doméstico para Windows: **qué tengo, cuánto queda y dónde está**. Los espacios se dibujan en un plano 2D y se ven en 3D. Cada artículo tiene lotes, fotos y vencimientos, y la app avisa de stock bajo, vencimientos, garantías y préstamos. El acceso desde el celular se hace con el asistente opcional de Telegram alojado en la app; no hay app móvil ni API HTTP (ADR-024).

## Capturas

> **Pendiente (lo hace el usuario):** guardar las imágenes en `docs/images/` con estos nombres y quitar los comentarios `<!-- -->` de abajo.
>
> | Archivo | Qué mostrar |
> |---|---|
> | `docs/images/plano-2d.png` | Ventana principal con el plano 2D, una habitación seleccionada y su contenido |
> | `docs/images/vista-3d.png` | Editor 3D con muebles y paredes |
> | `docs/images/articulo.png` | Editor de un artículo con lotes y fecha de vencimiento |
> | `docs/images/avisos.png` | Panel de notificaciones o de préstamos |
> | `docs/images/tema-claro.png` | La ventana principal en tema claro |
> | `docs/images/recorrido.gif` | GIF corto: buscar un artículo, ver dónde está en el plano y abrirlo en 3D |

<!--
![Plano principal 2D](docs/images/plano-2d.png)
![Editor 3D](docs/images/vista-3d.png)
![Editor de artículo](docs/images/articulo.png)
![Avisos y préstamos](docs/images/avisos.png)
![Tema claro](docs/images/tema-claro.png)
![Recorrido: buscar, ubicar y ver en 3D](docs/images/recorrido.gif)
-->

## Funciones

- **Espacios jerárquicos** (casa → habitación → mueble → estante → caja) en un plano principal único 2D, con paredes, puertas y aberturas. La búsqueda resalta el contenedor en el plano.
- **Editor 3D** con arrastre, altura, tamaño por eje, giro y duplicado. Comparte con el plano 2D un único historial de deshacer y rehacer.
- **Artículos** con categorías, campos propios, lotes, movimientos de stock, fotos y búsqueda FTS5 (también por código de barras).
- **Avisos dentro de la app:** vencimientos, stock mínimo, garantías y préstamos. Préstamos con devolución.
- **Asistente de Telegram** opcional, con Gemini: altas por foto, texto o voz, consultas, préstamos y resumen diario.
- **Seguridad:** base SQLite cifrada (SQLCipher), fotos cifradas, cuentas con roles, auditoría y respaldos diarios verificados con restauración.
- **Registro de errores** local sin secretos, visible desde Configuración.
- **Accesibilidad:** textos en `Resources/Strings.resx`, nombres para lectores de pantalla y temas claro y oscuro con contraste WCAG AA.

La documentación completa está en [`docs/00-indice.md`](docs/00-indice.md). El plan y el estado de cada tarea están en [`docs/13-planificacion.md`](docs/13-planificacion.md).

## Instalación

1. Genera el instalador (ver «Publicar una versión») o usa uno ya generado.
2. Ejecuta `HomeInventory-win-Setup.exe`. No pide permisos de administrador. Instala en `%LOCALAPPDATA%\HomeInventory` y crea accesos directos en el escritorio y el menú Inicio.
3. El instalador no está firmado. Si Windows SmartScreen advierte, elige «Más información» › «Ejecutar de todos modos».

Los datos viven en `%LOCALAPPDATA%\InventarioDelHogar`: base cifrada, fotos, respaldos y registros. Instalar una versión nueva encima o desinstalar no los toca. La app no busca actualizaciones; cada versión nueva se instala con su `Setup.exe` (ADR-025). La versión instalada se ve al final de Configuración.

## Requisitos para desarrollar

- Windows 10/11 para ejecutar WPF.
- .NET SDK 10; `global.json` selecciona la línea 10.0.

## UX/UI

La guía reutilizable para la interfaz WPF está en
[`../../.github/skills/desktop-ux-ui/SKILL.md`](../../.github/skills/desktop-ux-ui/SKILL.md). Los estilos compartidos están en `src/HomeInventory.Desktop/Themes/` (documento 07, §8.1).

## Comandos

Ejecuta desde la raíz de este repositorio:

```powershell
dotnet build HomeInventory.sln -warnaserror
dotnet test HomeInventory.sln -m:1
dotnet format HomeInventory.sln --verify-no-changes
dotnet run --project src/HomeInventory.Desktop
```

Para abrir el escritorio sin mostrar una consola, ejecuta `ejecutar_escritorio.vbs`. Si necesitas compilar primero, usa `ejecutar_escritorio.bat`.

`dotnet format` sobre toda la solución todavía marca la codificación de archivos antiguos (documento 11). Las tareas nuevas verifican sus archivos con `--include`.

## Publicar una versión

```powershell
./tools/publish-release.ps1 -Version 1.0.0
```

El script restaura `vpk` (herramienta local de dotnet) y publica `win-x64` autocontenido. Luego empaqueta con Velopack en `artifacts/release/1.0.0/`, donde queda `HomeInventory-win-Setup.exe`. Detalle en el documento 12.

### Validación registrada

El 2026-12-10, con .NET SDK 10.0.402, tras T-12.04: `dotnet test HomeInventory.sln -c Release -m:1` pasó las 1.872 pruebas (Domain 1.060 y Desktop 812). Esta ejecución no recopiló cobertura; consulta CI para una medición de cobertura vigente.
