# 11 · Calidad, pruebas y rendimiento

*Proyecto Inventario del Hogar · Documento 11 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Objetivo

Lograr una app **rápida, intuitiva y sin errores** mediante pruebas automáticas, análisis estático, mediciones de rendimiento y una definición de terminado exigente.

## 2. Estrategia de pruebas

| Nivel | Qué prueba | Herramientas | Cantidad |
|---|---|---|---|
| Unitarias | Dominio (reglas RN-xx), validadores, ViewModels | xUnit, Shouldly, NSubstitute | La mayor parte |
| Integración | Casos de uso con SQLite real, migraciones, FTS5, API completa | xUnit, `WebApplicationFactory` | Muchas |
| Interfaz | Pruebas de humo de la ventana WPF y flujos críticos | FlaUI (MIT) | Pocas |
| Móvil | Historial de pruebas de ViewModels y cliente; el checkout actual no incluye proyecto ni pruebas | xUnit, NSubstitute (según el historial) | No verificable en este checkout |
| Rendimiento | Búsqueda, plano, arranque | BenchmarkDotNet, generador de datos | Por fase |

Se evitan `FluentAssertions` 8 o superior (licencia comercial) y las bibliotecas de pago. Se usa Shouldly; `AwesomeAssertions` es alternativa gratuita.

## 3. Cobertura mínima del 80 %

- Medida con `coverlet.collector` y `ReportGenerator`; la CI recopila y publica la cobertura como artefacto. El umbral automático del 80 % global o del código nuevo se activará al normalizar la medición en F12.
- Cuenta: dominio, aplicación, infraestructura propia, API y la **lógica de interfaz** (ViewModels y servicios de las apps).
- Se excluye de la medición únicamente: código generado, migraciones, clases `Program`, XAML y code-behind trivial, y los proyectos de pruebas.
- Aclaración honesta: el 80 % de la «interfaz» se alcanza probando los ViewModels sin dibujar nada, más unas pocas pruebas de humo de las ventanas; probar cada píxel automáticamente no es realista ni útil.
- Cobertura alta no basta: cada regla de negocio necesita casos válidos e inválidos.
- Validación ejecutada el 2026-12-04: las 1.200 pruebas de la solución Desktop pasaron (558 Domain, 73 API y 569 Desktop). Esa ejecución no recopiló cobertura; no tratar porcentajes históricos como medición actual.

## 4. Convenciones de prueba

- Nombre: `Metodo_Escenario_ResultadoEsperado`. Estructura Arrange, Act, Assert.
- Independientes del orden, la red y la hora real (`IClock` falso).
- La API se prueba con `WebApplicationFactory` y `TestServer`; las pruebas no abren puertos.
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
| Respuesta de la API (consulta simple) | menos de 150 ms | 60 s |
| Evaluación de alertas (50.000 lotes) | menos de 2 s | 60 s |
| Alta de un artículo con foto | menos de 3 s | 60 s |

Si una meta no se cumple, se registra como tarea de optimización; si se supera el límite, bloquea la entrega.

## 7. Buenas prácticas de rendimiento

- Todo `async`; la interfaz nunca se bloquea.
- Índices del documento 05 y proyecciones a DTO con `AsNoTracking`.
- Listas virtualizadas y carga bajo demanda por nivel.
- Miniaturas en caché; fotos grandes solo al abrir el detalle.
- Geometrías 3D compartidas y sin efectos costosos.

## 8. Registros y errores

- **Serilog** a archivos locales rotativos en `logs\`, con niveles y plantillas estructuradas.
- Manejo global de excepciones en escritorio y móvil: mensaje amable al usuario y detalle técnico al registro.
- Pantalla de «Registro de errores» opcional en Ajustes.
- Sin telemetría ni envío de datos a terceros.

## 9. Definición de terminado (resumen)

Compila sin advertencias, pruebas verdes, cobertura ≥ 80 %, formato verificado, sin secretos, documentación actualizada, presupuestos de rendimiento respetados y commit convencional. La lista completa está en el documento 14, sección 10.

## 10. Documentos relacionados

05 Datos · 12 DevOps · 13 Planificación · 14 Reglas para agentes
