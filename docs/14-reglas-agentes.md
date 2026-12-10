# 14 · Reglas de desarrollo para agentes

*Proyecto Inventario del Hogar · Documento 14 de 15 · v0.1 · 13 de octubre de 2026*

Este archivo va en `docs/14-reglas-agentes.md`. Aplica a GitHub Copilot, Claude (chat o Code) y cualquier otro agente.
`AGENTS.md` es el resumen; este documento es la versión completa y prevalece ante cualquier conflicto.
Una instrucción explícita del usuario en la tarea prevalece sobre estas reglas, salvo en las prohibiciones de la sección 2.

## 1. Principios

1. **Entender antes de escribir.** Lee la tarea, el documento de la capa y el código vecino.
2. **Cambio mínimo y relacionado.** Solo lo necesario para la tarea.
3. **Todo cambio es verificable.** Sin pruebas no está terminado.
4. **La documentación es parte del código.** Se actualiza con cada cambio.
5. **Ante la duda, preguntar.** Una pregunta a tiempo cuesta menos que una refactorización.
6. **Costo cero.** Ninguna herramienta o paquete de pago.

## 2. Nivel de autonomía

### Permitido sin pedir permiso
- Crear archivos y carpetas necesarios para la tarea.
- Refactorizar, renombrar y reorganizar código relacionado con la tarea, siempre que las pruebas sigan pasando.
- Agregar pruebas nuevas.
- Mejorar nombres, simplificar y quitar duplicación dentro del área tocada.
- Reemplazar código dentro de la tarea (reemplazar no es lo mismo que borrar funcionalidad).
- **Skills del agente:** si una tarea se resuelve mejor con una skill (de Claude Code, del catálogo de plugins o de `.github/skills/`), instalarla o cargarla directamente, sin pedir permiso, y seguir con el trabajo. Solo skills gratuitas y de fuentes oficiales o del propio repositorio; se nombran en el informe final. No es una excepción a la regla de paquetes NuGet ni a las prohibiciones de esta sección.
- **Consistencia visual:** toda pantalla o control nuevo usa los estilos y colores de `Themes/` (documento 07, sección 8.1). No se agregan colores fijos ni plantillas de botón propias en las vistas; si falta una variante, se agrega a `BaseStyles.xaml` con su clave en ambos temas.

### Requiere aprobación explícita
- Agregar o actualizar paquetes NuGet o herramientas (indicar licencia, mantenimiento y por qué es necesario).
- Cambiar la arquitectura, las capas o las referencias entre proyectos.
- Crear migraciones de base de datos que modifiquen o eliminen datos existentes.
- Modificar CI/CD, hooks, `.editorconfig` o estas reglas.
- Tocar cifrado, autenticación o manejo de claves.
- Cualquier cambio fuera del alcance de la tarea.

### Prohibido siempre
- Hacer commit o push directo a `main`.
- Borrar archivos, funcionalidades, tests, migraciones, datos o secciones de documentación sin autorización explícita.
- Borrar o desactivar tests. Los tests existentes solo se **modifican** cuando el usuario lo solicita.
- Subir secretos, claves, contraseñas o datos reales.
- Desactivar warnings, analizadores, cifrado o verificaciones de CI.
- Usar paquetes de pago o de licencia restrictiva.
- Editar una migración ya aplicada.

## 3. Flujo de trabajo por tarea

1. **Leer:** la tarea en `docs/13-planificacion.md` (su ID, por ejemplo `T-2.04`), el documento de su capa y la definición de terminado.
2. **Rama:** crear `tipo/T-X.XX-descripcion` desde `main` actualizada. Para tareas M o L, escribir un plan de 3 a 5 líneas antes de implementar.
3. **Una tarea a la vez.** Solo se agrupan varias si están muy relacionadas y hacerlo es más eficiente; en ese caso se declara qué tareas se agrupan y por qué.
4. **Implementar y probar la función:** escribir o ajustar pruebas, ejecutar `dotnet test`, corregir y repetir hasta que la función esté completa y las pruebas pasen.
5. **Recién entonces actualizar la documentación:** documentos afectados y casilla de la tarea con fecha (ver sección 8).
6. **Verificar la definición de terminado** (sección 10).
7. **Commit convencional** y PR hacia `main`. El merge lo realiza el usuario.
8. **Informe final** con el formato de la sección 11.

