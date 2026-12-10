# ADR-023 · Gemini para intención y visión, con fotos descartadas (F14)

Estado: Aceptada
Fecha: 2026-12-06

## Contexto

El asistente debía entender frases como «¿dónde dejé el taladro?» y «¿cuánta leche queda?», y reconocer artículos en una foto para proponer un alta. La solución tenía que ser gratuita, funcionar en una PC doméstica y no convertir al modelo en una vía de escritura sin control.

El proyecto ya usa `HttpClient` para Open Food Facts, SkiaSharp para procesar fotos y DPAPI para secretos. La búsqueda FTS5 resuelve bien las consultas directas y no necesita IA.

## Decisión

Se usa la **API de Gemini por HTTPS**, sin SDK, detrás del puerto `IAssistantModel`:

1. **Modelo configurable:** un modelo Flash multimodal definido en Ajustes. El valor inicial se verifica en la consola de Google al implementar; no se fija un nombre que pueda quedar obsoleto en la documentación.
2. **Dos operaciones:** interpretar texto libre y analizar una foto. Ambas piden salida JSON con `responseMimeType` y un esquema cerrado; no se usa function calling ni se le pasan identificadores internos.
3. **Ruta determinista primero:** para consultas, se intenta FTS5 antes de llamar al modelo. Si la búsqueda no alcanza, Gemini extrae una consulta y sinónimos y se vuelve a buscar.
4. **Validación local:** el orquestador valida nombres, cantidades, unidades, categorías, códigos y atributos permitidos. La salida del modelo es dato no confiable; no puede crear campos libres ni elegir el espacio destino.
5. **Fotos:** se descargan a memoria con límite de 20 MB, se reencuadran a un máximo de 1600 px, se recodifican como JPEG de calidad 85 y se envían a Gemini solo para el análisis. El reencodificado elimina EXIF/GPS. Al terminar se borran la imagen, la respuesta cruda y cualquier temporal; no se guardan como adjuntos.
6. **Confirmación:** el resultado de la foto es una propuesta. El usuario elige destino, revisa y confirma; recién entonces se ejecutan `CreateItem` y `AddStock`. Cancelar no escribe nada.
7. **Límites y errores:** 10 fotos por día por usuario, 2 llamadas simultáneas, 30 s por llamada y reintentos con espera creciente ante `429`. Si se agota la cuota o el servicio falla, se informa y la app sigue funcionando.
8. **Privacidad:** la función es opt-in. Ajustes explica que el texto y las fotos salen hacia Telegram y Google, que Telegram no es de extremo a extremo y que las fotos no se conservan. Los registros no incluyen tokens, claves, imágenes ni el texto completo.

## Alternativas

- **Modelo local con Ollama:** máxima privacidad y costo cero, pero exige descargar y mantener un modelo, consume RAM/GPU y suele reconocer peor objetos y etiquetas. Queda como proveedor alternativo futuro detrás del mismo puerto.
- **OpenAI u otro proveedor comercial:** buena calidad, pero introduce costo y otra cuenta; contradice la premisa de costo cero.
- **Solo reglas y FTS5:** suficiente para consultas directas, pero no para lenguaje natural variado ni para leer una foto.
- **Function calling o acceso directo a la base:** más flexible, pero peligroso: el modelo podría elegir identificadores o ejecutar escrituras sin una validación clara. Se prefiere el esquema cerrado y la confirmación humana.
- **Guardar la foto analizada como adjunto:** útil para el artículo, pero el usuario pidió procesarla y descartarla; se deja para una decisión futura. **Actualizado el 2026-12-09 (T-14.12), a pedido del usuario:** ahora se guarda el **recorte** de cada artículo nuevo como foto del artículo (ver «Actualización» al final).

## Consecuencias

- El texto y las fotos salen del equipo hacia Google; es una excepción opt-in a la regla de «sin telemetría ni envío a terceros», documentada en el documento 10.
- La cuota gratuita, los modelos disponibles y las condiciones pueden cambiar; el modelo es configurable y la app degrada con un mensaje claro.
- Sin Internet o sin cuota, el bot puede responder consultas locales y comandos, pero no analizar fotos ni interpretar frases nuevas.
- La salida estructurada y la validación local hacen que el modelo sea reemplazable y que las pruebas no dependan de él: se usan `HttpMessageHandler` falsos y fotos sintéticas.
- No hay migración; el costo de implementación está en T-14.03 y T-14.05.

## Actualización 2026-12-09 · T-14.12: recorte guardado con el artículo

A pedido del usuario, la foto de una carga ya no se descarta por completo:

- Gemini devuelve además el recuadro de cada artículo (`box_2d`, obligatorio, `[ymin, xmin, ymax, xmax]` en escala 0–1000, el formato con que fue entrenado). Es un dato no confiable: se acota a la imagen y se ignora si es inválido o demasiado chico.
- La foto **saneada** (1600 px, sin EXIF/GPS) queda en memoria mientras la carga espera confirmación, como máximo 10 minutos. Al cancelar, vencer u omitir todo, sus bytes se ponen en cero.
- Al confirmar, cada artículo **nuevo** recibe el recorte de su recuadro (con un margen del 6 %), recodificado como JPEG sin metadatos y guardado con `AttachPhotoHandler` en el almacenamiento cifrado de la app, como foto principal si no tenía otra. Si el modelo no dio recuadro y la foto tiene un solo artículo, se guarda la foto entera; con varios artículos sin recuadro no se guarda ninguna.
- La foto original completa no se guarda nunca, y los artículos que se suman a uno existente no reciben foto. Un error al guardar la foto no deshace el alta.
- Las fotos guardadas quedan solo en el equipo, cifradas como el resto de los adjuntos; a Google sigue llegando únicamente la foto saneada para el análisis.
