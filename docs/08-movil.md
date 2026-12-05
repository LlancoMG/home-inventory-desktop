# 08 · Móvil Android

*Proyecto Inventario del Hogar · Documento 08 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

La app móvil es una **herramienta para cargar, consultar y modificar** datos desde el celular, conectada a la PC. Repositorio propio: `home-inventory-mobile`. Proyecto: `HomeInventory.Mobile`.

### Estado del checkout (2026-12-04)

El repositorio móvil disponible solo versiona `.gitignore`, `AGENTS.md` y `README.md`: no contiene solución o proyecto MAUI, fuentes, pruebas, workflow ni `contract/openapi.json`. Las secciones T-6.x siguientes conservan el historial de trabajo y resultados comunicados anteriormente, pero no demuestran que esos artefactos estén en el checkout actual ni que se puedan compilar. Antes de continuar con la app, recuperar/sincronizar el código y el contrato desde su origen y ejecutar de nuevo build y pruebas. No se cambian aquí las casillas históricas del plan sin verificar ese origen.

## 2. Tecnología y alternativa liviana

| Tema | Decisión |
|---|---|
| Plataforma | **.NET MAUI** apuntando solo a Android (`net10.0-android`); se ignoran iOS, Mac y Windows para simplificar |
| Patrón | MVVM con `CommunityToolkit.Mvvm` y `CommunityToolkit.Maui`; navegación con Shell |
| Red | `HttpClient` con `Microsoft.Extensions.Http.Resilience`; cliente generado desde `contract/openapi.json` (Kiota o NSwag) |
| Sesión | Tokens en `SecureStorage` (Android Keystore) |
| Cámara y fotos | `MediaPicker` (cámara y galería) |
| Códigos de barras | `ZXing.Net.Maui.Controls` 0.10.4 (MIT, ADR-020) |
| Tema | Oscuro por defecto, claro opcional |
| Pruebas | ViewModels con xUnit y NSubstitute; pruebas en dispositivo más adelante |

**Plan B (si MAUI complica el avance):** la tarea T-6.01 es un spike que decide con hechos. Alternativas livianas: una aplicación web instalable (PWA) servida por la API, o Avalonia para Android. Se activa solo con aprobación y se registra en un ADR.

## 3. Entorno de desarrollo

- Visual Studio con la carga de trabajo **.NET MAUI** y el SDK de Android.
- Probar siempre en **un celular real** con depuración por USB; el emulador sirve para casos puntuales.
- Permisos de Android: `INTERNET`, `CAMERA`. Sin tráfico HTTP sin cifrar.
- Distribución: APK firmado instalado manualmente (sin Play Store por ahora).

### 3.1 Resultado del spike T-6.01 (2026-11-01)

- `dotnet workload install maui-android` instaló la carga de trabajo; se puede compilar desde la CLI sin Visual Studio.
- Un proyecto `dotnet new maui` con `TargetFrameworks=net10.0-android` compila en Debug sin advertencias.
- `dotnet build -t:InstallAndroidDependencies` descarga Android SDK y JDK 17; el build los recibe con `-p:AndroidSdkDirectory` y `-p:JavaSdkDirectory`.
- Se generó un APK firmado de depuración.
- El APK se instaló en un moto g32 real; el primer arranque falló por *Fast Deployment* (`No assemblies found in '.../.__override__/arm64-v8a'`).
- Compilado con `-p:EmbedAssembliesIntoApk=true`, la app arranca, muestra la interfaz y responde a los toques sin cierres en `logcat`.
- Conclusión: MAUI se mantiene (ADR-018); el plan B no se activa.

### 3.2 Resultado de T-6.02 (2026-11-01)

- Solución `HomeInventory.Mobile.sln` con `src/HomeInventory.Mobile` (`net10.0-android`) y `tests/HomeInventory.Mobile.Tests` (`net10.0`).
- DI en `MauiProgram` con `CommunityToolkit.Mvvm` 8.4.2 y `CommunityToolkit.Maui` 15.0.1; páginas y ViewModels se resuelven por constructor.
- Shell con tres pestañas (Buscar, Espacios, Ajustes) y rutas en `AppRoutes`.
- Tema oscuro por defecto y claro opcional; la preferencia se guarda con `Preferences` y se aplica al arrancar.
- 6 pruebas con xUnit y NSubstitute; cobertura del 100 % en `ThemeService` y `SettingsViewModel`. El proyecto de pruebas compila los archivos puros mediante enlaces y `coverlet.runsettings` mide el ensamblado de pruebas.
- Verificado en un moto g32: arranque, cambio de tema y persistencia después de cerrar y volver a abrir.

### 3.3 Resultado de T-6.03 (2026-11-01)

