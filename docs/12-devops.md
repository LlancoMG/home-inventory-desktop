# 12 · Repositorios, DevOps y despliegue

*Proyecto Inventario del Hogar · Documento 12 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Repositorios

Un repositorio **privado** en GitHub, `home-inventory-desktop`, con Domain, Application, Infrastructure, Desktop, pruebas, todo el `docs/`, `AGENTS.md` y `CLAUDE.md`. Licencia: ninguna por ahora (todos los derechos reservados); se decide al comercializar.

El repositorio `home-inventory-mobile` quedó fuera del proyecto con ADR-024: se borró la copia local y el remoto en GitHub no se modificó.

## 2. Flujo de Git

- **Trunk-based con ramas cortas:** `main` siempre estable; cada tarea en una rama `tipo/T-X.XX-descripcion` y un Pull Request, aunque se trabaje solo (deja historial y activa la CI).
- **Commits convencionales** con descripción en español: `feat(app): agrega traslado parcial de lotes`.
- Tipos: `feat`, `fix`, `docs`, `refactor`, `test`, `perf`, `build`, `ci`, `chore`. Alcances: `domain`, `app`, `data`, `desktop`, `docs`, `ci`, `deps`, `tests`.
- Se integra con *squash merge* para historial limpio. El merge lo hace el usuario.
- **Nota sobre protección de ramas:** en repositorios privados del plan gratuito de GitHub las reglas de protección de rama pueden no estar disponibles (verificar). T-0.10 registra que se configuraron hooks Husky.Net, pero el checkout actual no versiona su configuración; no se puede reproducir ni dar por vigente esa protección local.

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
| `HomeInventory.sln` | Solución actual del repositorio de escritorio |

## 5. Integración continua (GitHub Actions)

**`ci.yml`** (en cada push y PR), sobre `windows-latest`:

- Restaura, compila con `-warnaserror` en `Release` y ejecuta las pruebas con cobertura.
- Revisa paquetes vulnerables con `dotnet list package --vulnerable --include-transitive --format json` y **falla** si encuentra alguno, directo o transitivo (`T-11.05`). Lee el JSON para no depender del idioma de la salida.
- Sube `TestResults` como artefacto `cobertura`.
- El umbral automático de cobertura y el chequeo global de `dotnet format` quedan pendientes hasta normalizar la codificación histórica (ver `docs/11`); las tareas nuevas verifican sus archivos con `dotnet format --include`.

**Publicación del escritorio (T-12.04, ADR-025):**
- `./tools/publish-release.ps1 -Version X.Y.Z` (local, no en CI):
  - restaura `vpk` 1.2.161 (`.config/dotnet-tools.json`);
  - hace `dotnet publish` `win-x64` autocontenido con `-p:Version`;
  - empaqueta con Velopack en `artifacts/release/X.Y.Z` (ignorado por git).
- El archivo que se entrega es `HomeInventory-win-Setup.exe`. También quedan el `.nupkg` completo, un `.zip` portable y los índices `RELEASES` y `releases.win.json`, por si más adelante se activa la actualización automática.
- La app no busca actualizaciones: cada versión se instala con su `Setup.exe` encima de la anterior. Instala en `%LOCALAPPDATA%\HomeInventory`; los datos quedan en `%LOCALAPPDATA%\InventarioDelHogar`.
- El instalador no está firmado. Un flujo de CI que publique Releases necesita una decisión nueva del usuario.

Actualmente el único workflow es `.github/workflows/ci.yml`.

Los minutos de Actions del plan gratuito alcanzan para uso personal (verificar el cupo vigente en repositorios privados). Se usa caché de paquetes para acelerar.

## 6. Dependencias y secretos

- **Dependabot** (gratuito, `.github/dependabot.yml`, `T-11.05`): revisa cada lunes NuGet y GitHub Actions y abre hasta 5 PR por ecosistema (`chore(deps)` y `ci(deps)`). Los PR pasan por la CI y la revisión habitual; no se fusionan solos.
- Secretos solo en *GitHub Secrets* y `user-secrets` local; nunca en el repositorio. La clave de recuperación de la base se guardan fuera del repo y con copia segura.
- El asistente (F14) no usa secretos de CI: sus pruebas emplean `HttpMessageHandler` falsos. El token de Telegram y la clave de Gemini se configuran en la app y se guardan con DPAPI; nunca se versionan ni se pasan a GitHub Actions.

## 7. Entornos

| Entorno | Descripción |
|---|---|
| Desarrollo | Base de prueba con datos generados, registros detallados |
| Uso personal | App instalada, datos reales cifrados, respaldos |
| Futuro (nube) | Servicio en contenedor Docker con PostgreSQL |

La configuración se lee de `appsettings.json` y variables de entorno, para que el mismo código corra igual en la PC o en un contenedor.

## 8. Documentación del repositorio

- `README.md` con descripción, capturas y GIF de demostración, requisitos, cómo compilar y cómo ejecutar (prioridad baja, F12).
- `docs/` con los 16 documentos y `docs/adr/` con las decisiones.
- `CONTRIBUTING.md` no hace falta (trabajo en solitario); las reglas viven en `AGENTS.md` y el documento 14.

## 9. Documentos relacionados

06 Conectividad · 11 Calidad · 14 Reglas para agentes
