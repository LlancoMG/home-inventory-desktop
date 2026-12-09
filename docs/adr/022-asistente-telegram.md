# ADR-022 · Asistente por Telegram alojado en la app de escritorio (F14)

Estado: Aceptada (actualizada por ADR-024: desde el 2026-12-09 el bot es el único acceso remoto y ya no existe la API HTTP)
Fecha: 2026-12-06

## Contexto

Los miembros del hogar querían consultar «dónde está» y «cuánto queda» y cargar artículos desde el celular sin abrir la PC a Internet ni contratar servicios. Las alternativas de mensajería y el hosting cambian mucho el costo y la seguridad:

- WhatsApp exige una cuenta de Meta Business, un número dedicado y un webhook HTTPS público.
- Una PWA o una app propia implica otra interfaz y otro despliegue.
- El correo es lento y pobre para botones, fotos y confirmaciones.
- Un webhook público obliga a exponer la PC o a mantener un servidor intermedio.

La app ya es local-first, la API de entonces vivía dentro del proceso WPF y los datos están cifrados en la PC. El asistente debía respetar esas decisiones y no agregar una segunda base ni un servicio en la nube.

## Decisión

Se implementa un **bot de Telegram opcional dentro del proceso WPF**, con estas reglas:

1. **Transporte:** long polling con `getUpdates`; no hay webhook ni puerto entrante. La app inicia todas las conexiones.
2. **Ciclo de vida:** el bot arranca después del inicio de sesión y se detiene al salir. Funciona con la ventana abierta o en la bandeja; si la app se cierra del todo, el bot no responde.
3. **Acceso:** lista blanca de usuarios y chats. El alta usa un código de vinculación de 6 dígitos, válido 10 minutos y de un solo uso, generado en Ajustes. Por defecto solo se aceptan chats privados; los grupos se habilitan explícitamente y requieren mención.
4. **Lectura:** las consultas de ubicación y stock usan primero la búsqueda local (FTS5) y solo llaman a Gemini cuando hace falta interpretar la frase.
5. **Escritura:** toda carga muestra nombre, cantidad, unidad y destino, y espera una confirmación explícita con botones. El destino se elige entre espacios recientes o se escribe en el chat. Sin confirmación no se escribe nada.
6. **Duplicados:** antes de crear, se busca por nombre exacto y código de barras; si existe, se ofrece sumar al artículo o crear uno nuevo.
7. **Auditoría:** cada chat se vincula a una cuenta del hogar para la autoría; si no hay vínculo, se usa la cuenta de la sesión y se registra el chat.
8. **Sin endpoints:** el bot no expone ninguna interfaz HTTP; llama a los casos de uso de Application en el mismo proceso.

La implementación no agrega paquetes: usa `HttpClient`, `System.Text.Json`, SkiaSharp (ya presente para fotos) y DPAPI. Si en el futuro el asistente se muda a un servicio aparte, reutilizará la capa Application.

## Alternativas

- **WhatsApp:** mejor adopción, pero cuenta Business, número verificado y webhook público; incumple la premisa de no exponer la PC y agrega trámites.
- **Webhook de Telegram con Tailscale Funnel:** permitiría notificaciones inmediatas, pero publica un endpoint y complica el arranque; el long polling es suficiente para un hogar.
- **PWA propia:** control total de la interfaz, pero duplica desarrollo, autenticación y despliegue.
- **Correo:** no ofrece botones ni un flujo cómodo de fotos y confirmación.
- **SDK de Telegram (`Telegram.Bot`):** ahorra serialización, pero suma una dependencia y requiere aprobación; la superficie usada (mensajes, botones, fotos) es pequeña y se cubre con HTTP directo.

## Consecuencias

- No se abren puertos ni se necesitan certificados, túneles o un servidor siempre encendido.
- El bot solo está disponible mientras la app está abierta o en la bandeja; es una limitación aceptada y visible en la interfaz.
- Telegram es un intermediario: los chats de bots no tienen cifrado de extremo a extremo y el token es un secreto crítico. Se protege con DPAPI, se muestra enmascarado y se puede rotar.
- El long polling puede reentregar mensajes; se deduplican por `update_id` y las confirmaciones usan tokens opacos de un solo uso.
- La lógica de conversación queda separada del transporte y del modelo, lo que permite probarla sin red y cambiar de proveedor.
- Las tareas T-14.01 a T-14.07 del documento 13 cubren puertos, gateway, Gemini, consultas, alta desde foto, seguridad y pruebas.
