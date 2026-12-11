# 09 · Notificaciones y tareas en segundo plano

*Proyecto Inventario del Hogar · Documento 09 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Define qué avisos genera la app, cuándo, cómo se configuran y cómo se muestran. **Todas las notificaciones son internas de la app** (escritorio): sin correo, push ni mensajería externa.

## 2. Tipos de notificación

| Tipo | Se genera cuando | Severidad | Config. por defecto |
|---|---|---|---|
| `ExpiryApproaching` | El vencimiento de un lote está dentro de los días de aviso | Advertencia | 14 días |
| `Expired` | El lote ya venció | Crítica | Siempre |
| `LowStock` | El stock propio ≤ stock mínimo del artículo | Advertencia | Si hay mínimo definido |
| `OutOfStock` | El stock disponible llega a 0 y hay mínimo definido | Crítica | Siempre |
| `WarrantyExpiring` | La garantía vence dentro de los días de aviso | Información | 14 días |
| `LoanOverdue` | Un préstamo pasó su fecha prevista de devolución | Advertencia | Siempre |
| `LoanDueSoon` | Faltan pocos días para la devolución prevista | Información | 3 días |
| `ChangedByOther` | Otro usuario del hogar movió, eliminó o cambió la cantidad de algo | Información | Activada |

## 3. Configuración de umbrales

Prioridad, de más a menos específica: **artículo → categoría → hogar**. El valor por defecto del hogar es de **2 semanas (14 días)**. Cada usuario puede desactivar tipos para sí mismo.

Implementado en `T-8.06`: `AlertSettings` guarda `ExpiryAlertDays`, `WarrantyAlertDays` y `LoanDueSoonDays` por hogar, con valores por defecto 14, 14 y 3 y rango 0–365. Sin fila se usan esos valores sin crearla; `CU-65` permite consultarlos y actualizarlos. La garantía y el préstamo usan el umbral del hogar, y el vencimiento respeta la prioridad artículo → categoría → hogar. El filtro `ExpiringSoon` de la búsqueda aplica el mismo umbral.

## 4. Cómo se calculan

1. Un `NotificationEvaluator` (caso de uso `EvaluateAlerts`) revisa lotes, artículos y préstamos con el reloj `IClock`.
2. `AlertEvaluationService` (escritorio) lo ejecuta con `PeriodicTimer` al iniciar la sesión y luego cada hora. Un fallo puntual se registra en el registro de errores (`AppLog`, T-12.02) y no detiene la aplicación. Antes de ADR-024 lo hacía un `BackgroundService` dentro del host de la API.
3. Cada notificación tiene una **clave de deduplicación** (`tipo + entidad + periodo`), para no repetirla en cada evaluación. El periodo es la fecha del vencimiento, la garantía o la devolución (`yyyyMMdd`) y `current` para el stock.
4. Si la condición deja de cumplirse (se repuso el stock, se devolvió el préstamo), la notificación se marca como **resuelta**; si vuelve a cumplirse, se **reabre** salvo que el usuario la haya descartado.
5. Las notificaciones `ChangedByOther` se generan en la capa de aplicación antes de guardar el cambio: una por cada miembro del hogar distinto del autor, agrupadas por artículo, autor y día (`yyyyMMdd`) para no saturar.

## 5. Ciclo de vida

Nueva → Leída → (Pospuesta hasta una fecha) → Descartada o Resuelta automáticamente. El usuario puede marcar todas como leídas.

## 6. Presentación

- **Escritorio:** icono de campana con contador en la barra superior; al abrirlo, lista ordenada por severidad y fecha; clic lleva al artículo o espacio y lo resalta en el plano. Aviso emergente discreto dentro de la ventana para las críticas.
- Solo se ven cuando la app está abierta; se acumulan mientras tanto.

Implementado en `T-8.07`: la campana de la barra superior muestra el número de avisos sin leer y abre `NotificationsWindow`. La ventana presenta la lista ordenada, marca uno o todos como leídos, pospone 1, 3 o 7 días y descarta. El contador se refresca al iniciar, al actualizar la pantalla y al cerrar el centro de notificaciones. La navegación al artículo o espacio desde la lista queda para una tarea posterior. En la corrección del 2026-11-21 la lista vuelve a mostrarse (el estilo global de `ListViewItem` usaba un presentador de `GridView`), con título de 16 px, mensaje de 13 px y la entidad afectada («Artículo», «Lote de stock» o «Préstamo») junto al tipo y la fecha.

## 7. Reglas de calidad

- Evaluación rápida (consultas indexadas por fecha de vencimiento) aunque haya decenas de miles de lotes.
- Pruebas con reloj falso para todos los tipos y para la deduplicación y la resolución automática.
- Los textos son claros y accionables («La leche vence en 3 días · Cocina › Heladera»).

## 8. Fuera de alcance (por ahora)

Notificaciones del sistema operativo y correo. El asistente de Telegram, opt-in, sí reenvía los avisos a los chats autorizados como un mensaje resumen único: al aparecer avisos nuevos y, como recordatorio, a las 9:00 (documento 07, §11.7.2 y §11.7.3). No hay un canal genérico `INotificationChannel`; el envío vive en `AssistantHostService`.

## 9. Documentos relacionados

03 Dominio · 04 Aplicación · 06 Conectividad · 07 Escritorio
