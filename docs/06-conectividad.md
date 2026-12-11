# 06 · Conectividad

*Proyecto Inventario del Hogar · Documento 06 de 15 · v0.2 · 9 de diciembre de 2026*

## 1. Propósito

Define cómo se conecta la app de escritorio con el exterior. Desde el 2026-12-09 (ADR-024) **no hay app móvil ni API HTTP local**: el acceso remoto se hace con el asistente de Telegram, que vive dentro del proceso WPF. La PC no abre puertos ni escucha conexiones entrantes.

## 2. Conexiones salientes

| Destino | Para qué | Quién la inicia |
|---|---|---|
| `api.telegram.org` | Recibir mensajes del bot (long polling con `getUpdates`) y responder | `AssistantHostService`, solo si el asistente está configurado |
| API de Gemini (HTTPS) | Interpretar frases, fotos y notas de voz | El asistente, solo cuando hace falta |
| PostgreSQL en la nube (TLS, puerto 5432) | Leer y escribir los datos en modo nube (T-15.03) | La app de escritorio, solo si el usuario eligió la nube |

En modo local no hay otras conexiones de red: sin Internet la app de escritorio funciona igual y solo el asistente queda inactivo. En modo nube la app necesita red. El bot y los avisos corren en `HomeInventory.Server`, dentro de Docker, y no dependen de la PC (documento 16, ADR-026). El servidor tampoco abre puertos: solo PostgreSQL escucha.

## 3. Asistente por Telegram (F14)

El asistente **no expone endpoints ni puertos**: consulta Telegram con long polling saliente y llama a los casos de uso de Application en el mismo proceso.

- Telegram entrega los mensajes en `getUpdates`; no hay webhook ni URL pública.
- Gemini se consulta por HTTPS saliente desde el mismo proceso.
- En modo local, el bot solo funciona con la app abierta o en la bandeja del sistema. En modo nube corre en el servidor las 24 horas: la PC no hace long polling (`AssistantHostState.Remote`), y Ajustes guarda el token, la clave, la lista blanca y el código de vinculación en la base, cifrados con la clave de datos. El servidor los toma en unos 5 segundos (`CloudAssistantSync`).
- Sus credenciales (token del bot y clave de Gemini) se guardan con DPAPI y no se comparten con la sesión de escritorio (documento 10, sección 5).

El detalle funcional está en el documento 07, sección 11, y las decisiones en ADR-022 y ADR-023.

## 4. Evaluación periódica de alertas

La evaluación de vencimientos, stock mínimo, garantías y préstamos corría antes dentro del host de la API. Ahora la ejecuta `AlertEvaluationService` en el proceso de escritorio: una pasada al iniciar la sesión y luego cada hora, con un contexto de base de datos propio por pasada. Los fallos se registran en `crash.log` sin detener la app (documento 09).

## 5. Historial

- Hasta el 2026-12-09 existía `HomeInventory.Api` (Minimal APIs con Kestrel en el puerto 5080, JWT, contrato `contract/openapi.json`) para un cliente MAUI Android. Se retiró junto con el cliente móvil, la consulta de códigos de barras a Open Food Facts y la red privada con Tailscale (ADR-024).
- La tabla `refresh_tokens` se eliminó después con la migración `RemoveRefreshTokens` (2026-12-09).

## 6. Documentos relacionados

02 Arquitectura · 04 Aplicación · 07 Escritorio · 09 Notificaciones · 10 Seguridad