- `contract/openapi.json` es una copia del contrato publicado por el escritorio (21 rutas, OpenAPI 3.1.1).
- El cliente tipado se genera con Kiota 1.37.0 (ADR-019) y se versiona en `src/HomeInventory.Mobile/ApiClient/Generated/`; `Microsoft.Kiota.Bundle` 2.1.2 aporta las dependencias de ejecución.
- `Microsoft.Extensions.Http.Resilience` 10.11.0 configura el `HttpClient` con nombre `home-inventory-api`: dos reintentos con espera creciente, 8 s por intento y 25 s en total.
- `ApiConnectionService` consulta `GET /api/v1/health` con el cliente generado y convierte los fallos en mensajes claros: falta de dirección, dirección inválida, PC inalcanzable, tiempo agotado, estado inesperado y errores HTTP. No propaga excepciones de red.
- Ajustes muestra el estado de la PC y el botón «Probar conexión»/«Reintentar». La dirección del servidor se configura en la pantalla de conexión (T-6.04).
- 30 pruebas con xUnit, NSubstitute y un handler HTTP falso; 100 % de cobertura del código propio. El código generado se excluye de la cobertura.
- Verificado en el moto g32: sin dirección muestra «Falta la dirección de tu PC»; con una dirección inalcanzable muestra «No se pudo conectar con tu PC» y el botón «Reintentar», sin cierres en `logcat`.

### 3.4 Resultado de T-6.04 (2026-11-01, verificado 2026-11-02)

- El contrato declara `AuthSessionDto` como respuesta de `/auth/login` y `/auth/refresh`; el cliente Kiota genera tipos para los tokens y el usuario.
- `AuthService` inicia sesión, restaura la sesión guardada sin red, renueva el access token 30 s antes de vencer y cierra sesión con aviso al servidor de mejor esfuerzo. Traduce 401 a «Usuario o contraseña incorrectos», 429 a «Demasiados intentos» y los fallos de red, tiempo o JSON a mensajes claros.
- `SecureStorageSessionStore` guarda la sesión completa (tokens y usuario) con `SecureStorage`, que en Android usa el Keystore.
- `ApiAuthenticationProvider` añade `Authorization: Bearer` y limita los hosts permitidos a la dirección configurada.
- `ConnectionPage` es una pantalla modal con la dirección de la PC, «Probar conexión» y el formulario de usuario y contraseña. Al arrancar, `SessionStartupCoordinator` la abre si no hay sesión; si la hay, continúa a las pestañas.
- Ajustes muestra la dirección, la sesión activa, «Cambiar servidor» y «Cerrar sesión».
- 127 pruebas en total y 95,17 % de cobertura del código propio; build 0 advertencias/0 errores y `dotnet format` OK.
- Verificado en el moto g32 el 2026-11-02 con la API servida en la LAN sobre una copia de la base del escritorio: el primer arranque sin sesión abre la pantalla de conexión; una dirección válida muestra «Conectado con tu PC» y una inalcanzable «No se pudo conectar con tu PC»; el login incorrecto responde «Usuario o contraseña incorrectos» y el correcto cierra el modal y guarda la sesión; tras cerrar y reabrir la app la sesión se restaura sin volver a pedir credenciales; Ajustes muestra la dirección, la sesión, «Cambiar servidor» y «Cerrar sesión», que deja «Sin sesión iniciada» y vuelve a la pantalla de conexión.
- Se corrigió que el aviso «Sesión cerrada.» siguiera visible al volver a iniciar sesión en la misma ejecución: `ServerSettingsViewModel.Refresh` limpia el mensaje cuando hay sesión activa, con prueba nueva.

### 3.5 Resultado de T-6.05 (2026-11-02)

- `SearchViewModel` consulta `GET /api/v1/items` con `search` y `limit=25`, cancela la búsqueda anterior y muestra los estados de indicación, «Buscando...», sin resultados y error de conexión. Al elegir un resultado navega al detalle con la ruta `item-detail`, el `itemId` y la ruta de ubicación como pista.
- `ItemDetailViewModel` carga `GET /api/v1/items/{id}` y presenta ubicación, datos del artículo y lotes con vencimiento y estado; permite reintentar y distingue un identificador inválido del fallo de red.
- `ItemCatalogFormatter`, `ItemCatalogMessages`, `ItemDetailField` y `ItemLotRow` concentran el formato de unidades (kg, unidad), cantidades decimales, fechas y estados en español, sin lógica en las vistas.
- `SearchPage` lista nombre, cantidad y ruta con `›`; `ItemDetailPage` muestra tarjetas de ubicación, datos y lotes. La navegación de detalle es transitoria y la búsqueda singleton, registradas en `MauiProgram`.
- Clases nuevas cubiertas: `SearchViewModel` 94,11 %, `ItemDetailViewModel` 100 %, `ItemCatalogFormatter` 88,57 %, `AppRoutes` 100 %; 127 pruebas y 95,17 % de cobertura propia, build 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio en el proyecto y en las pruebas.
- Verificado en el moto g32 el 2026-11-02 contra la API en la LAN: buscar «fideos» devuelve 1 resultado con nombre, cantidad (5) y ruta; abrirlo muestra «1 lote(s)», la ubicación «Casa Principal › Baño › Escritorio», categoría, marca, descripción, código de barras, unidad y el lote «5 kg» con vencimiento 2027-04-17 y estado «Activo»; «zzzz» muestra «No encontramos artículos.»; con el servidor detenido aparece «No se pudo buscar. Comprueba la conexión con tu PC» y, al reiniciarlo, la búsqueda vuelve a funcionar.
- Se normalizaron a UTF-8 con BOM y CRLF los archivos nuevos y las plantillas de iOS y MacCatalyst, que estaban con tabulaciones; con eso el formato queda limpio en todo el repositorio móvil.

