# ADR-020 — Escáner de códigos de barras con ZXing.Net.Maui (T-6.09)

Estado: Aceptada
Fecha: 2026-11-06

## Contexto

El documento 08 preveía `ZXing.Net.Maui` u otra biblioteca gratuita compatible con .NET 10, y la decisión quedaba pendiente para T-6.09. La app móvil necesita leer códigos de barras con la cámara para rellenar el campo del formulario de artículo y para iniciar un alta rápida desde Buscar, sin salir de MAUI ni agregar servicios de pago.

## Decisión

Usar **`ZXing.Net.Maui.Controls` 0.10.4** (MIT, última versión de agosto de 2026, con destino nativo para `net10.0-android`). La app inicializa el lector con `UseBarcodeReader()` y muestra un `CameraBarcodeReaderView` en una página modal (`BarcodeScanPage`). El servicio `IBarcodeScanner`/`MauiBarcodeScanner` comprueba `BarcodeScanning.IsSupported`, solicita el permiso `CAMERA` y devuelve un `BarcodeScanResult` con estados `Success`, `Cancelled`, `PermissionDenied`, `Unavailable` y `Failed`.

El código leído se usa sin cambios en la API: rellena el campo «Código de barras» del formulario y, desde Buscar, abre un artículo nuevo con el código preseleccionado mediante el parámetro `barcode`. La consulta a Open Food Facts y el autocompletado quedan para T-6.10.

## Alternativas

- **Google ML Kit**: buena detección, pero requiere bindings o paquetes adicionales más pesados y no aporta ventajas claras para códigos lineales.
- **`CommunityToolkit.Maui.Camera` + `ZXing.Net`**: obliga a decodificar fotogramas a mano y a mantener el puente entre la cámara y el decodificador.
- **Bibliotecas comerciales**: descartadas por la regla de costo cero.
- **No escanear**: incumple RF-71 y el hito M2.

## Consecuencias

- Se agregan dependencias de AndroidX Camera (Camera2, Lifecycle y View) al APK.
- El permiso `CAMERA` ya estaba declarado en `AndroidManifest.xml` desde T-6.08.
- La página y el servicio dependen de la cámara y no se prueban por unidad; la lógica de los ViewModels se prueba con un `IBarcodeScanner` falso, y el build de Android valida la integración.
- El escaneo no cambia el contrato de la API ni el cliente Kiota.
