# 11 · Calidad, pruebas y rendimiento

*Proyecto Inventario del Hogar · Documento 11 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Objetivo

Lograr una app **rápida, intuitiva y sin errores** mediante pruebas automáticas, análisis estático, mediciones de rendimiento y una definición de terminado exigente.

## 2. Estrategia de pruebas

| Nivel | Qué prueba | Herramientas | Cantidad |
|---|---|---|---|
| Unitarias | Dominio (reglas RN-xx), validadores, ViewModels | xUnit, Shouldly, NSubstitute | La mayor parte |
| Integración | Casos de uso con SQLite real, migraciones y FTS5 | xUnit | Muchas |
| Interfaz | Pruebas de humo de la ventana WPF y flujos críticos | FlaUI (MIT) | Pocas |
| Asistente (F14) | Intenciones, estados, validación de Gemini, lista blanca, límites, auditoría y ciclo de vida del host; de punta a punta (`AssistantEndToEndTests`), consulta, alta por foto/texto/voz, mover, eliminar, préstamos, roles, presupuestos y privacidad | xUnit con `HttpMessageHandler` falsos de Telegram y Gemini, gateway y modelo reales y base SQLite real | Media |
| Rendimiento | Búsqueda, plano, arranque | BenchmarkDotNet, generador de datos | Por fase |

Se evitan `FluentAssertions` 8 o superior (licencia comercial) y las bibliotecas de pago. Se usa Shouldly; `AwesomeAssertions` es alternativa gratuita.

## 3. Cobertura mínima del 80 %

- Medida con `coverlet.collector` y `ReportGenerator`; la CI recopila y publica la cobertura como artefacto. El umbral automático del 80 % global o del código nuevo se activará al normalizar la medición en F12.
- Cuenta: dominio, aplicación, infraestructura propia y la **lógica de interfaz** (ViewModels y servicios del escritorio).
- Se excluye de la medición únicamente: código generado, migraciones, clases `Program`, XAML y code-behind trivial, y los proyectos de pruebas.
- Aclaración honesta: el 80 % de la «interfaz» se alcanza probando los ViewModels sin dibujar nada, más unas pocas pruebas de humo de las ventanas; probar cada píxel automáticamente no es realista ni útil.
- Cobertura alta no basta: cada regla de negocio necesita casos válidos e inválidos.
- Validación ejecutada el 2026-12-09, tras retirar la API y el móvil (ADR-024): las 1.474 pruebas de la solución pasaron (886 Domain y 588 Desktop), en `Release` y con `-m:1`. Se quitaron las 73 pruebas de API y las de sesiones con token, clave JWT, host de la API y consulta de códigos de barras; se agregaron 8 de `AlertEvaluationService`. No se recopiló cobertura.
- Validación ejecutada el 2026-12-10, tras T-12.04: las 1.872 pruebas de la solución pasaron (1.060 Domain y 812 Desktop), en `Release` y con `-m:1`. Desde T-12.03, `SharedWpfApplication` crea una sola `Application` WPF para todas las pruebas, con cierre explícito, así que el resultado ya no depende del orden de ejecución.
- Validación ejecutada el 2026-12-11, tras T-14.14: las 1.907 pruebas de la solución pasaron (1.068 Domain y 839 Desktop), en `Release` y con `-m:1`. Incluye 5 pruebas nuevas sobre el resumen de avisos (`AssistantNotificationDigest`) y el cursor por chat, y 1 del host que comprueba el envío de un único mensaje con todos los avisos nuevos.
- Validación anterior, del 2026-12-08: las 1.551 pruebas de la solución Desktop pasaron (893 Domain, 73 API y 585 Desktop, incluidas 3 de rendimiento 3D, las 40 de T-14.08 sobre alta por texto, datos opcionales, sugerencias de comidas y adaptador de inventario, las 65 de T-14.06, la regresión del gateway de Telegram sin `BaseAddress` y las 43 de T-14.09 sobre búsqueda normalizada, eliminación/movimiento, botones de campos cerrados y notas de voz). Se ejecutó con `-m:1` porque la prueba de rendimiento 3D es sensible a la carga paralela de las tres suites. En `HomeInventory.Domain.Tests` se recopiló cobertura sobre los componentes nuevos del asistente; la solución completa sigue sin umbral automático de cobertura.

## 4. Convenciones de prueba

- Nombre: `Metodo_Escenario_ResultadoEsperado`. Estructura Arrange, Act, Assert.
- Independientes del orden, la red y la hora real (`IClock` falso).
- El asistente usa `HttpMessageHandler` falsos para Telegram y Gemini; nunca se llaman servicios externos en CI. Las fotos de prueba se generan sintéticamente y se verifica que no queden temporales.
- Constructores de datos de prueba (builders) para entidades.
- Un bug se corrige escribiendo primero la prueba que lo reproduce.
- Prohibido saltar, ignorar o borrar pruebas para que pase el build.

## 5. Análisis estático y estilo

- `Nullable` activado y `TreatWarningsAsErrors` en `Directory.Build.props`.
- Analizadores de .NET y `.editorconfig` con las reglas de nomenclatura del proyecto (documento 14).
- `dotnet format --verify-no-changes` en las tareas que tocan archivos nuevos, con `--include`; el chequeo global espera a normalizar la codificación de los archivos históricos.
- Revisión de paquetes con `dotnet list package --vulnerable --include-transitive`.

## 6. Presupuestos de rendimiento

El límite absoluto aceptado es de **menos de 1 minuto** en cualquier operación. Como objetivo de calidad se fijan metas mucho más exigentes; se miden en una PC de referencia con datos de 1.000, 10.000 y 50.000 artículos.