### 3.6 Resultado de T-6.06 (2026-11-03)

- `SpacesViewModel` carga `GET /api/v1/spaces/tree`; con una sola raíz entra directamente en su contenido y con varias muestra la lista de raíces. Dentro de un espacio consulta `GET /api/v1/spaces/{id}` y presenta subespacios y lotes con cantidad, vencimiento y estado.
- Navegación por niveles con migaja `›`, botón «‹ Subir» y «Actualizar»; tocar un lote reutiliza la ruta `item-detail` con la ruta del espacio como pista. Se cubren los estados de indicación, espacio vacío, «No encontramos este espacio.» y error de conexión con «Reintentar».
- `SpaceCatalogFormatter`, `SpaceCatalogMessages`, `SpaceNode` y `SpaceLotRow` concentran etiquetas, mensajes y filas; `ItemCatalogFormatter` gana `ForUnitText` y `ForQuantity` para las unidades que llegan como texto en los DTO de espacios.
- Clases nuevas cubiertas: `SpacesViewModel` 97,65 %, `SpaceCatalogFormatter` 100 %, `SpaceNode` 100 %, `SpaceLotRow` 100 %, `ItemCatalogFormatter` 92,86 %; 156 pruebas y 95,74 % de cobertura propia, build 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio en el proyecto y en las pruebas.
- Verificado en el moto g32 el 2026-11-03 contra la API en la LAN: al abrir Espacios se muestra «Casa Principal» con sus 11 subespacios; «Baño» muestra «Escritorio» y el aviso «No hay artículos en este espacio.»; «Escritorio» muestra «Cajón 2» y «Contenedor hermético A», y los lotes de fideos (5 kg, 2027-04-17) y sábanas (19 u); al tocar el lote de fideos se abre el detalle con la ubicación «Casa Principal › Baño › Escritorio»; «‹ Subir» vuelve a Baño y a Casa Principal; con el servidor detenido aparece «No se pudieron cargar los espacios...» y «Reintentar» recupera el contenido al reiniciarlo.
- Una primera entrada en «Baño» falló por un corte momentáneo de la red del teléfono y se recuperó con «Reintentar»; las peticiones posteriores llegaron al host sin cambios.

### 3.7 Resultado de T-6.07 (2026-11-06)

