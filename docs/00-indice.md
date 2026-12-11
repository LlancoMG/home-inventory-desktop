# 00 · Índice, visión y alcance

*Proyecto Inventario del Hogar · Documento 00 · v0.1 · 13 de octubre de 2026*

## 1. Visión

Una app para saber **qué tengo, cuánto queda y dónde está** en casa: comida, objetos importantes de uso poco frecuente y más. Los espacios se dibujan en un plano 2D (y luego en 3D), cada artículo tiene lotes, fotos y datos según su categoría, y la app avisa de vencimientos, stock bajo, garantías y préstamos. Funciona en la PC con Windows y se puede cargar y consultar a distancia desde un bot de Telegram alojado en la app. Es a la vez una herramienta útil y un proyecto de aprendizaje para dominar todo el ciclo de desarrollo con .NET.

**Principios:** local-first y datos cifrados · costo cero · simple primero, escalable después · calidad medible (80 % de cobertura) · documentación siempre al día · desarrollo asistido por agentes con reglas claras.

## 2. Mapa de documentos

| Nº | Documento | Qué encontrarás |
|---|---|---|
| 01 | [Requisitos y funcionalidades](01-requisitos.md) | Qué hace la app, prioridades y criterios de aceptación |
| 02 | [Arquitectura general](02-arquitectura.md) | Capas, diagramas, stack, estructura de la solución |
| 03 | [Capa de dominio](03-dominio.md) | Entidades, reglas de negocio, glosario |
| 04 | [Capa de aplicación](04-aplicacion.md) | Casos de uso y patrones |
| 05 | [Capa de datos](05-datos.md) | SQLite cifrada, modelo, búsqueda, fotos, respaldo |
| 06 | [Conectividad](06-conectividad.md) | Conexiones salientes, asistente de Telegram, evaluación de alertas |
| 07 | [Escritorio, plano 2D y vista 3D](07-escritorio-2d-3d.md) | WPF, pantalla principal, editor 2D y 3D, asistente |
| 08 | *(retirado)* | El documento móvil se eliminó con ADR-024 |
| 09 | [Notificaciones y tareas en segundo plano](09-notificaciones.md) | Tipos de aviso, reglas, ciclo de vida |
| 10 | [Seguridad y privacidad](10-seguridad.md) | Cifrado, cuentas, medidas por fase |
| 11 | [Calidad, pruebas y rendimiento](11-calidad.md) | Pruebas, cobertura, presupuestos de rendimiento |
| 12 | [Repositorios, DevOps y despliegue](12-devops.md) | Git, CI/CD, versionado, publicación |
| 13 | [Planificación y lista de tareas](13-planificacion.md) | Fases, tareas con casillas, horas, hitos, riesgos |
| 14 | [Reglas de desarrollo para agentes](14-reglas-agentes.md) | Autonomía, flujo, estándares, definición de terminado |
| 15 | [Registro de decisiones (ADR)](15-adr.md) | Decisiones y su motivo (cada una también en `adr/`) |
| 16 | [Servidor en la nube](16-servidor-nube.md) | Docker, PostgreSQL, cambio entre local y nube, operación (T-15.03) |
| — | [Términos de uso](legal/terminos-de-uso.md) y [Política de privacidad](legal/politica-de-privacidad.md) | Borradores para comercializar (T-15.04), no vigentes |
| — | `../AGENTS.md` | Resumen para agentes, en la raíz del repositorio |

## 3. Por dónde empezar

1. Leer este índice, el documento 01 y `memory.md`.
2. Leer el documento de arquitectura 02 y el estado del plan en 13; comprobar también el código y los archivos realmente versionados.
3. Antes de continuar una tarea, validar las casillas históricas frente al checkout actual.
4. Leer el documento de la capa afectada, implementar siguiendo el 14, ejecutar las validaciones pertinentes y registrar solo resultados reproducibles.

## 4. Decisiones clave de un vistazo

