# 12 · Repositorios, DevOps y despliegue

*Proyecto Inventario del Hogar · Documento 12 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Repositorios

Dos repositorios **privados** en GitHub, separados como se pidió:

| Repositorio | Contiene |
|---|---|
| `home-inventory-desktop` | Domain, Application, Infrastructure, Api, Desktop, pruebas, todo el `docs/`, `AGENTS.md`, `CLAUDE.md` |
| `home-inventory-mobile` | App Android, pruebas, `contract/openapi.json`, su propio `AGENTS.md` y copia de los documentos 06, 08 y 14 |

El nexo entre ambos es **solo el contrato OpenAPI** (documento 06). Licencia: ninguna por ahora (todos los derechos reservados); se decide al comercializar.

## 2. Flujo de Git

- **Trunk-based con ramas cortas:** `main` siempre estable; cada tarea en una rama `tipo/T-X.XX-descripcion` y un Pull Request, aunque se trabaje solo (deja historial y activa la CI).
- **Commits convencionales** con descripción en español: `feat(app): agrega traslado parcial de lotes`.
- Tipos: `feat`, `fix`, `docs`, `refactor`, `test`, `perf`, `build`, `ci`, `chore`. Alcances: `domain`, `app`, `data`, `api`, `desktop`, `mobile`, `docs`, `ci`, `deps`, `tests`.
- Se integra con *squash merge* para historial limpio. El merge lo hace el usuario.
- **Nota sobre protección de ramas:** en repositorios privados del plan gratuito de GitHub las reglas de protección de rama pueden no estar disponibles (verificar). Por eso se refuerza con **hooks locales** (Husky.Net, gratuito) que impiden commits directos a `main` y validan el formato del mensaje, además de las reglas para agentes.

## 3. Versionado y registro de cambios

- **SemVer** (`0.1.0`, `0.2.0`, ... `1.0.0`) con etiquetas `v0.1.0`.
- `CHANGELOG.md` generado a partir de los commits convencionales (herramienta gratuita como git-cliff).
- Hitos: M1 = `0.1.0`, M2 = `0.2.0`, M3 = `0.3.0`, M5 = `1.0.0`.

## 4. Archivos de configuración de la solución

| Archivo | Función |
|---|---|
| `global.json` | Fija la versión del SDK de .NET |
| `Directory.Build.props` | `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, analizadores |
| `Directory.Packages.props` | Gestión central de versiones de paquetes NuGet |
| `.editorconfig` | Estilo y reglas de nomenclatura |
| `.gitignore` y `.gitattributes` | Exclusiones y finales de línea |
| `HomeInventory.slnx` | Solución (formato por defecto en .NET 10) |

## 5. Integración continua (GitHub Actions)

**`ci.yml`** (en cada push y PR), sobre `windows-latest`:

- Restaura, compila con `-warnaserror` en `Release` y ejecuta las pruebas con cobertura.
- Revisa paquetes vulnerables con `dotnet list package --vulnerable --include-transitive`.
- Ejecuta `scripts/export-openapi.ps1`, que genera `contract/openapi.json` desde el host de pruebas y lo sube como artefacto `openapi`.
- Sube `TestResults` como artefacto `cobertura`.
- El umbral automático de cobertura y el chequeo global de `dotnet format` quedan pendientes hasta normalizar la codificación histórica (ver `docs/11`); las tareas nuevas verifican sus archivos con `dotnet format --include`.

**`release.yml`** (al crear una etiqueta `v*`):
- Escritorio: `dotnet publish` para `win-x64` autocontenido; empaquetado en instalador (Velopack, MIT, con autoactualización, o MSIX / Inno Setup como alternativa).
- Móvil: compilar el APK en Release y **firmarlo** con un keystore guardado en *GitHub Secrets*.
- Adjuntar los binarios a la Release del repositorio.

Los minutos de Actions del plan gratuito alcanzan para uso personal (verificar el cupo vigente en repositorios privados). Se usa caché de paquetes para acelerar.

## 6. Dependencias y secretos

- **Dependabot** (gratuito) para actualizaciones de NuGet y de Actions.
- Secretos solo en *GitHub Secrets* y `user-secrets` local; nunca en el repositorio. El keystore y la clave de recuperación de la base se guardan fuera del repo y con copia segura.

## 7. Entornos

| Entorno | Descripción |
|---|---|
| Desarrollo | Base de prueba con datos generados, registros detallados |
| Uso personal | App instalada, datos reales cifrados, respaldos |
| Futuro (nube) | Contenedor Docker de `HomeInventory.Server` con PostgreSQL |

La configuración se lee de `appsettings.json` y variables de entorno, para que el mismo código corra igual en la PC o en un contenedor.

## 8. Documentación del repositorio

- `README.md` con descripción, capturas y GIF de demostración, requisitos, cómo compilar y cómo ejecutar (prioridad baja, F12).
- `docs/` con los 16 documentos y `docs/adr/` con las decisiones.
- `CONTRIBUTING.md` no hace falta (trabajo en solitario); las reglas viven en `AGENTS.md` y el documento 14.

## 9. Documentos relacionados

06 API · 08 Móvil · 11 Calidad · 14 Reglas para agentes