- `ItemEditorViewModel` cubre el alta y la edición: carga `GET /api/v1/categories` y `GET /api/v1/spaces/tree` (aplanado con `SpaceOptionBuilder`), valida nombre, categoría, espacio, stock mínimo, cantidad y fechas, y guarda con `POST /api/v1/items` o `PUT /api/v1/items/{id}` con `If-Match`.
- La ruta `item-editor` acepta `itemId` (edición) y `spaceId` (espacio preseleccionado). Se entra desde «+ Nuevo» en Buscar, «Nuevo aquí» en Espacios y «Editar artículo» en el detalle; al guardar un alta se muestra la confirmación «Artículo guardado correctamente.» con un botón «Aceptar» que vuelve a Buscar, y la edición vuelve atrás y el detalle se recarga en `OnAppearing`.
- En edición la categoría no se cambia y se conservan del artículo cargado las notas, etiquetas, precio y fecha de compra, garantía, número de serie y días de aviso de vencimiento.
- Los campos dinámicos de la categoría se dibujan con `ItemEditorFieldRow` (`Entry` para texto, número y fecha; `Picker` para opción y booleano, con la opción «—» para dejarlo vacío). `ItemExtraDataBuilder` normaliza los valores igual que el escritorio: número invariante, fecha `aaaa-mm-dd`, booleano `true`/`false` y opción con el texto configurado.
- Mensajes en `ItemEditorMessages`. 225 pruebas y 95,33 % de cobertura propia: `ItemEditorViewModel` 89,09 %, `ItemEditorFieldRow`, `ItemExtraDataBuilder`, `SpaceOptionBuilder` y `AppRoutes` 100 %, `SpacesViewModel` 97,82 % y `SearchViewModel` 91,89 %. Build 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio.
- Se corrigieron dos problemas del teclado numérico en Android: `TryParseDecimal` usa `NumberStyles.Float` para aceptar «2.5» en culturas con coma decimal, y `MauiProgram` mapea `EntryHandler` para que `Keyboard="Numeric"` incluya `NumberFlagDecimal`; sin ese mapeo el teclado no ofrecía el punto y el valor se perdía.
- Verificado en el moto g32 el 2026-11-06 contra la API en la LAN: «+ Nuevo» con categoría «Comida» crea «Arroz integral» en «Casa Principal» con cantidad 2,5 (el teclado muestra coma y punto), vencimiento 2027-05-01 y los campos Envase = Vidrio, Congelado = No, Peso neto = 1,5 y Fecha de compra = 2026-02-03; la API devuelve `extraData` normalizado y un lote de 2,5 u, y la app abre el detalle. En edición, sin nombre aparece «El nombre del artículo es obligatorio.»; al guardar «Arroz integral Gallo» vuelve al detalle recargado (versión 2). Con el formulario abierto y el artículo modificado desde la PC, «Guardar» muestra «El artículo cambió en el equipo…» (409 por `If-Match`); con el servidor detenido muestra «No se pudo guardar el artículo…» y, al reiniciarlo, guarda (versión 5). «Nuevo aquí» desde «Baño» preselecciona «Casa Principal › Baño».

### 3.8 Resultado de T-6.08 (2026-11-06)

- El detalle de artículo incorpora una sección «Foto» con los botones «Hacer foto» y «Elegir de galería». `IPhotoPicker`/`MauiPhotoPicker` envuelven `MediaPicker` (`CapturePhotoAsync` y `PickPhotosAsync` con límite 1) y devuelven un `PhotoPickResult` con estados `Success`, `Cancelled`, `PermissionDenied`, `Unavailable` y `Failed`.
- `IItemPhotoUploader`/`ItemPhotoUploader` envían la imagen como `multipart/form-data` a `POST /api/v1/attachments` con `file`, `ownerType=item`, `ownerId` e `isPrimary=true`. Se usa `HttpClient` + `MultipartFormDataContent` en lugar de Kiota porque `BaseRequestBuilder.RequestAdapter` no es público; la respuesta se lee con un DTO local `AttachmentCreated`. Los estados de error distinguen 400 (`InvalidPhoto`), 404 (`ItemNotFound`), fallo HTTP y fallo de red.
- Alcance acordado con el usuario: **solo subir y previsualizar**. La foto se muestra en el detalle justo después de subirla y queda disponible en el escritorio, pero no se recupera al reabrir el artículo porque la API todavía no expone un listado de adjuntos por artículo; eso queda para `T-13.05`.
- Los permisos de Android son los documentados por .NET MAUI: `CAMERA`, `READ_EXTERNAL_STORAGE` y `WRITE_EXTERNAL_STORAGE` con `maxSdkVersion="32"`, más `<queries>` para `android.media.action.IMAGE_CAPTURE`.
- Mensajes en `ItemPhotoMessages` (subida en curso, éxito, foto rechazada, artículo inexistente, permiso denegado, cámara no disponible y fallo genérico). Los comandos de foto se deshabilitan mientras hay una operación en curso y al cambiar de artículo se limpia la vista previa.
- 25 pruebas nuevas (250 en total, 0 errores) y 95,51 % de cobertura propia: `ItemPhotoUploader` 100 %, `ItemDetailViewModel` 100 % y `UploadPhotoAsync` 88,88 %. Build Android 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio.
- Comprobación manual en el teléfono pendiente a cargo del usuario: conceder permisos de cámara y galería, tomar o elegir una foto en un artículo y confirmar la vista previa y que la foto aparece en el escritorio.

### 3.9 Resultado de T-6.09 (2026-11-06)