| Operación | Meta | Límite máximo |
|---|---|---|
| Arranque de la app de escritorio | menos de 5 s | 60 s |
| Búsqueda mientras se escribe (10.000 artículos) | menos de 200 ms | 60 s |
| Búsqueda (50.000 artículos) | menos de 500 ms | 60 s |
| Abrir un nivel del plano 2D (hasta 500 espacios) | menos de 1 s | 60 s |
| Arrastrar en el plano o la vista 3D | 30 cuadros por segundo o más | — |
| Evaluación de alertas (50.000 lotes) | menos de 2 s | 60 s |
| Alta de un artículo con foto | menos de 3 s | 60 s |
| Consulta de ubicación o stock (sin IA) | menos de 1 s | 60 s |
| Consulta con Gemini | menos de 8 s | 60 s |
| Foto: descarga, análisis y vista previa | menos de 20 s | 60 s |
| Memoria por foto analizada | menos de 50 MB | 100 MB |
| Arranque del bot sin bloquear la interfaz | menos de 2 s | 60 s |

Si una meta no se cumple, se registra como tarea de optimización; si se supera el límite, bloquea la entrega.

Desde `T-14.07` (2026-12-10), `AssistantEndToEndTests` verifica en cada ejecución tres metas del asistente sobre la cadena completa sin red: consulta sin IA en menos de 1 s, foto hasta la vista previa en menos de 20 s (una foto sintética de 3000 × 2000 px) y arranque del bot en menos de 2 s. La consulta con Gemini (8 s) y la memoria por foto dependen del servicio real y del equipo: se miden en la calibración manual del documento 07, sección 11.12, donde también están el presupuesto de llamadas a Gemini y los umbrales calibrables.

### 6.1 Mediciones con 10.000 y 50.000 artículos (`T-12.01`, 2026-12-10)

`PerformanceBudgetTests` (rasgo `Category=Performance`) genera el inventario con `TestDataGenerator` sobre SQLite real con FTS5, agrega 500 muebles a una habitación y mide cada operación tomando la mejor de tres ejecuciones tras una de calentamiento. Corre con la suite; para omitirla: `dotnet test --filter "Category!=Performance"`. Tiempos en la PC de desarrollo, `Release`:

| Operación | 10.000 antes | 10.000 después | 50.000 antes | 50.000 después | Meta |
|---|---|---|---|---|---|
| Búsqueda «arroz» | 39 ms | 30 ms | 76 ms | 93 ms | 200 / 500 ms |
| Búsqueda parcial «destorn» | 92 ms | 26 ms | 80 ms | 84 ms | 200 / 500 ms |
| Abrir un nivel con más de 500 espacios | — | 12 ms | — | 7 ms | 1 s |
| Evaluación de alertas (recurrente) | 1.162 ms | 417 ms | **57.507 ms** | 1.344 ms | 2 s |
| Primera evaluación (crea los avisos) | — | 837 ms | — | 2.762 ms | — |
| Generación de los datos de prueba | 12,2 s | 6,4 s | 63,7 s | 16,2 s | — |

Optimizaciones:

- `EvaluateAlertsHandler` recorría todos los lotes por cada artículo con stock mínimo para armar su ubicación, y rearmaba la ruta de cada lote: era cuadrático y con 50.000 artículos rozaba el límite de 60 s. Ahora agrupa los lotes por artículo una vez y guarda la ruta de cada espacio (×43 más rápido).
- `TestDataGenerator` vacía el seguimiento de EF Core después de cada bloque de 500 artículos; antes la detección de cambios crecía con cada bloque.
- La búsqueda y la apertura de niveles ya cumplían las metas con holgura; no se tocaron.

La primera evaluación con 50.000 artículos supera la meta de 2 s (2,8 s) porque inserta miles de avisos de una vez; ocurre una sola vez y queda muy lejos del límite, así que se acepta. El arranque de la app y los cuadros por segundo del arrastre no se pueden medir sin interfaz: quedan para la comprobación manual del usuario.

## 7. Buenas prácticas de rendimiento

- Todo `async`; la interfaz nunca se bloquea.
- Índices del documento 05 y proyecciones a DTO con `AsNoTracking`.
- Listas virtualizadas y carga bajo demanda por nivel.
- Miniaturas en caché; fotos grandes solo al abrir el detalle.
- Geometrías 3D compartidas y sin efectos costosos.
- Fotos del asistente reencuadradas antes de la IA, concurrencia acotada y ninguna llamada de red en el hilo de interfaz.

## 8. Registros y errores

- **Serilog** a archivos locales rotativos en `logs\`, con niveles y plantillas estructuradas.
- Manejo global de excepciones en el escritorio: mensaje amable al usuario y detalle técnico al registro.
- Pantalla de «Registro de errores» opcional en Ajustes.
- Implementado en `T-12.02` (2026-12-10): `AppLog` con Serilog 4.4.0 y `Serilog.Sinks.File` 7.0.0 en `%LOCALAPPDATA%\InventarioDelHogar\logs` (un archivo por día, 10 MB, 14 días), `LogRedactor` para ocultar tokens y claves, `UnhandledErrorPolicy` para el aviso amable y `ErrorLogWindow` en Configuración. Detalle en el documento 07 §8.4.
- Sin telemetría ni envío de datos a terceros. La única excepción opt-in es el asistente: envía texto o fotos a Gemini y usa Telegram como transporte, con aviso previo. Sus registros no incluyen tokens, claves, imágenes ni el texto completo.

## 9. Definición de terminado (resumen)

Compila sin advertencias, pruebas verdes, cobertura ≥ 80 %, formato verificado, sin secretos, documentación actualizada, presupuestos de rendimiento respetados y commit convencional. La lista completa está en el documento 14, sección 10.

## 10. Documentos relacionados

05 Datos · 12 DevOps · 13 Planificación · 14 Reglas para agentes
