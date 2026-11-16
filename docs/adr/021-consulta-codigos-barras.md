# ADR-021 — Consulta de códigos de barras y caché en memoria (T-6.10)

Estado: Aceptada
Fecha: 2026-11-07

## Contexto

La app móvil debía completar nombre, marca e imagen al escanear un código (RF-71) sin que Android hablara directamente con Open Food Facts: la PC es la única que tiene la base local y la conexión a Internet, y el móvil solo consume la API v1. Además, cada escaneo repetido no debía golpear el servicio externo, cuyo límite recomendado ronda las 100 solicitudes por minuto.

## Decisión

Agregar `GET /api/v1/lookup/barcode/{code}` (autenticado) y separar la lógica en tres piezas:

- `LookupBarcodeHandler` (Application) valida que el código tenga entre 6 y 14 dígitos ASCII y delega en el puerto `IBarcodeLookup`.
- `OpenFoodFactsBarcodeLookup` (Infrastructure) consulta `https://world.openfoodfacts.org/api/v2/product/{code}.json` con un `User-Agent` descriptivo, un tiempo máximo de 10 s y los campos `code,product_name,brands,quantity,image_front_small_url,image_url`.
- `CachedBarcodeLookup` (Infrastructure) envuelve al anterior con un `ConcurrentDictionary` y `IClock`: guarda los aciertos 24 h, los «no encontrado» 1 h y no cachea los fallos de red; el límite es de 500 entradas y, al llenarse, purga las vencidas o vacía la caché.

El endpoint devuelve `400` si el código no es válido, `404` si Open Food Facts no conoce el producto y `503` si el servicio externo falla o no responde. Para el 503 se agregó `ErrorType.Unavailable` a Application. No se agregaron paquetes: se usan `HttpClient`, `System.Text.Json` y `ConcurrentDictionary`.

En el móvil, el autocompletado ocurre en el editor: al escanear se rellena el código, se consulta el endpoint y, si el usuario no había escrito nada, se completan nombre y marca; además se muestra la imagen del producto. Los errores se informan sin bloquear el formulario y el artículo se puede completar a mano.

## Alternativas

- **Llamar a Open Food Facts desde Android**: expone el servicio al cliente, duplica la lógica y no aprovecha la caché de la PC.
- **Caché persistente en SQLite**: sobrevive reinicios, pero exige entidad, migración y más pruebas; el volumen es bajo y los datos se pueden recuperar del servicio.
- **Sin caché**: gasta el límite de peticiones y hace más lento el escaneo repetido.
- **Guardar el producto como artículo automáticamente**: el usuario debe confirmar los datos y elegir ubicación y cantidad.

## Consecuencias

- El contrato OpenAPI cambió; `contract/openapi.json` y el cliente Kiota del móvil se regeneraron.
- La caché se pierde al reiniciar el escritorio y es local a la instancia de la API.
- Open Food Facts exige atribución (ODbL); la pantalla de información del móvil ya la muestra.
- La consulta no modifica la base de datos ni requiere migración.