- Se eligió `ZXing.Net.Maui.Controls` 0.10.4 (MIT, ADR-020) y se inicializó con `UseBarcodeReader()`. La página modal `BarcodeScanPage` muestra un `CameraBarcodeReaderView` y devuelve el primer código detectado o `null` al cancelar.
- `IBarcodeScanner`/`MauiBarcodeScanner` comprueban `BarcodeScanning.IsSupported`, solicitan el permiso `CAMERA` y devuelven un `BarcodeScanResult` con estados `Success`, `Cancelled`, `PermissionDenied`, `Unavailable` y `Failed`.
- En el formulario de artículo, «Escanear» rellena el campo «Código de barras»; en Buscar, «Escanear» busca el artículo por el código leído. Si no hay resultados, se muestra «No encontramos ningún artículo con el código «{código}».». Sin cambios en el contrato de la API.
- El servidor resuelve el código por coincidencia exacta en `SearchItemsHandler` (además de la búsqueda FTS5), porque el índice de texto no contiene el código de barras; así encuentra artículos antiguos sin reindexar.
- Mensajes en `BarcodeScanMessages`. La consulta a Open Food Facts y el autocompletado se completaron en `T-6.10` (ver §3.10).
- 22 pruebas nuevas (272 en total, 0 errores) y 95,74 % de cobertura propia: `SearchViewModel` 94,91 % (`ScanAsync` 100 %) e `ItemEditorViewModel` 90,08 % (`ScanBarcodeAsync` 100 %). Build Android 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio.
- Comprobación manual en el teléfono pendiente a cargo del usuario: escanear un código conocido desde Buscar y ver el resultado, escanear uno desconocido y ver el mensaje con el número, cancelar el escáner y denegar el permiso de cámara.

### 3.10 Resultado de T-6.10 (2026-11-07)

- La API expone `GET /api/v1/lookup/barcode/{code}` (ADR-021). El servidor valida el código, consulta Open Food Facts con una caché en memoria y devuelve `BarcodeProductDto` (`barcode`, `name`, `brand`, `quantity`, `imageUrl`, `source`). Los errores llegan como `400` (`Barcode.InvalidFormat`), `404` (`Barcode.NotFound`) o `503` (`Barcode.Unavailable`).
- El contrato se regeneró con `scripts/export-openapi.ps1`, se copió a `contract/openapi.json` y Kiota generó `Api.V1.Lookup.Barcode[code]` y el modelo `BarcodeProductDto`.
- En el editor, al escanear un código se consulta el endpoint y, **solo si el usuario no había escrito nada**, se completan nombre y marca; también se muestra la imagen del producto con su atribución. El resto de los campos (descripción, cantidad, ubicación y vencimiento) siguen bajo control del usuario.
- Los fallos no bloquean el formulario: `lookup_not_found` invita a completar a mano y `lookup_failed` avisa del problema del servicio. `IsLookingUp` muestra un indicador y deshabilita «Escanear» mientras dura la consulta.
- Mensajes en `BarcodeScanMessages` (`looking_up`, `lookup_not_found`, `lookup_failed`). No se agregaron paquetes ni permisos.
- 7 pruebas nuevas (279 en total, 0 errores) y 95,63 % de cobertura propia: `ScanBarcodeAsync` 100 %, `LookupBarcodeAsync` 86,84 % e `ItemEditorViewModel` 90,69 %. Build Android 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio.
- Comprobado en el teléfono el 2026-11-08: un producto conocido rellena nombre, marca e imagen; un código desconocido muestra el aviso y deja completar a mano; sin red aparece el mensaje de servicio no disponible. También se comprobó que los valores escritos por el usuario no se sobrescriben.

### 3.11 Ajuste posterior a T-6.10 (2026-11-08)

- Al crear un artículo, el formulario se sustituye por la confirmación «Artículo guardado correctamente.» y un botón «Aceptar». Ese botón navega a la ruta absoluta `//search` (pestaña Buscar), limpia la pila de navegación y permite empezar otro alta sin retroceder por el detalle y el formulario.
- La edición mantiene el comportamiento anterior: al guardar vuelve al detalle y este se recarga en `OnAppearing`.
- `ItemEditorViewModel` gana `IsSaved`, `AcceptCommand` y `AcceptAsync`; `AppRoutes.Home` centraliza la ruta `//search`. No se agregaron paquetes ni cambios de contrato.
- 3 pruebas nuevas (282 en total, 0 errores) y 95,66 % de cobertura propia: `AcceptAsync` y `ShowSaved` 100 %, `ItemEditorViewModel` 91,24 %. Build Android 0/0 y `dotnet format --verify-no-changes` limpio.

### 3.12 Resultado de T-6.11 (2026-11-08)

