# 09 · Notificaciones y tareas en segundo plano

*Proyecto Inventario del Hogar · Documento 09 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Define qué avisos genera la app, cuándo, cómo se configuran y cómo se muestran. **Todas las notificaciones son internas de la app** (escritorio y móvil): sin correo, push ni mensajería externa.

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

## 4. Cómo se calculan

1. Un `NotificationEvaluator` (caso de uso `EvaluateAlerts`) revisa lotes, artículos y préstamos con el reloj `IClock`.
2. Un `BackgroundService` con `PeriodicTimer` lo ejecuta al iniciar la aplicación y luego cada hora; también se dispara tras cambios relevantes de stock.
3. Cada notificación tiene una **clave de deduplicación** (`tipo + entidad + periodo`), para no repetirla en cada evaluación.
4. Si la condición deja de cumplirse (se repuso el stock, se devolvió el préstamo), la notificación se marca como **resuelta**.
5. Las notificaciones `ChangedByOther` nacen de eventos de dominio en el momento del cambio y se agrupan para no saturar.

## 5. Ciclo de vida

Nueva → Leída → (Pospuesta hasta una fecha) → Descartada o Resuelta automáticamente. El usuario puede marcar todas como leídas.

## 6. Presentación

- **Escritorio:** icono de campana con contador en la barra superior; al abrirlo, lista ordenada por severidad y fecha; clic lleva al artículo o espacio y lo resalta en el plano. Aviso emergente discreto dentro de la ventana para las críticas.
- **Móvil:** pantalla de notificaciones y contador en la barra; se actualiza al abrir la app y cada pocos segundos mientras está en primer plano (sin servicios en segundo plano en Android).
- Solo se ven cuando la app está abierta; se acumulan mientras tanto.

## 7. Reglas de calidad

- Evaluación rápida (consultas indexadas por fecha de vencimiento) aunque haya decenas de miles de lotes.
- Pruebas con reloj falso para todos los tipos y para la deduplicación y la resolución automática.
- Los textos son claros y accionables («La leche vence en 3 días · Cocina › Heladera»).

## 8. Fuera de alcance (por ahora)

Notificaciones del sistema operativo, push al celular, correo y Telegram. El diseño permite agregarlas después con un puerto `INotificationChannel`.

## 9. Documentos relacionados

03 Dominio · 04 Aplicación · 07 Escritorio · 08 Móvil
