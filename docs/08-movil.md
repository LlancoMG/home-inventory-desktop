# 08 · Móvil Android

*Proyecto Inventario del Hogar · Documento 08 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

La app móvil es una **herramienta para cargar, consultar y modificar** datos desde el celular, conectada a la PC. Repositorio propio: `home-inventory-mobile`. Proyecto: `HomeInventory.Mobile`.

## 2. Tecnología y alternativa liviana

| Tema | Decisión |
|---|---|
| Plataforma | **.NET MAUI** apuntando solo a Android (`net10.0-android`); se ignoran iOS, Mac y Windows para simplificar |
| Patrón | MVVM con `CommunityToolkit.Mvvm` y `CommunityToolkit.Maui`; navegación con Shell |
| Red | `HttpClient` con `Microsoft.Extensions.Http.Resilience`; cliente generado desde `contract/openapi.json` (Kiota o NSwag) |
| Sesión | Tokens en `SecureStorage` (Android Keystore) |
| Cámara y fotos | `MediaPicker` (cámara y galería) |
| Códigos de barras | `ZXing.Net.Maui` u otra biblioteca gratuita compatible con .NET 10 (se decide en un spike) |
| Tema | Oscuro por defecto, claro opcional |
| Pruebas | ViewModels con xUnit y NSubstitute; pruebas en dispositivo más adelante |

**Plan B (si MAUI complica el avance):** la tarea T-6.01 es un spike que decide con hechos. Alternativas livianas: una aplicación web instalable (PWA) servida por la API, o Avalonia para Android. Se activa solo con aprobación y se registra en un ADR.

## 3. Entorno de desarrollo

- Visual Studio con la carga de trabajo **.NET MAUI** y el SDK de Android.
- Probar siempre en **un celular real** con depuración por USB; el emulador sirve para casos puntuales.
- Permisos de Android: `INTERNET`, `CAMERA`. Sin tráfico HTTP sin cifrar.
- Distribución: APK firmado instalado manualmente (sin Play Store por ahora).

## 4. Pantallas (MVP)

| Pantalla | Función |
|---|---|
| Conexión | Dirección del servidor, prueba de conexión y estado |
| Inicio de sesión | Usuario y contraseña |
| Buscar | Buscador con lista de coincidencias y filtros |
| Detalle de artículo | Datos, foto, lotes, ubicación (ruta), acciones rápidas |
| Espacios | Árbol o lista navegable y contenido de cada espacio |
| Alta y edición | Formulario con campos dinámicos por categoría, foto, escaneo |
| Escaneo | Cámara para código de barras y autocompletado |
| Stock | Entrada, salida, ajuste y traslado de lotes |
| Préstamos | «Lo que presté» y devolución |
| Notificaciones | Bandeja y contador |
| Ajustes | Tema, cerrar sesión, servidor |

No hay plano 2D ni vista 3D en el MVP. Una vista 2D sencilla podría sumarse luego si resulta fácil; la 3D queda como opcional lejano.

## 5. Flujos clave

**Alta rápida con escaneo**
1. Tocar «Agregar» → escanear el código.
2. El servidor consulta Open Food Facts y devuelve nombre, marca e imagen.
3. El usuario confirma, elige ubicación, cantidad y vencimiento, y opcionalmente toma una foto.
4. Se guarda; si el código ya existe, se ofrece sumar un lote al artículo existente.

**PC no disponible:** pantalla de error con mensaje claro y botón para reintentar. Nada se pierde porque en el MVP no se guarda nada sin conexión.

Atribución: los datos de Open Food Facts se publican bajo licencia ODbL; se muestra la fuente en la pantalla de información.

## 6. Estructura del repositorio

```text
home-inventory-mobile/
  AGENTS.md  CLAUDE.md  .github/  docs/
  contract/openapi.json
  src/HomeInventory.Mobile/
    Views/  ViewModels/  Services/  ApiClient/  Resources/
  tests/HomeInventory.Mobile.Tests/
```

La documentación completa vive en el repo del escritorio; el móvil guarda una copia de los documentos 06, 08 y 14 (o un enlace) y su propio `AGENTS.md`.

## 7. Modo sin conexión (fase F13, prioridad baja)

- Base local SQLite (idealmente cifrada) con copia de los datos necesarios y cola de salida.
- Detección de conexión y sincronización automática al volver.
- Conflictos: pantalla que **pregunta al usuario** qué versión conservar.
- Diseño detallado en el documento 06, sección 9.

## 8. Calidad

Los ViewModels se prueban sin interfaz (cobertura ≥ 80 % en esa capa). Las vistas se mantienen sin lógica. CI de GitHub Actions compila el proyecto y corre las pruebas; el APK se genera y firma en el flujo de publicación (documento 12).

## 9. Documentos relacionados

06 API · 10 Seguridad · 11 Calidad · 12 DevOps