- En el detalle, cada lote muestra dos acciones: «Ajustar» fija la cantidad total del lote y «Trasladar» mueve parte de él a otro espacio. Ambas abren la ruta `stock-lot` con `lotId`, `mode`, `quantity`, `spaceId` y `lotLabel`.
- `StockLotViewModel` valida antes de llamar a la API. El ajuste exige una cantidad mayor o igual que cero; el traslado exige una cantidad mayor que cero que no supere la del lote, un destino obligatorio y distinto del origen. Envía `POST /api/v1/stock-lots/{id}/adjust` (`newQuantity` y `reason` opcional) o `/transfer` (`destinationSpaceId` y `quantity`) con los builders Kiota existentes.
- El modo traslado carga `GET /api/v1/spaces/tree` al abrirse, aplana el árbol con `SpaceOptionBuilder` y excluye el espacio actual. Los mensajes distinguen cantidad inválida, destino faltante o repetido, lote inexistente, petición inválida, fallo de red y fallo al cargar espacios.
- `ItemLotRow` conserva su constructor de solo lectura y suma `Id`, `SpaceId`, `Quantity`, `AdjustCommand` y `TransferCommand`; las filas sin identificador ocultan las acciones. Sin paquetes nuevos ni cambios de contrato.
- 28 pruebas nuevas (310 en total, 0 errores) y 95,96 % de cobertura propia: `StockLotViewModel` 100 % de líneas y 80 % de ramas, `ItemLotRow` 96,77 %. Build Android 0/0 y `dotnet format --verify-no-changes` limpio.
- Comprobado en el teléfono el 2026-11-08: ajuste de cantidad y traslado total y parcial a otro espacio; el detalle refleja los cambios al volver.

### 3.13 Resultado de T-6.12 (2026-11-08)

- Se cerraron los huecos de cobertura de los ViewModels: lectura de `extraData` con texto, booleano, número, nulo y objetos de Kiota; campos sin clave; artículos sin `extraData`; `Subtitle`, `UnitOption.ToString`, `ItemLotRow.SpaceId`, getters de comandos y ramas de `ItemEditorFieldRow`.
- 19 pruebas nuevas (329 en total, 0 errores) y 96,59 % de cobertura propia de líneas / 84,31 % de ramas. `SearchViewModel`, `ItemEditorFieldRow`, `UnitOption` e `ItemLotRow` quedan al 100 % de líneas. Build Android 0 errores y `dotnet format --verify-no-changes` limpio.
- `.github/workflows/ci.yml` se ejecuta en `push` a `main`, en pull requests y manualmente: configura .NET 10 y Java 17, instala `maui-android`, restaura, verifica el formato, corre las pruebas con cobertura, compila el APK Debug y publica la cobertura y el APK como artefactos.
- `.github/workflows/android-release.yml` se ejecuta con etiquetas `v*` o manualmente. Restaura el keystore desde el secreto `ANDROID_KEYSTORE_BASE64`, exige `ANDROID_SIGNING_STORE_PASS`, `ANDROID_SIGNING_KEY_ALIAS` y `ANDROID_SIGNING_KEY_PASS`, y publica APK y AAB firmados. `HomeInventory.Mobile.csproj` activa `AndroidKeyStore` solo cuando recibe `AndroidSigningKeyStore`, de modo que el build local no necesita credenciales.
- La firma se validó localmente con un keystore temporal: `dotnet publish -c Release` generó APK y AAB firmados y `jarsigner -verify` terminó correctamente.
- Para crear el keystore de publicación (guardarlo fuera del repositorio, que ya ignora `*.keystore` y `*.jks`):

```powershell
keytool -genkeypair -v -keystore homeinventory-release.keystore -alias homeinventory -keyalg RSA -keysize 2048 -validity 10000 -storetype PKCS12
[Convert]::ToBase64String([IO.File]::ReadAllBytes("homeinventory-release.keystore")) | Set-Clipboard
```

El resultado del segundo comando se guarda como secreto `ANDROID_KEYSTORE_BASE64`; las contraseñas y el alias se guardan en los demás secretos. Nunca se suben el keystore ni las contraseñas.

### 3.14 Foto del artículo en el alta (2026-11-08)

- Al crear un artículo, el formulario incluye la sección «Foto del artículo» con vista previa y los botones «Hacer foto» y «Elegir de galería». La foto se elige antes de guardar y se conserva en memoria mientras se completa el formulario.
- Al guardar se crea primero el artículo (`POST /api/v1/items`) y después se sube la foto como adjunto principal con `POST /api/v1/attachments`, usando el `id` devuelto. Si la subida falla, el artículo queda guardado y la confirmación invita a añadir la foto desde el detalle.
- Los mensajes distinguen foto lista, guardado con foto, guardado sin foto por fallo de subida, permiso denegado, cámara no disponible y fallo al abrir la cámara o la galería. En edición no se muestra el selector: la foto se añade desde el detalle.
- 14 pruebas nuevas (343 móviles, 0 errores) con cobertura completa de las líneas nuevas; build Android 0 errores y `dotnet format --verify-no-changes` limpio. Comprobación en el teléfono pendiente a cargo del usuario.

### 3.15 Foto existente en la edición (2026-11-08)