## 4. Git y commits

- Ramas cortas: `feat/T-3.04-buscador`, `fix/T-2.05-traslado-parcial`, `docs/T-0.08-reglas`.
- Formato: `tipo(alcance): descripción en español, en minúscula y en presente`.
- Tipos: `feat`, `fix`, `docs`, `refactor`, `test`, `perf`, `build`, `ci`, `chore`.
- Alcances: `domain`, `app`, `data`, `desktop`, `docs`, `ci`, `deps`, `tests`.
- Commits pequeños y atómicos. Un commit, una idea.
- Cambios incompatibles: pie `BREAKING CHANGE: descripción`. Referencia a la tarea: pie `Refs: T-3.04`.
- Ejemplos: `feat(app): agrega traslado parcial de lotes`, `fix(data): corrige índice de búsqueda sin tildes`, `docs(docs): actualiza modelo de datos`.

## 5. Estándares de código

### Idioma
- Documentación, comentarios y textos de interfaz: **español**.
- Identificadores (variables, clases, métodos, tablas): **inglés**, para simplificar. Los términos del dominio siguen el glosario del documento 00.

### Nomenclatura

| Elemento | Estilo | Ejemplo |
|---|---|---|
| Variables locales y parámetros | `snake_case` | `expiry_date`, `low_stock_items` |
| Campos privados | `_snake_case` | `_db_context` |
| Clases, structs, enums, propiedades, métodos, eventos, namespaces | `PascalCase` (primera letra mayúscula) | `StockLot`, `ExpiryDate`, `MoveLotAsync` |
| Interfaces | `I` + `PascalCase` | `IClock` |
| Constantes | minúsculas con `_` | `default_expiry_alert_days` |
| Métodos asíncronos | sufijo `Async` | `HandleAsync` |

> **PENDIENTE DE CONFIRMAR:** se indicó que las constantes van «todo en minúsculas». Lo habitual en C# es MAYÚSCULAS o PascalCase. Hasta que el usuario confirme, se aplica lo indicado (minúsculas con guion bajo). El `.editorconfig` se ajusta cuando se confirme.

Reglas de nombres: descriptivos y ligados a su uso; sin abreviaturas (salvo `id`, `db`, `ui`); booleanos con prefijo `is`, `has`, `can`; colecciones en plural.
Los nombres propios de las APIs de .NET se respetan tal cual (no se renombran).

### Comentarios
- Solo cuando aclaren el **porqué** o una lógica no evidente. En español.
- Nada de comentarios que repitan el código ni código comentado.
- `TODO` solo si lleva el ID de una tarea del plan: `// TODO(T-7.04): ...`.

### Estructura y buenas prácticas
- Métodos cortos (orientativo: hasta unas 30 líneas), con una sola responsabilidad y retornos tempranos.
- `async` de punta a punta: nunca `.Result` ni `.Wait()`. Pasar `CancellationToken`.
- `Nullable` activado; evitar `null` cuando se pueda.
- Errores esperados con `Result<T>`; excepciones solo para lo inesperado. Nunca `catch` vacío.
- Tiempo siempre mediante `IClock` y en UTC. Identificadores `Guid` v7.
- DTO como `record` inmutables. Sin números ni textos mágicos.
- Logs con plantillas de Serilog; nunca registrar contraseñas, tokens ni claves.
- El estilo se verifica con `.editorconfig`, analizadores y `dotnet format --verify-no-changes`.

## 6. Arquitectura: reglas de dependencia

- `Domain` no referencia nada del proyecto.
- `Application` referencia solo `Domain`.
- `Infrastructure` referencia `Application` y `Domain`, e implementa sus puertos.
- `Desktop` usa `Application`. `Infrastructure` solo se referencia en la raíz de composición.
- Sin lógica de negocio en XAML, ViewModels ni en el asistente de Telegram: va en `Domain` o `Application`.
- Los ViewModels no usan tipos de UI (`System.Windows`, controles). El code-behind es mínimo.
- Sin dependencias circulares.