| Tema | Decisión |
|---|---|
| Plataformas | Windows (WPF); sin app móvil ni API HTTP (ADR-024) |
| Datos | SQLite cifrada con SQLCipher en la PC, búsqueda FTS5 |
| Acceso remoto | Solo mediante el bot de Telegram; la PC no abre puertos |
| Arquitectura | Clean Architecture simplificada, casos de uso propios (sin MediatR) |
| Vistas | Plano principal único 2D y vista/editor 3D; la selección y la búsqueda no abren subplanos |
| Notificaciones | Solo dentro de la app; vencimiento a 14 días por defecto |
| Asistente (F14) | Bot de Telegram opcional dentro de la app, long polling, Gemini para texto y visión, confirmación obligatoria; de las fotos solo se guarda, cifrado, el recorte de cada artículo nuevo |
| Calidad | 80 % de cobertura mínima, análisis estático, CI en GitHub Actions |
| Distribución | Instalador de Velopack sin actualización automática; datos fuera de la carpeta de instalación (ADR-025) |
| Costo | Cero: solo herramientas y paquetes gratuitos |

## 5. Glosario español ↔ inglés

| Español | Código |
|---|---|
| Hogar | `Household` |
| Espacio (casa, habitación, mueble, estante, caja) | `Space` (`Home`, `Room`, `Furniture`, `Shelf`, `Box`) |
| Categoría | `Category` |
| Artículo | `Item` |
| Lote | `StockLot` |
| Movimiento | `StockMovement` |
| Préstamo y contacto | `Loan`, `Contact` |
| Foto o adjunto | `Attachment` |
| Notificación | `Notification` |

## 6. Supuestos que tomé

- La estimación del plan supone 2 a 6 horas **por semana**; no se ha confirmado si esa disponibilidad sigue vigente.
- El asistente de Telegram vive dentro de la app de escritorio: solo responde mientras la app esté abierta o en la bandeja del sistema.
- Los commits llevan el tipo en inglés (`feat`, `fix`) y la descripción en español.
- Los spikes documentados validaron SQLCipher con FTS5 y HelixToolkit con .NET 10.
- Los diagramas están en formato Mermaid, que GitHub renderiza en los archivos `.md`.

## 7. Puntos por confirmar

1. **Constantes:** las reglas actuales indican minúsculas con guion bajo; falta confirmar si se mantiene esa convención.
2. **Horas:** el plan estima 2 a 6 horas semanales; confirmar si esa es todavía la disponibilidad.
3. **F14:** el plan, el alcance y la ausencia de paquetes nuevos ya fueron aprobados. El token de Telegram y la clave de Gemini se cargarán desde Ajustes cuando la implementación llegue a T-14.06; no se versionan ni se comparten por el chat.

## 8. Riesgos principales

El alcance es grande para empezar sin experiencia; se mitiga con la fase de aprendizaje, una tarea por vez y recalibración tras F1. Detalle en el documento 13, sección 6.

## 9. Historial de versiones

| Versión | Fecha | Cambios |
|---|---|---|
| 0.1 | 13/10/2026 | Primera versión de toda la documentación y del plan |
| 0.2 | 04/12/2026 | Actualiza el punto de entrada, registra el estado real de los repositorios y aclara el checkout móvil incompleto y el plano principal único |
| 0.3 | 06/12/2026 | Incorpora el asistente opcional por Telegram y Gemini (F14): alcance, requisitos, decisiones, seguridad y plan |
| 0.4 | 09/12/2026 | Retira la app móvil, la API HTTP, Tailscale y el contrato OpenAPI; Telegram pasa a ser el único acceso remoto (ADR-024). Elimina el documento 08 y los ADR 004, 009, 011 y 018 a 021; el 06 pasa a ser «Conectividad» |
| 0.5 | 09/12/2026 | Sistema visual unificado (documento 07, sección 8.1) y nueva regla 14 §2 / `AGENTS.md` regla 13: el agente instala directamente las skills que necesite y lo informa, y toda interfaz nueva usa los estilos compartidos (T-12.06) |
| 0.6 | 10/12/2026 | F12: mediciones con 10.000 y 50.000 artículos, registros con Serilog, textos en archivos de recursos y accesibilidad, instalador con Velopack (ADR-025), README con funciones e instalación y revisión final de `docs/` (T-12.01 a T-12.05) |