- El detalle del artículo (`GET /api/v1/items/{id}`) incluye `primaryAttachmentId`: el identificador de la foto principal o, si ninguna está marcada, la primera disponible. Es un campo opcional y no rompe a los clientes anteriores.
- Al abrir la edición, si el artículo tiene foto, el móvil descarga el adjunto con `GET /api/v1/attachments/{id}` y muestra la vista previa. La sección «Foto del artículo» aparece en el alta o cuando hay foto; los botones de cámara y galería solo se muestran en el alta y en edición se indica que la foto se cambia desde el detalle.
- Un fallo al descargar la foto no bloquea el formulario: el artículo se conserva y se muestra «No se pudo cargar la foto del artículo.».
- 2 pruebas móviles nuevas (345 en total) para la precarga y el fallo de descarga, más 4 de escritorio para la foto principal. Cobertura móvil global 96,46 % de líneas y 84,62 % de ramas; build Android 0 errores. Contrato exportado y cliente Kiota regenerados; APK actualizado instalado en el moto g32, pendiente la comprobación visual del usuario.

### 3.16 Foto existente en el detalle (2026-11-08)

- Al abrir un artículo desde la búsqueda o desde un espacio, el detalle descarga su foto principal con `GET /api/v1/attachments/{id}` usando el `primaryAttachmentId` que ya devuelve `GET /api/v1/items/{id}`, y la muestra en la sección «Foto».
- La descarga ocurre después de cargar los datos del artículo y no bloquea el resto de la pantalla. Si falla, se conservan los datos y los lotes, y se muestra «No se pudo cargar la foto del artículo.».
- Los botones «Hacer foto» y «Elegir de galería» siguen disponibles para añadir o reemplazar la foto; al subir una nueva se actualiza la vista previa.
- 2 pruebas nuevas (347 móviles, 0 errores) para la precarga y el fallo de descarga. Cobertura móvil global 96,41 % de líneas y 84,64 % de ramas; build Android 0 errores y APK instalado en el moto g32. Comprobación visual pendiente a cargo del usuario.

### 3.17 Resultado de T-8.09 (2026-11-15)

- La app móvil pasa a cinco pestañas: **Buscar**, **Espacios**, **Préstamos**, **Avisos** y **Ajustes**. `LoansPage`/`LoansViewModel` implementan «Lo que presté» con filtros **Pendientes**, **Devueltos** y **Todos**, listado con artículo, contacto, cantidad y fecha, y devolución eligiendo el espacio de destino; `NotificationsPage`/`NotificationsViewModel` muestran el contador de no leídos, alternan **Solo sin leer / Ver todos** y permiten **Marcar leída**.
- Los ViewModels consumen los endpoints de `T-5.03`: `GET /api/v1/loans?status=`, `POST /api/v1/loans/{id}/return`, `GET /api/v1/notifications?onlyUnread=` y `POST /api/v1/notifications/{id}/read`. Los errores 404, 400/409 y de red se traducen a mensajes en `LoanMessages` y `NotificationMessages`; `ConfirmReturnAsync` libera `IsBusy` antes de recargar para no bloquearse con el guard.
- `LoanRow` y `NotificationRow` concentran el formato en español (estado, vencimiento, severidad, tipo y fecha) y la lógica de habilitar acciones; las vistas XAML solo enlazan propiedades y comandos.
- El contrato se exportó con `scripts/export-openapi.ps1` y se copió a `contract/openapi.json`; Kiota 1.37.0 regeneró los modelos `LoanDto`, `LoanStatus`, `NotificationDto`, `NotificationSeverity`, `NotificationType`, `CreateLoanRequest` y `ReturnLoanRequest`, más los builders de `Loans` y `Notifications`. No se editó el cliente a mano ni se agregaron paquetes.
- 32 pruebas móviles nuevas (379 en total, 0 errores) y cobertura global **95,65 % de líneas / 82,59 % de ramas**: `LoanRow` 100 % de líneas, `LoansViewModel` 97,3 %, `NotificationRow` 87,7 % y `NotificationsViewModel` 97,7 %. Build Android 0 advertencias/0 errores y `dotnet format --verify-no-changes` limpio en ambos repositorios.
- APK Debug generado en `src/HomeInventory.Mobile/bin/Debug/net10.0-android/com.homeinventory.mobile-Signed.apk`. La instalación y la comprobación visual en el teléfono quedan a cargo del usuario.

### 3.18 Instalación del APK desde el agente (2026-11-15)

