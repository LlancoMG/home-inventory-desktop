# ADR-025 · Instalador con Velopack, sin búsqueda de actualizaciones

Estado: Aceptada
Fecha: 2026-12-10

## Contexto

Hasta F12 la app se ejecutaba compilándola desde el repositorio (`ejecutar_escritorio.bat`). El hito M5 pide un instalador (T-12.04) y el documento 12 dejaba abiertas tres opciones: Velopack, MSIX o Inno Setup. El repositorio es privado, así que la app no puede leer las Releases de GitHub sin guardar un token, y la CI de GitHub Actions hoy no arranca por un problema de la cuenta.

## Decisión

El usuario aprobó **Velopack 1.2.161** (MIT) y eligió **solo instalador, sin búsqueda de actualizaciones**, empaquetado con un **script local**:

- `Program.Main` llama a `VelopackApp.Build().Run()` antes de crear la `App` de WPF. Así se atienden los ganchos de instalación y desinstalación, que crean y quitan los accesos directos.
- `tools/publish-release.ps1 -Version X.Y.Z`:
  - publica `win-x64` autocontenido (no hace falta instalar .NET);
  - empaqueta con `vpk` 1.2.161, herramienta local de dotnet declarada en `.config/dotnet-tools.json`;
  - deja el resultado en `artifacts/release/X.Y.Z`, ignorado por git.
- El id del paquete es `HomeInventory`, así que la app se instala en `%LOCALAPPDATA%\HomeInventory`. Los datos siguen en `%LOCALAPPDATA%\InventarioDelHogar`. Velopack borra su carpeta al desinstalar, por eso las dos carpetas nunca deben coincidir. `InstallerTests` lo comprueba.
- Una versión nueva se instala ejecutando su `HomeInventory-win-Setup.exe` encima de la anterior.
- Configuración muestra la versión instalada.

## Alternativas

- **Actualización automática desde una carpeta o una URL:** se descartó por ahora. Velopack ya está integrado, así que agregarla más adelante solo requiere `UpdateManager` y un origen (`SimpleFileSource` o una URL).
- **GitHub Releases:** con el repositorio privado exige un token guardado en cada PC.
- **MSIX:** requiere firmar con un certificado de confianza para instalarse sin pasos manuales.
- **Inno Setup:** no actualiza en sitio con la misma facilidad y suma un instalador aparte que mantener.

## Consecuencias

- El instalador pesa unos 97 MB porque incluye el runtime de .NET.
- No está firmado: Windows SmartScreen puede advertir al ejecutarlo («Más información» › «Ejecutar de todos modos»). Firmarlo exige un certificado, que no es gratuito.
- El empaquetado se hace a mano en una PC con el SDK. Un flujo de CI que lo automatice necesita una decisión nueva del usuario.
