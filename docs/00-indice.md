# 00 · Índice, visión y alcance

*Proyecto Inventario del Hogar · Documento 00 · v0.1 · 13 de octubre de 2026*

## 1. Visión

Una app para saber **qué tengo, cuánto queda y dónde está** en casa: comida, objetos importantes de uso poco frecuente y más. Los espacios se dibujan en un plano 2D (y luego en 3D), cada artículo tiene lotes, fotos y datos según su categoría, y la app avisa de vencimientos, stock bajo, garantías y préstamos. Funciona en la PC con Windows y se puede cargar y consultar desde un celular Android conectado a esa PC. Es a la vez una herramienta útil y un proyecto de aprendizaje para dominar todo el ciclo de desarrollo con .NET.

**Principios:** local-first y datos cifrados · costo cero · simple primero, escalable después · calidad medible (80 % de cobertura) · documentación siempre al día · desarrollo asistido por agentes con reglas claras.

## 2. Mapa de documentos

| Nº | Documento | Qué encontrarás |
|---|---|---|
| 01 | [Requisitos y funcionalidades](01-requisitos.md) | Qué hace la app, prioridades y criterios de aceptación |
| 02 | [Arquitectura general](02-arquitectura.md) | Capas, diagramas, stack, estructura de la solución |
| 03 | [Capa de dominio](03-dominio.md) | Entidades, reglas de negocio, glosario |
| 04 | [Capa de aplicación](04-aplicacion.md) | Casos de uso y patrones |
| 05 | [Capa de datos](05-datos.md) | SQLite cifrada, modelo, búsqueda, fotos, respaldo |
| 06 | [API y conectividad](06-api-conectividad.md) | Endpoints, guía de Tailscale/HTTPS, errores, sincronización |
| 07 | [Escritorio, plano 2D y vista 3D](07-escritorio-2d-3d.md) | WPF, pantalla principal, editor 2D y 3D |
| 08 | [Móvil Android](08-movil.md) | MAUI, pantallas, escaneo, plan B |
| 09 | [Notificaciones y tareas en segundo plano](09-notificaciones.md) | Tipos de aviso, reglas, ciclo de vida |
| 10 | [Seguridad y privacidad](10-seguridad.md) | Cifrado, cuentas, medidas por fase |
| 11 | [Calidad, pruebas y rendimiento](11-calidad.md) | Pruebas, cobertura, presupuestos de rendimiento |
| 12 | [Repositorios, DevOps y despliegue](12-devops.md) | Git, CI/CD, versionado, publicación |
| 13 | [Planificación y lista de tareas](13-planificacion.md) | Fases, tareas con casillas, horas, hitos, riesgos |
| 14 | [Reglas de desarrollo para agentes](14-reglas-agentes.md) | Autonomía, flujo, estándares, definición de terminado |
| 15 | [Registro de decisiones (ADR)](15-adr.md) | Decisiones y su motivo (cada una también en `adr/`) |
| — | `../AGENTS.md` | Resumen para agentes, en la raíz del repositorio |

## 3. Por dónde empezar

1. Leer este índice, el documento 01 y `memory.md`.
2. Leer el documento de arquitectura 02 y el estado del plan en 13; comprobar también el código y los archivos realmente versionados.
3. Antes de continuar una tarea, validar las casillas históricas frente al checkout actual. En particular, el repositorio móvil disponible no contiene ahora mismo los proyectos MAUI ni sus pruebas.
4. Leer el documento de la capa afectada, implementar siguiendo el 14, ejecutar las validaciones pertinentes y registrar solo resultados reproducibles.

## 4. Decisiones clave de un vistazo

| Tema | Decisión |
|---|---|
| Plataformas | Windows (WPF) y Android (MAUI), proyectos y repos separados |
| Datos | SQLite cifrada con SQLCipher en la PC, búsqueda FTS5 |
| Conexión celular | API HTTP en la PC por Tailscale; sin conexión más adelante |
| Arquitectura | Clean Architecture simplificada, casos de uso propios (sin MediatR) |
| Vistas | Plano principal único 2D y vista/editor 3D; la selección y la búsqueda no abren subplanos |
| Notificaciones | Solo dentro de la app; vencimiento a 14 días por defecto |
| Calidad | 80 % de cobertura mínima, análisis estático, CI en GitHub Actions |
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
- La API se aloja dentro de la app de escritorio: el celular solo conecta mientras la app esté abierta o en la bandeja del sistema.
- El orden planificado priorizó «PC + celular», luego el plano 2D y después la vista/editor 3D.
- Los commits llevan el tipo en inglés (`feat`, `fix`) y la descripción en español.
- Los spikes documentados validaron SQLCipher con FTS5, HelixToolkit con .NET 10 y MAUI en Android; el código móvil no está disponible en el checkout actual.
- Los diagramas están en formato Mermaid, que GitHub renderiza en los archivos `.md`.

## 7. Puntos por confirmar

1. **Constantes:** las reglas actuales indican minúsculas con guion bajo; falta confirmar si se mantiene esa convención.
2. **Horas:** el plan estima 2 a 6 horas semanales; confirmar si esa es todavía la disponibilidad.
3. **Cliente móvil:** recuperar o localizar las fuentes y pruebas del repo móvil antes de considerar vigente su estado histórico de implementación.

## 8. Riesgos principales

El alcance es grande para empezar sin experiencia; se mitiga con la fase de aprendizaje, una tarea por vez y recalibración tras F1. Detalle en el documento 13, sección 6.

## 9. Historial de versiones

| Versión | Fecha | Cambios |
|---|---|---|
| 0.1 | 13/10/2026 | Primera versión de toda la documentación y del plan |
| 0.2 | 04/12/2026 | Actualiza el punto de entrada, registra el estado real de los repositorios y aclara el checkout móvil incompleto y el plano principal único |