- El usuario autorizó que el agente **instale o actualice el APK** en el teléfono conectado, siempre que haya una versión nueva disponible. La comprobación visual de la app sigue siendo del usuario; el agente no usa la app, no toma capturas ni maneja la pantalla.
- ADB: `C:\Users\LlNMe\AppData\Local\Android\Sdk\platform-tools\adb.exe`. Antes de instalar se comprueba `adb devices -l`; si el teléfono aparece como `unauthorized`, se le pide al usuario que acepte el aviso de depuración USB.
- Instalación: `adb install -r "src\HomeInventory.Mobile\bin\Debug\net10.0-android\com.homeinventory.mobile-Signed.apk"` desde `home-inventory-mobile`, y después `adb shell dumpsys package com.homeinventory.mobile` para confirmar `versionName` y la fecha de instalación.
- Primera instalación con este permiso (2026-11-15): `adb install -r` sobre el moto g32 (`ZY22HF53BR`) terminó en `Success`; `dumpsys package com.homeinventory.mobile` confirma `versionName=1.0` y `lastUpdateTime` del 2026-11-15 12:07. La comprobación visual de las pestañas **Préstamos** y **Avisos** queda a cargo del usuario.

### 3.19 Corrección del arranque tras instalar el APK (2026-11-15)

- Al abrir el APK instalado a las 12:07 la app se cerraba con `XamlParseException` «StaticResource not found for key Button» al cargar `Resources/Styles/Styles.xaml` (línea 51).
- Causa: `SecondaryButton` usaba `BasedOn="{StaticResource Button}"`, pero el estilo base de los botones era implícito (sin `x:Key`), así que la clave «Button» no existía cuando el diccionario se resolvía en el teléfono. Las pruebas portables no cargan XAML, por eso el fallo llegó hasta el dispositivo.
- Corrección: el estilo base pasa a `x:Key="Button"` y se agrega un estilo implícito `TargetType="Button"` basado en él; todos los botones conservan su aspecto y `SecondaryButton` resuelve la clave de forma determinista.
- Pruebas nuevas `StyleDictionaryTests` (2): verifican que todo `BasedOn="{StaticResource X}"` de `Styles.xaml` apunte a una clave definida y que existan el estilo base con clave y el implícito. Total **381 pruebas móviles** correctas, build Android 0 advertencias/0 errores y `dotnet format` limpio.
- APK regenerado a las 12:17 con `-p:EmbedAssembliesIntoApk=true` e instalado a las 22:08 (hora del teléfono) al reconectarse el moto g32. Verificación automática: `monkey` abrió `MainActivity`, el proceso siguió vivo y `logcat` no mostró `FATAL` ni `XamlParseException`; la comprobación visual de las pestañas **Préstamos** y **Avisos** queda a cargo del usuario.

## 4. Pantallas (MVP)

| Pantalla | Función |
|---|---|
| Conexión | Dirección del servidor (`https://mi-pc.tu-red.ts.net`), prueba de conexión y estado de Tailscale |
| Inicio de sesión | Usuario y contraseña |
| Buscar | Buscador con lista de coincidencias y filtros |
| Detalle de artículo | Datos, foto, lotes, ubicación (ruta), acciones rápidas |
| Espacios | Árbol o lista navegable y contenido de cada espacio |
| Alta y edición | Formulario con campos dinámicos por categoría, foto, escaneo |
| Escaneo | Cámara para código de barras y autocompletado |
| Stock | Ajuste y traslado de lotes (entrada y salida pendientes) |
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

Estado actual: `T-6.09` implementa el escaneo; `T-6.10` completa el paso 2 (nombre, marca e imagen desde Open Food Facts) y el formulario queda listo para que el usuario confirme los pasos 3 y 4. Al crear, la app confirma el guardado con «Aceptar» y vuelve a Buscar. La suma automática de un lote al artículo existente sigue pendiente. `T-8.09` implementa las pestañas de «Préstamos» (`LoansPage`/`LoansViewModel`) y «Avisos» (`NotificationsPage`/`NotificationsViewModel`) con sincronización API, devolución de préstamos a espacio destino y marcado de avisos leídos.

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

Diseño previsto: la documentación completa vive en el repo del escritorio; el móvil debería guardar una copia de los documentos 06, 08 y 14 (o un enlace) y su propio `AGENTS.md`. En el checkout actual solo están versionados `.gitignore`, `AGENTS.md` y `README.md`; no están esas copias ni el código descrito arriba.

## 7. Modo sin conexión (fase F13, prioridad baja)

- Base local SQLite (idealmente cifrada) con copia de los datos necesarios y cola de salida.
- Detección de conexión y sincronización automática al volver.
- Conflictos: pantalla que **pregunta al usuario** qué versión conservar.
- Diseño detallado en el documento 06, sección 9.

## 8. Calidad

Los ViewModels se prueban sin interfaz (cobertura ≥ 80 % en esa capa). Las vistas se mantienen sin lógica. CI de GitHub Actions compila el proyecto y corre las pruebas; el APK se genera y firma en el flujo de publicación (documento 12).

## 9. Documentos relacionados

06 API · 10 Seguridad · 11 Calidad · 12 DevOps