## 7. Pruebas

- Toda función nueva o modificada lleva pruebas.
- Cobertura mínima del **80 %**, tanto del código nuevo como del global.
- Nombres: `Metodo_Escenario_ResultadoEsperado`. Estructura Arrange–Act–Assert.
- Pruebas independientes: sin depender del orden, la red o la hora real (usar `IClock` falso).
- Un bug se corrige escribiendo primero la prueba que lo reproduce.
- Integración con SQLite real (en memoria o archivo temporal). Pruebas de UI: pocas y de humo.
- Prohibido `Skip`, `Ignore` o comentar pruebas para que pase el build.

## 8. Documentación

| Si cambias... | Actualiza... |
|---|---|
| Entidades o reglas de negocio | `03-dominio.md` |
| Casos de uso | `04-aplicacion.md` |
| Tablas, índices, migraciones | `05-datos.md` |
| Conexiones externas o asistente | `06-conectividad.md` y `07-escritorio-2d-3d.md` (sección 11) |
| Pantallas de escritorio | `07-escritorio-2d-3d.md` |
| Alertas | `09-notificaciones.md` |
| Seguridad | `10-seguridad.md` |
| Una decisión de arquitectura | nuevo ADR en `docs/adr/` y `15-adr.md` |
| Cualquier tarea terminada | casilla en `13-planificacion.md` |

- Marcar tareas así: `- [x] **T-2.04** ... (2026-11-03)`.
- Los documentos se escriben en español y no se borran secciones sin autorización: se corrigen o se marcan como obsoletas.

## 9. Base de datos y dependencias

**Migraciones:** incrementales, nunca se edita una migración aplicada, se revisa el SQL generado, y los cambios destructivos requieren autorización. Los datos semilla son idempotentes. La búsqueda de texto completo (FTS5) se crea con SQL manual dentro de migraciones.

**Dependencias:** antes de proponer un paquete, verificar versión estable vigente, licencia gratuita y permisiva (MIT, Apache 2.0, BSD o Microsoft), mantenimiento activo y necesidad real.
Evitar: MediatR, AutoMapper, FluentAssertions 8 o superior, componentes comerciales (Syncfusion, Telerik, DevExpress), Hangfire Pro.

## 10. Definición de terminado (DoD)

- [ ] Compila sin errores ni warnings (`dotnet build -warnaserror`).
- [ ] Todas las pruebas pasan y la cobertura del código nuevo es de al menos 80 %.
- [ ] `dotnet format --verify-no-changes` sin diferencias.
- [ ] Nomenclatura y comentarios según la sección 5.
- [ ] Sin secretos, datos reales ni `TODO` sin ID de tarea.
- [ ] Sin eliminaciones no autorizadas.
- [ ] Documentación actualizada (sección 8) y tarea marcada con fecha.
- [ ] Presupuestos de rendimiento respetados (documento 11).
- [ ] Commit convencional en una rama; PR listo.
- [ ] Informe final entregado.

## 11. Comunicación

**Preguntar antes de implementar cuando:** el requisito es ambiguo, hay más de una interpretación razonable, el cambio afecta datos existentes, o dos documentos se contradicen.

**Formato del informe final:**
1. Tarea(s) completada(s) y resultado.
2. Archivos creados, modificados y documentos actualizados.
3. Pruebas ejecutadas y cobertura.
4. Decisiones tomadas y alternativas descartadas.
5. Pendientes, riesgos o preguntas para el usuario.

## 12. Reparto entre agentes

| Agente | Úselo para | Evitar |
|---|---|---|
| Claude | Diseño, tareas L, depuración compleja, migraciones, revisión de código, tareas que tocan varias capas | Tareas triviales repetitivas |
| GitHub Copilot | Autocompletado, pruebas repetitivas, XAML y DTO repetitivos, tareas S y M acotadas | Decisiones de arquitectura |
| Otros agentes | Tareas S: formato, renombres, documentación, correcciones menores | Cualquier tarea M o L |

Todos siguen exactamente las mismas reglas. El plan etiqueta cada tarea con el agente sugerido.

## 13. Cambios a este documento

Solo con aprobación del usuario. Cada cambio se registra en el historial del documento 00.
