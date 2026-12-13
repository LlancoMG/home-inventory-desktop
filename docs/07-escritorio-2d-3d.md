# 07 · Escritorio, plano 2D y vista 3D

*Proyecto Inventario del Hogar · Documento 07 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Describe la aplicación de Windows: tecnología, pantalla principal, plano 2D, vista y editor 3D, y cómo se conectan con la búsqueda. Proyecto: `HomeInventory.Desktop`.

## 2. Tecnología

| Tema | Decisión |
|---|---|
| UI | **WPF** sobre .NET 10 (estable y muy documentada para Windows) |
| Patrón | **MVVM** con `CommunityToolkit.Mvvm` (generadores de código para propiedades y comandos) |
| Composición | `App.xaml.cs` arma los servicios a mano y arranca la interfaz, la evaluación de alertas y el asistente en el mismo proceso |
| Tema | Claro y oscuro (oscuro por defecto) con diccionarios de recursos; evaluar el tema Fluent incluido en las versiones recientes de WPF |
| Bandeja del sistema | `NotifyIcon` de WinForms (`UseWindowsForms`) sin paquete adicional; mantiene activos las alertas y el asistente al cerrar la ventana |
| Plano 2D | Canvas de WPF con un panel propio; SkiaSharp solo si el rendimiento lo exige |
| 3D | `HelixToolkit.Wpf` 3.1.2 (MIT, probado con .NET 10 en `T-9.01`) |
| Pruebas | ViewModels con xUnit; pruebas de humo de la ventana con FlaUI |

Si Avalonia fuera necesaria en el futuro (Linux o macOS), los ViewModels y la capa de aplicación se reutilizan; solo se rehacen las vistas.

## 3. Pantalla principal

```text
+--------------------------------------------------------------------+
| [Buscador........................]  + Agregar  Notif(3)  Cuenta  Tema |
+----------------------------------+---------------------------------+
|      PLANO 2D  /  VISTA 3D       |  PANEL DERECHO                  |
|      (centro de la pantalla)     |  Datos del artículo o espacio   |
|      + tabla plana de contenido  |  (minimizable)                  |
+----------------------------------+---------------------------------+
| Estado: mensajes, asistente, ruta de datos                          |
+--------------------------------------------------------------------+
```

- Buscador siempre arriba; atajo `Ctrl+K` o `Ctrl+F`.
- El árbol de espacios ya no se muestra: todo ocurre en el plano principal de la casa. El buscador, el plano y la vista 3D seleccionan espacios sin abrir subplanos de habitación ni de mueble. El panel izquierdo contiene la paleta de herramientas del plano 2D (seleccionar, crear rectángulo, óvalo o polígono, colocar puertas, dibujar paredes y ajustar la vista).
- El panel derecho se pliega para ganar espacio y recuerda su estado.
- Al elegir un resultado de búsqueda: el panel derecho muestra datos y foto, y el plano principal resalta en dorado el mueble contenedor, sin cambiar de nivel ni entrar a su interior.

### 3.1 Bandeja del sistema y tareas en segundo plano

Al cerrar la ventana con la X no se termina la aplicación: se oculta y sigue en la bandeja del sistema, de modo que la evaluación de alertas y el asistente de Telegram siguen funcionando. La primera vez se muestra un globo que lo avisa.

- El menú de la bandeja ofrece **Abrir** (vuelve a mostrar la ventana, también con doble clic) y **Salir** (detiene el asistente y la evaluación de alertas y cierra la aplicación).
- La barra de estado inferior muestra el estado del asistente (`Asistente: activo`, `sin credenciales`, `con error` o `inactivo`).
- `AlertEvaluationService` evalúa las alertas al iniciar la sesión y luego cada hora (documento 09).
- Si el icono de bandeja no se puede crear, la ventana se cierra normalmente y la app termina, para no quedar oculta sin forma de recuperarla.
- **Al cerrar con la X (T-15.04, 2026-12-11):** `CloseChoiceWindow` pregunta qué hacer: «Dejar en segundo plano» (la ventana pasa a la bandeja, como antes), «Cerrar sesión» (la app se reinicia y abre el inicio de sesión) o «Salir de la aplicación»; «Cancelar» no cierra nada. La cuenta (`AccountPanel`) también tiene «Cerrar sesión».
- **Cierre y reinicio ordenados (T-15.04):** salir, cerrar sesión, cambiar de hogar o aplicar un mantenimiento detienen primero el asistente, las alertas y los respaldos sin bloquear la interfaz y recién después termina el proceso (o arranca la copia nueva). Antes `OnExit` esperaba esos servicios bloqueando el hilo de la interfaz y el proceso podía quedar colgado sin ventana; por eso el reinicio al cambiar de hogar no volvía a abrir la app.
- **Cierre sin congelar la pantalla (T-12.10, 2026-12-11):** al salir, cerrar sesión o reiniciar, las ventanas se ocultan al instante y el usuario sigue usando la PC; el asistente, las alertas y los respaldos se detienen después, a la vez y en segundo plano (`ServiceShutdown`), con un tope de 10 s. Al reiniciar, la copia nueva se lanza enseguida y espera a que termine la anterior. Si el usuario vuelve a abrir la app mientras la anterior termina de cerrarse, no se revive esa ventana: se lanza una copia nueva que la espera. El registro anota cuánto tardó la detención.
- Hasta el 2026-12-09 (`T-5.05` a ADR-024) la app también hospedaba una API HTTP para el móvil en el puerto 5080 y mostraba su estado en la barra; se retiró junto con el cliente móvil.

## 4. Búsqueda

1. El usuario escribe; se espera unos 150 ms sin teclear (debounce) y se consulta `SearchItems`.
2. Se despliega la **lista de coincidencias** bajo el buscador (nombre, categoría, ubicación abreviada, cantidad).
3. Al seleccionar un nombre: datos a la derecha, ruta completa (Casa › Cocina › Alacena › Estante 2) y resaltado en dorado del mueble contenedor en el plano principal de la casa, sin cambiar de nivel ni abrir el interior de los muebles.
4. Filtros rápidos: categoría, espacio, «vence pronto», «stock bajo», «prestados».

## 5. Plano 2D (vista aérea) — prioridad alta

Es la vista principal por ser la más simple y útil.

- **Plano único:** el plano muestra siempre la casa completa desde arriba, con las habitaciones y sus muebles, estantes y cajas anidados. Seleccionar un espacio no cambia de nivel; el detalle y las acciones se muestran en el panel y la tabla inferior. El doble clic solo enfoca y acerca el espacio dentro del plano principal.
- **Dibujo:** cada espacio usa un **rectángulo, un óvalo o un polígono libre** de su color con el nombre; el color y la figura los define el espacio.
- **Edición con el mouse:** arrastrar para mover, tiradores para redimensionar y rotar, imanes a una cuadrícula y a los bordes de los espacios vecinos, zoom con la rueda, desplazamiento con botón central o `Espacio` + arrastre. El clic derecho sobre el plano crea un espacio en ese punto.
- **Artículos:** se arrastran desde el panel o el buscador hacia un espacio del plano (cambia la ubicación), y entre espacios en el propio plano. Dentro de cajas y estantes se muestran como lista o pequeños marcadores.
- **Deshacer y rehacer:** patrón Command (`Ctrl+Z`, `Ctrl+Y`).
- **Escala real** en centímetros; todo se guarda en centímetros y las posiciones y tamaños se respetan tal cual al volver a abrir la aplicación (documento 03).

En `T-7.01` (2026-11-08) el lienzo incorpora una **cuadrícula adaptativa** (paso de 10 a 2000 cm según el zoom, con líneas principales cada cinco pasos), una **barra de escala en centímetros** y el **paneo** con botón central o `Espacio` + arrastre. El zoom con `Ctrl` + rueda, con los botones o con «100 %» va del 10 % al 300 % en pasos proporcionales y se ancla al cursor; el lienzo conserva la escala real del dominio (0,4 px por cm al 100 %). Desde `T-9.09` el paneo se controla con `WASD`; desde la corrección del 2026-11-21 `Q`/`E` giran toda la vista y `F` ajusta todo el plano a la ventana.

En `T-7.02` (2026-11-10) cada subespacio del nivel se dibuja con su **color** y sus **etiquetas**. El color se normaliza; si viene vacío o mal formado se usa el color sugerido para el tipo de espacio. El texto de la etiqueta pasa a claro u oscuro según la luminosidad del fondo y las líneas secundarias (tipo y medidas) se ocultan cuando el rectángulo es pequeño. El encabezado del plano indica de qué espacio son los subespacios y el nombre accesible y el tooltip incluyen tipo y medidas.

En `T-7.03` (2026-11-10) el plano permite **seleccionar** un subespacio (borde resaltado y estado con su posición) y **arrastrarlo** con el mouse. El movimiento se imanta a la cuadrícula visible; con `Alt` se mueve sin imán. Al soltar, las coordenadas se guardan en las unidades del dominio con control de versión; si el espacio cambió mientras tanto, el arrastre se revierte y se avisa. Un clic en el lienzo vacío quita la selección y el doble clic sigue entrando al espacio.

En `T-7.04` (2026-11-10) el espacio seleccionado muestra **cuatro tiradores de esquina y uno de giro**. Al arrastrar una esquina se redimensiona manteniendo fija la esquina opuesta, incluso si el espacio está girado; con `Alt` no se imanta a la cuadrícula y el tamaño mínimo es de 10 cm. El tirador superior gira en pasos de 15° en sentido horario, sin saltos al empezar. Medidas, posición y giro se guardan juntos al soltar, con el mismo control de versión y reversión que el arrastre.

En `T-7.05` (2026-11-10) la **navegación jerárquica** queda completa: un doble clic sobre un subespacio entra en él y reconstruye el plano con sus hijos. Las **migas de pan** muestran la ruta completa desde la casa, marcan el nivel actual como texto no clicable y permiten volver a cualquier ancestro con un clic; si la ruta es larga, se desplazan en horizontal. También se sube un nivel con el botón «Subir», con `Alt` + `←` o con `Retroceso` (salvo mientras se escribe en un cuadro de texto).

En `T-7.06` (2026-11-11) se pueden **mover artículos arrastrándolos** desde la lista «Contenido del espacio» o desde el buscador hasta un subespacio del plano. El resultado del buscador incluye un tirador «⠿» que inicia el arrastre sin seleccionar la fila, de modo que el panel no se cierre antes de soltar. Mientras se arrastra, el espacio compatible (habitación, mueble, estante o caja) se resalta en verde; al soltar se confirma el movimiento, se trasladan todos los lotes activos del artículo y se recargan los datos sin cambiar el nivel que se está viendo. La casa, que solo agrupa la jerarquía, rechaza el arrastre.

En `T-7.07` (2026-11-11) al elegir un **resultado de búsqueda** el plano se sitúa en el nivel que contiene al **contenedor de primer nivel** del artículo y lo resalta con un **borde dorado**. Si el artículo está en una caja o un estante dentro de un mueble, se muestra la habitación y se resalta el mueble completo, sin entrar a su interior. Si está directamente en una habitación, se resalta la habitación en el plano de su padre. El resaltado desaparece al navegar a otro espacio, al borrar la búsqueda o al mover el artículo.

En `T-7.08` (2026-11-11) los cambios de diseño del plano se pueden **deshacer y rehacer** con `Ctrl+Z` y `Ctrl+Y` (o `Ctrl+Mayús+Z`), o con los botones «↶» y «↷». Cada movimiento, redimensionado o giro guardado añade un comando a una pila de hasta 50 pasos; deshacer y rehacer guardan el diseño en la base de datos con el control de versión habitual. La pila se limpia al cambiar de nivel, y los atajos se ignoran mientras se escribe en un cuadro de texto. La misma pila se reutilizará en el editor 3D.

En `T-7.09` (2026-11-12) el plano pierde los **bordes redondeados** y cada espacio se dibuja con la figura elegida: **rectángulo, óvalo o polígono libre**. El formulario de espacio añade la sección «Forma en el plano»: el polígono se dibuja con clics sobre una cuadrícula y sus puntos se guardan normalizados (0 a 1), de modo que la figura conserva la forma al cambiar el tamaño o el zoom. La figura se guarda en las columnas `ShapeKind` y `ShapePoints` del espacio mediante una migración aditiva y viaja en el contrato y en los DTO de la API. Las bases creadas antes de existir la figura conservan sus espacios: si el texto guardado está vacío o no se reconoce, se dibujan como rectángulo.

En `T-7.10` (2026-11-12) los espacios se pueden **unir**: al arrastrar uno, sus bordes se pegan al borde más cercano de los espacios vecinos cuando están a menos de 12 cm; con `Alt` se mueve sin imán. El **clic derecho** sobre el plano abre un menú para crear un rectángulo, un óvalo o un polígono en el punto señalado; la posición sugerida se pega también a los vecinos antes de abrir el formulario. Los espacios anidados no participan del imán.

En `T-7.11` (2026-11-12) la **vista general muestra los espacios dentro de espacios** con su posición relativa, atenuados y con borde discontinuo, sin permitir arrastrarlos desde el nivel superior. Al entrar en un espacio se dibuja el **contorno del espacio padre** con su figura y tamaño reales para ubicar a sus hijos. El plano ya no reordena ni convierte unidades: las posiciones y los tamaños se guardan siempre en centímetros y sobreviven al reinicio. Al acercar o alejar el zoom se conserva la proporción de cada figura. Los lotes agotados se conservan como historial, pero dejan de aparecer en el espacio de origen cuando el artículo se mueve.

En `T-9.07` (2026-11-16) comienza el **rediseño del editor**. El árbol de espacios deja de mostrarse y queda solo como estructura interna: la navegación usa el plano, la vista 3D, las migas y el buscador. La **selección es compartida** entre 2D y 3D: al hacer clic en una caja de la escena se resalta el espacio equivalente del plano y viceversa. Debajo del área central aparece una **tabla plana** con espacio, elemento, tipo, cantidad, ubicación y estado; agrupa los lotes del mismo artículo, lista los subespacios y sirve como destino para arrastrar artículos. Los botones «Editar» y «Eliminar» pasan a la cabecera del plano. La paleta de herramientas llega en `T-9.09` y las paredes y puertas persistentes, en `T-9.11`.

En `T-9.08` (2026-11-17) llegan las **transformaciones jerárquicas**. Un espacio se cambia de contenedor de dos formas: soltándolo sobre otro espacio compatible del plano, que se resalta en verde mientras se arrastra, o con el selector «Mover a» del formulario de edición. Al soltar se elige el espacio más pequeño bajo el puntero; la casa y los destinos incompatibles se rechazan con un aviso explícito y el espacio vuelve a su sitio. La posición del arrastre se traduce a coordenadas relativas al padre nuevo y el servicio la limita al tamaño del contenedor y la separa de sus hermanos; si el destino es pequeño o está ocupado, la casilla «Colocar automáticamente sin invadir otros espacios» del formulario busca el primer hueco libre. Los descendientes acompañan al espacio movido sin cambiar sus posiciones locales. Al girar un espacio con contenido, los hijos y descendientes giran alrededor de su centro y suman el mismo ángulo. El reparentado desde el plano y la rotación con hijos se guardan como un solo paso de `Ctrl+Z`/`Ctrl+Y`, y al recargar el nivel se conserva el historial y se vuelve a seleccionar el espacio movido.

En `T-9.09` (2026-11-18) el plano gana una **paleta de herramientas** en el panel izquierdo con las opciones Seleccionar, Rectángulo, Óvalo y Polígono. Con una herramienta de dibujo activa, un clic en el plano crea el espacio en ese punto y abre el formulario; `V`, `R`, `O` y `P` cambian de herramienta y `F` ajusta la vista. La navegación por teclado suma `WASD` para desplazar el plano (con `Mayús` más rápido); el zoom sigue en la rueda, los botones y «100 %». Desde la corrección del 2026-11-21 `Q`/`E` giran todo el plano en pasos de 15°. Desde la corrección del 2026-11-22 la paleta suma **Puerta** (`Mayús`+`P`). El zoom baja hasta el 10 % y se aplica en pasos proporcionales; al cambiar de nivel se vuelve al inicio del lienzo y el desplazamiento se limita al contenido para no mostrar espacio vacío. El **zoom ya no recorta** las figuras giradas: el origen del lienzo crece con la rotación de los espacios y el tamaño del plano incluye su contorno real, también en el ajuste automático. Crear un espacio ya no cambia de nivel: el plano recarga el nivel que se estaba viendo y el espacio nuevo queda seleccionado si pertenece a él.

## 6. Vista 3D

- Misma información del dominio, dibujada como **cajas de colores** minimalistas (cada espacio es un prisma con sus medidas). Sin texturas ni modelos importados.
- Cámara orbital con mouse; selección por clic; resaltado del resultado de búsqueda y **vuelo de cámara** hasta él.
- Alternar 2D/3D desde la barra superior del área central.
- ~~Los artículos se muestran como marcadores pequeños dentro de su contenedor (opcional, desactivable).~~ Retirado en `T-10.02` (2026-12-10): la escena 3D ya no dibuja marcadores; el total de artículos se sigue viendo al seleccionar un contenedor.
- Rendimiento: geometrías simples compartidas, sin sombras costosas, y solo se dibuja el nivel visible cuando hay muchos espacios.

En `T-9.01` (2026-11-15) se probó `HelixToolkit.Wpf` **3.1.2** (licencia MIT, ensamblados `net8.0-windows7.0`) sobre `net10.0-windows`: restaura, compila y dibuja sin cambios. El botón **3D** de la barra del plano abre `Scene3DWindow`, una ventana modal de prueba que no reemplaza el plano 2D; la alternancia definitiva llega en `T-9.04`. La escena muestra las cajas del nivel actual o, si el espacio no tiene hijos, el espacio seleccionado:

- Cada caja usa las medidas y la posición del dominio en centímetros, con la altura desde `PositionY`, la rotación alrededor del eje Y sobre su centro y el color del espacio; un lado menor que 5 cm se dibuja con ese mínimo para que no desaparezca.
- La cámara se encuadra sola con un campo de visión de 45°, un margen de 1,35 y una distancia calculada con la diagonal del conjunto; «Restablecer vista» vuelve a ese encuadre.
- El clic selecciona una caja con `Viewport3DHelper`; la caja elegida se resalta con `EmissiveMaterial` y el encabezado muestra nombre y medidas.
- La geometría y la cámara viven en `Scene3DSceneBuilder`, `Scene3DCameraPlanner` y `Scene3DVisualBuilder`, fuera de la ventana, para probarlas sin abrir WPF. `Scene3DWindow.xaml` usa recursos dinámicos para poder crear la ventana en las pruebas sin `System.Windows.Application`.

El spike cubrió 251 de 259 líneas de `Scene3D*` (96,9 %) con 27 pruebas y quedó como base para la escena definitiva.

En `T-9.02` (2026-11-15) la escena se construye con el diseño completo de `GetSpaceLayout` (`SpaceLayoutItemDto` con posiciones absolutas), no con los `SpaceDto` del nivel:

- Se dibuja el **piso del espacio actual** como una caja fina de 1 cm (`Id = Guid.Empty`, `IsFloor = true`), con la cara superior en Y = 0. El piso no es seleccionable: un clic en él limpia la selección.
- Los **hijos y descendientes** se dibujan opacos para que las paredes bloqueen la vista correctamente; los contenedores con contenido se abren a la cámara ocultando las caras cercanas. Los espacios de otras ramas se filtran.
- Las coordenadas absolutas se restan respecto del espacio visto, así que la escena empieza en el origen; la rotación se normaliza a [0, 360) y un lado menor que 5 cm se dibuja con ese mínimo.
- `Scene3DViewModel` recibe el layout y el id del espacio visto. La selección ignora el piso.
- `IDialogService.ShowScene3D(layout, viewed_space_id)` y `MainViewModel.OpenScene3DCommand` abren la ventana con el layout del nivel. Si el layout no está disponible, `Scene3DSceneBuilder.BuildFallbackLayout` arma un diseño mínimo con el espacio actual y sus hijos directos.
- `Scene3DSceneBuilder` cubre el 99,2 % de líneas y 93,3 % de ramas; `Scene3DVisualBuilder` y `Scene3DViewModel`, el 100 %. La suite del escritorio queda en **266 pruebas Desktop** y **848** en total (Domain 509 · API 73 · Desktop 266).

En `T-9.03` (2026-11-15) la ventana gana vuelo de cámara, selección compatible con la órbita y resaltado del resultado de búsqueda:

- `Scene3DCameraPlanner.PlanFor(box)` encuadra una caja con su diagonal como extensión y un mínimo de 40 cm, para que una caja pequeña no quede pegada a la cámara. `Interpolate(from, to, progress)` interpola posición, objetivo y vector «arriba» con una curva suave y recorta el progreso a [0, 1].
- `Scene3DViewModel` recibe un `highlight_space_id` opcional y expone `HighlightedId`, `HighlightedBox`, `HasHighlight` y `HighlightText`; `FocusOn(id)` y `ResetCamera()` cambian el encuadre. Un id desconocido o el piso se ignoran.
- `Scene3DVisualBuilder.CreateMaterial` agrega un `EmissiveMaterial` **dorado** al resultado de búsqueda, distinto del blanco de la selección manual; ambos resaltados pueden convivir.
- `Scene3DWindow` vuela 550 ms con `CubicEase` al abrir un resultado con resaltado, al hacer doble clic en una caja o con «Centrar selección». La animación usa `FillBehavior.Stop` y deja la base de la cámara en el encuadre final, así Helix puede orbitar libremente al terminar. «Restablecer vista» vuelve al encuadre general.
- El clic selecciona solo si el mouse se movió ≤ 4 px desde que se presionó, de modo que arrastrar para orbitar no cambia la selección; un clic en el piso la limpia.
- `MainViewModel` propaga el espacio resaltado de la búsqueda a `IDialogService.ShowScene3D(layout, viewed_space_id, highlight_space_id)`; `Scene3DViewModel` lo descarta si no pertenece a la escena o si es el piso.
- Cobertura de `Scene3DCameraPlanner`, `Scene3DVisualBuilder` y `Scene3DViewModel`: 100 %; `Scene3DSceneBuilder` 99,2 % de líneas y 93,3 % de ramas; `Scene3DWindow` 78,1 % de líneas y 57,9 % de ramas. La suite queda en **281 pruebas Desktop** y **863** en total (Domain 509 · API 73 · Desktop 281).

En `T-9.04` (2026-11-16) la escena 3D deja de ser una ventana modal y se alterna con el plano 2D en el área central:

- `Scene3DView` (UserControl) concentra el visor de Helix, la selección, el vuelo y el resaltado; `Scene3DWindow` solo lo hospeda, de modo que la escena se reutiliza sin duplicar lógica.
- La barra del área central tiene botones **2D** y **3D**; el del modo activo se deshabilita. `MainViewModel` expone `IsScene3DMode`/`IsPlan2DMode` y `PlanAreaTitle` («PLANO 2D» o «VISTA 3D»).
- `OpenScene3DCommand` ya no abre un diálogo: arma `Scene3DLayout`, `Scene3DViewedSpaceId`, `Scene3DHighlightSpaceId` y `Scene3DRevision`; `ShowPlan2DCommand` vuelve al plano. Si no hay espacio seleccionado, el comando no hace nada.
- `MainWindow` escucha `Scene3DRevision` y llama a `Scene3DView.Load`. Al navegar con la vista 3D activa, `SelectSpaceByIdInternalAsync` recalcula la escena del nuevo nivel y propaga el resaltado de búsqueda.
- En 3D se ocultan los controles de zoom y deshacer/rehacer; «Ir al padre» y la lista de contenido del espacio siguen disponibles.
- Cobertura: `Scene3DView` 94,9 % de líneas y 81,3 % de ramas, `Scene3DWindow` 100 %, `MainViewModel` 84,1 % con todo el código nuevo cubierto. La suite queda en **291 pruebas Desktop** y **873** en total (Domain 509 · API 73 · Desktop 291).

En `T-9.05` (2026-11-16) la escena 3D muestra los artículos guardados en cada contenedor:

- `GetSpaceItemCountsHandler` (capa de aplicación) cuenta **artículos distintos** con al menos un lote activo y cantidad mayor que cero, agrupados por espacio. Acepta una lista opcional de ids; una lista vacía no consulta nada. Es una consulta interna del escritorio.
- `Scene3DItemMarkerPlanner` distribuye los marcadores en una rejilla centrada sobre la cara superior de cada caja, rotada con el espacio y elevada 1 cm para que no queden ocultos por las paredes. Se dibujan como máximo **9 cubos dorados de 4 cm** por contenedor; el total real aparece al seleccionarlo.
- `Scene3DViewModel` recibe `item_counts`, expone `Markers`, `HasItemMarkers`, `ItemCountFor(id)` y el interruptor `ShowItemMarkers`. Los artículos guardados directamente en el espacio visto se mapean al piso (`Guid.Empty`) y `SelectionText` agrega «· N artículo(s)».
- `Scene3DView` construye los marcadores aparte de las cajas, así la casilla **Artículos** los oculta o muestra sin recargar la escena ni perder la selección.
- `MainViewModel.OpenScene3DCommand` pasa a `AsyncRelayCommand`: carga los conteos al entrar a 3D y al navegar con la vista activa. Si la consulta falla, la escena queda visible sin marcadores. `Scene3DWindow` acepta los conteos como parámetro opcional.
- Cobertura: `Scene3DItemMarkerPlanner`, `Scene3DItemMarker`, `Scene3DVisualBuilder`, `Scene3DViewModel` y `GetSpaceItemCounts` al 100 %; `Scene3DView` 95,5 % de líneas y 82,4 % de ramas. La suite queda en **308 pruebas Desktop** y **893** en total (Domain 512 · API 73 · Desktop 308).
- **Retirado en `T-10.02` (2026-12-10):** a pedido del usuario se quitaron `Scene3DItemMarkerPlanner`, `Scene3DItemMarker`, la casilla **Artículos** y `ShowItemMarkers`/`Markers`. Los datos no cambian: `GetSpaceItemCountsHandler` y `ItemCountFor` siguen alimentando el texto de selección.

En `T-9.10` (2026-11-18) la vista 3D estrena navegación de cámara y un fondo arquitectónico:

- La **órbita usa el botón izquierdo** (`RotateGesture = MouseAction.LeftClick`); como el clic de selección ya exigía ≤ 4 px de movimiento, arrastrar para girar no cambia la selección. Los ejes de coordenadas y el **ViewCube quedan ocultos** (`ShowCoordinateSystem` y `ShowViewCube` en `False`).
- `Scene3DCameraNavigator` concentra el desplazamiento por teclado: `W`/`S` avanzan y retroceden sobre el piso, `A`/`D` se mueven a los lados y `Q`/`E` orbitan la cámara alrededor del objetivo (desde la corrección del 2026-11-21). `Scene3DCameraMotion` convierte las teclas mantenidas en movimiento continuo a 220 cm/s y 80°/s, con `Mayús` como multiplicador y una rampa de arranque y frenada de 0,09 s aplicada por un temporizador de 16 ms; así no depende del autorepeat del sistema y no da saltos. La altura del ojo nunca baja de 10 cm sobre el suelo. El objetivo se mueve con la cámara para conservar el ángulo de visión y los movimientos horizontales ignoran la inclinación.
- `Scene3DView` toma el foco del teclado al entrar en 3D y al hacer clic en el visor. Antes de mover con el teclado copia la cámara real del visor al modelo, así la órbita del mouse y las teclas se combinan sin saltos. La vista ahora escucha los cambios de `Camera` del modelo, de modo que `Q`/`E`, «Restablecer vista» y el centrado también actualizan el `PerspectiveCamera`; al perder el foco o al desactivarse la ventana se sueltan las teclas mantenidas para no dejar la cámara derivando.
- `Scene3DWallPlanner` agrega **dos paredes traseras de referencia** de 4 cm de grosor sobre los bordes lejanos del piso (X/Z mínimos), con la altura del espacio (mínimo 80 cm) y giradas con él. Se dibujan como un único visual agrupado, no son seleccionables, no generan marcadores y no alteran el encuadre ni el piso. Las paredes y puertas editables y persistentes llegan en `T-9.11`.
- La pista inferior resume los controles: botón izquierdo para orbitar, `WASD`, `Q`/`E` para girar, rueda para acercar, clic para seleccionar y doble clic para volar.
- Cobertura: `Scene3DWallPlanner` y `Scene3DViewModel` al 100 %, `Scene3DCameraNavigator` 91,0 % de líneas y 93,3 % de ramas, `Scene3DView` 96,0 % de líneas y 78,4 % de ramas. La suite queda en **400 pruebas Desktop** y **1.000** en total (Domain 527 · API 73 · Desktop 400).

En `T-9.11` (2026-11-18) las paredes y puertas del espacio visto se guardan y se dibujan en 2D y 3D:

- **Dominio:** `SpaceWall` guarda inicio y fin en XZ, grosor, altura y orden; `SpaceDoor` pertenece a una pared y guarda el desplazamiento desde su inicio, el ancho y el alto. `SpaceOpeningRules` comparte las longitudes válidas y la tolerancia de 0,01 cm, y una puerta no puede salir de su pared.
- **Persistencia aditiva:** la migración `20261119014511_AddSpaceOpenings` agrega `space_walls` y `space_doors` (decimales como texto, filtro por hogar y borrado en cascada) sin tocar tablas existentes; son consultas internas del escritorio.
- `SaveSpaceOpeningsCommand` envía el conjunto completo del espacio y `SaveSpaceOpeningsHandler` valida todo antes de reemplazarlo en una sola operación; si algo falla, conserva lo anterior. `GetSpaceOpeningsHandler` lo devuelve ordenado y `GetSpaceLayout` adjunta `Walls` a cada espacio para evitar consultas extra.
- El diálogo **«Paredes y puertas…»** (barra del plano y menú contextual) editaba el espacio actual con filas numéricas. Si no había paredes guardadas proponía el perímetro del rectángulo; permitía agregar, quitar y ajustar paredes y puertas con la validación del dominio. Se eliminó el 2026-11-23.
- **En 2D:** `PlanOpeningsBuilder` dibuja cada pared como tramos macizos y la hoja de cada puerta, con un grosor visible mínimo de 1 px. El lienzo y el origen se amplían para que las paredes con coordenadas negativas no queden recortadas. Cada habitación dibuja dentro de su propio contenedor las paredes y puertas guardadas, de modo que el giro de la habitación las arrastra.
- **En 3D:** `Scene3DWallPlanner.Build(viewed, walls)` sustituye las paredes de referencia: cada puerta abre un hueco y deja un dintel, las puertas superpuestas unen el hueco y las paredes giran con el piso. Desde el 2026-11-23, sin paredes guardadas no se dibuja ningún fondo.
- Cobertura: `SpaceWall`/`SpaceDoor` 100 % y `SpaceOpeningRules` 85,7 %; `SaveSpaceOpenings`, `GetSpaceOpenings` y `SpaceOpeningMapper` 100 %; `PlanOpeningsBuilder` 94,2 %, `SpaceOpeningGeometry` 94,4 % y `Scene3DWallPlanner` 94,3 %. La suite queda en **424 pruebas Desktop** y **1.054** en total (Domain 557 · API 73 · Desktop 424).

En la corrección del 2026-11-21 se estabilizan tres comportamientos del editor:

- **Notificaciones visibles:** el estilo global de `ListViewItem` usaba `GridViewRowPresenter`, pensado para `GridView`, y dejaba sin contenido cualquier `ListView` con plantilla propia. La bandeja define ahora su plantilla con `ContentPresenter`. El título pasa a 16 px, el mensaje a 13 px y las etiquetas a 11 px; cada aviso muestra además el tipo de registro afectado («Artículo», «Lote de stock» o «Préstamo») y el panel de acciones repite el mensaje del aviso seleccionado.
- **Cambio de enfoque con doble clic:** el doble clic en un espacio fuera del foco cambia el enfoque a ese espacio sin restablecer el zoom; si se hace sobre un espacio anidado, el enfoque pasa a la habitación que lo contiene. Los espacios fuera del foco se pueden seleccionar y recibir el doble clic, pero no arrastrar. El estado indica «Doble clic en otro espacio para cambiar de enfoque».
- **Rotación con `Q`/`E`:** en 2D giran toda la vista del plano en pasos de 15° mediante una `LayoutTransform` que conserva el área desplazable; en 3D orbitan la cámara alrededor del objetivo. El zoom queda en la rueda, los botones y «100 %», que también restablece la orientación. En 3D las teclas se atienden aunque el foco esté fuera del visor.
- **Movimiento 3D continuo:** `WASD` y `Q`/`E` se mantienen y avanzan por tiempo (220 cm/s y 80°/s, `Mayús` multiplica) con arranque y frenada suaves; la órbita dejó de depender de pulsaciones sueltas. La vista aplica los cambios de cámara del modelo, que era la causa de que `Q`/`E` no girara. La suite queda en **1.078 pruebas** (Domain 557 · API 73 · Desktop 448).

En la corrección del 2026-11-22 se agrega la herramienta manual de puertas y se corrige la creación de espacios:

- **Crear sin navegar:** al crear un espacio desde el formulario o el menú contextual se recarga el nivel que se estaba viendo; el espacio nuevo se selecciona solo si pertenece a ese nivel. Crear un subespacio tampoco entra en él.
- **Herramienta Puerta (`Mayús`+`P`):** un clic sobre el borde de una habitación hija del nivel, o de la habitación vista cuando tiene paredes, coloca una puerta de 80 cm con 10 cm de margen a las esquinas. Los rectángulos, polígonos y habitaciones giradas se admiten; los óvalos se rechazan.
- **Vista previa:** una línea verde marca el tramo válido y roja los interiores o tramos inválidos; el interior de la habitación afectada se sombrea en rojo mientras la herramienta está activa. El borde apuntado se resalta en verde.
- **Guardado:** si el borde ya tiene una pared se añade el hueco y se conserva su grosor y altura; si no, se crea una pared nueva. El conjunto completo se guarda con `SaveSpaceOpeningsAsync` y el nivel se recarga para mostrar la puerta al instante.
- **Cálculo compartido:** `PlanDoorPlacementCalculator` concentra las conversiones entre píxeles y centímetros, la rotación, el imán al borde y la detección de solapes, para probarlo sin abrir WPF. La suite queda en **1.100 pruebas** (Domain 557 · API 73 · Desktop 470).

En la corrección del 2026-11-23 se quita el editor de paredes, se elimina el perímetro de referencia y se agrega el borrado de puertas:

- **Editor «Paredes…» retirado:** se quitan el botón, el ítem del menú contextual, `OpeningsEditorWindow`, `OpeningsEditorViewModel`, la API del diálogo y `PlanOpeningsBuilder.BuildPerimeter`. Las puertas se colocan y quitan con la herramienta Puerta.
- **Quitar puertas:** con la herramienta activa, apuntar a una puerta existente la resalta en rojo y un clic la elimina; si la pared queda sin puertas también se quita, volviendo al estado previo. `Ctrl+Z`/`Ctrl+Y` deshacen y rehacen el cambio. La pila de deshacer se generalizó con `IPlanHistoryCommand` y `PlanOpeningsCommand` guarda el conjunto completo antes y después.
- **Puertas visibles en todo el nivel:** `Scene3DWallPlanner.BuildForScene` dibuja paredes y hojas de puerta de todas las habitaciones del nivel, incluidas las hijas y el espacio visto, con desplazamiento absoluto y rotación propia. La hoja sobresale de la caja maciza de la habitación para que se distinga.
- **Sin perímetro:** ya no se dibujan las dos paredes grises de referencia; sin paredes guardadas la escena no agrega ninguna pared.
- Cobertura: `PlanDoorPlacementCalculator` 97,3 % de líneas y 91,0 % de ramas, `PlanOpeningsBuilder` 95,0 %/90,0 %, `Scene3DWallPlanner` 96,6 %/90,9 %, `PlanOpeningsCommand` 100 % y `PlanLayoutHistory` 100 %. La suite queda en **1.102 pruebas** (Domain 557 · API 73 · Desktop 472).

En la corrección del 2026-11-25 la vista 3D oculta sola las paredes cercanas para dejar ver el interior, como en los juegos de construcción:

- **Corte según la cámara:** `Scene3DWallCulling.ShouldHide` compara la posición real de la cámara con la normal exterior de cada tramo. Si la cámara está del lado exterior, el tramo se oculta; en una habitación rectangular desaparecen las una o dos paredes cercanas y quedan las del fondo. Al orbitar, mover con `WASD` o volar a una caja, `Scene3DView` escucha `HelixViewport3D.CameraChanged` y recalcula el corte.
- **Piso y techo:** el piso sigue siendo una caja fina siempre visible y no seleccionable; la escena no genera techo, así que el interior nunca queda tapado por arriba.
- **Encuadre:** el encuadre general y «Restablecer vista» incluyen piso, muebles y paredes; una habitación pequeña con paredes altas ya no queda recortada por arriba y el conjunto aparece centrado.
- **Datos de la pared:** `Scene3DWallPlanner.BuildDetailed`/`BuildForSceneDetailed` conservan además del `Scene3DBox` el espacio y la normal exterior; `Build`/`BuildForScene` mantienen su firma y devuelven solo las cajas. `Scene3DViewModel` expone `WallDetails` y conserva `Walls`.
- **Sin reconstruir la escena:** cada tramo guarda su material; ocultarlo lo deja en `null` y mostrarlo lo restaura. Una pared sin normal exterior definida (por ejemplo, una que pasa por el centro) queda siempre visible.
- Cobertura: `Scene3DWallCulling` 100 %; 10 pruebas 3D nuevas. La suite queda en **1.112 pruebas** (Domain 557 · API 73 · Desktop 482).

En la corrección del 2026-11-27 se agrega la herramienta Paredes y el corte 3D se generaliza a todas las figuras:

- **Herramienta Paredes (`M`):** el primer clic fija el inicio y el segundo crea una pared recta en el espacio que se está viendo. Mientras se dibuja, una línea de vista previa verde (roja si no es válida) muestra la longitud y el ángulo en sentido antihorario desde la derecha, y un punto marca el inicio. `Esc` descarta el inicio pendiente.
- **Unión automática:** los dos clics se imantan a los extremos de las paredes existentes (con prioridad sobre el cuerpo) o se proyectan sobre su tramo. La pared se guarda con 8 cm de grosor y 250 cm de altura, se recarga el nivel y `Ctrl+Z`/`Ctrl+Y` la quitan y reponen.
- **Cálculo aislado:** `PlanWallPlacementCalculator` concentra la conversión entre píxeles y centímetros, el imán, las medidas y la vista previa, de modo que la herramienta se prueba sin abrir WPF.
- **Corte en cualquier figura:** `Scene3DWallPlanner` decide el exterior tomando dos muestras a cada lado del tramo y comprobando cuál queda fuera con `SpaceShapeGeometry.IsInside`. Así el corte oculta la pared cercana en rectángulos, óvalos y polígonos, incluso cóncavos, sin depender del centro del piso. Una pared interior, o sin exterior claro, queda siempre visible.
- **Geometría compartida:** `SpaceShapeGeometry` centraliza la prueba de interior y también la usa `PlanDoorPlacementCalculator`.
- Cobertura: `PlanWallPlacementCalculator` y `SpaceShapeGeometry` por encima del 80 %; pruebas nuevas de herramienta, snap, medidas, guardado en rectángulo, óvalo y polígono, y corte en óvalo/polígono. La suite queda en **1.133 pruebas** (Domain 557 · API 73 · Desktop 503).

En la corrección del 2026-11-30 el dibujo de paredes se vuelve encadenado y la creación de espacios se hace con el mouse:

- **Paredes encadenadas:** al crear una pared que no se une a otra, el extremo final queda fijado como nuevo inicio y el dibujo continúa desde ahí sin volver a hacer el primer clic. El imán a un extremo existente cierra la cadena; `Esc` o cambiar a la herramienta Seleccionar descarta el inicio pendiente y la vista previa.
- **Dirección pegajosa:** mientras se dibuja, la pared sigue una línea recta aunque el puntero se mueva un poco. Solo cambia de dirección cuando se aparta al menos dos cuadrículas de la línea, o cuando el imán la conecta con el extremo o el cuerpo de otra pared, que tiene prioridad. Al pasar el puntero detrás del inicio la pared invierte el sentido.
- **Espacios con el mouse:** con Rectángulo u Óvalo se marca una esquina con el primer clic y se define el tamaño arrastrando y soltando, o moviendo el mouse y haciendo un segundo clic en la esquina opuesta. Al terminar se abre el formulario con la posición, el ancho, la profundidad y el nombre de la habitación. Una vista previa muestra la figura y las medidas en centímetros, en verde si es válida y en rojo si es demasiado pequeña.
- **Espacios poligonales:** con Polígono se agregan vértices con clics; el doble clic o un clic sobre el primer vértice cierra la figura y abre el formulario con los puntos normalizados. `Esc` o cambiar de herramienta descarta el borrador en cualquier momento.
- **Contorno cerrado = habitación:** si la cadena de paredes vuelve al punto inicial, se pide el nombre y la forma, se crea una habitación hija con esa figura y las paredes del contorno se trasladan de la habitación padre a la nueva. El contorno puede ser de tres o más lados y se guarda como polígono.
- **Interior visible en 3D:** los contenedores con contenido se dibujan como caras separadas; las paredes cercanas de las habitaciones se ocultan y no se dibuja techo. El piso principal tiene un color propio, y los pisos interiores se separan ligeramente para evitar superficies coplanares. Los muebles contenedores conservan sus paredes semitransparentes; los offsets entre niveles evitan el parpadeo al tocar otras superficies. Las puertas quedan visibles desde ambos lados y la cara de referencia de la habitación no se dibuja detrás de la hoja.
- **Edición 3D:** al seleccionar un mueble, el panel derecho muestra ancho, profundidad y altura en milímetros, escala proporcional, distancia al suelo, giro Y y bloqueo de posición. Se puede mover en X/Z arrastrando el mueble; las paredes detienen el movimiento, permiten deslizar y atraen el mueble al quedar cerca. El arrastre con `Mayús`, la flecha vertical y la distancia al suelo permiten subir o bajar sin atravesar el piso; estos controles manuales pueden atravesar paredes. El candado bloquea todos los cambios de posición, pero no el tamaño ni el giro. Ya no hay tiradores de redimensionamiento en la escena. El mouse queda reservado para seleccionar y mover; `WASD`, `Q`/`E` y la rueda siguen navegando la cámara. Los cambios de posición, tamaño y giro se guardan en centímetros y se recarga el nivel.
- **Validación:** compilación con advertencias tratadas como errores.
- Cobertura: pruebas nuevas de encadenado, cancelación, umbral de dos cuadrículas, cierre de habitación, borrador de rectángulo y polígono, y caras ocultas de una habitación en la vista 3D. La suite queda en **1.144 pruebas** (Domain 557 · API 73 · Desktop 514).

En la corrección del 2026-12-01 se estabiliza la vista 3D y se limpia el dibujo de las puertas:

- **Sin parpadeo por caras coplanares:** además de los pisos interiores, las caras laterales de las habitaciones se separan 0,1 cm de su borde lógico, de modo que dos habitaciones contiguas (o una habitación y el piso del nivel) no comparten plano. Los tramos de pared se hunden 0,5 cm en el piso, el dintel se solapa con la hoja y la hoja sobresale 0,5 cm del hueco. La cámara usa planos de recorte de 10 y 50.000 cm (antes 5 y 100.000), lo que reparte mejor la precisión del búfer de profundidad.
- **Muebles dentro de otros o superpuestos (T-12.06):** cada caja se separa de su borde lógico 0,1 cm más 0,5 cm por nivel de anidamiento, y su cara superior baja 0,5 cm por nivel (más que el desfase máximo entre hermanos, para que un hijo nunca quede fuera de su padre); así un mueble apoyado contra la pared o el borde superior de su contenedor queda siempre por dentro. Dos hermanos con las mismas medidas y posición reciben un desfase determinista (0 a 0,32 cm según el último byte de su `Guid`) para que nunca compartan plano. La separación se limita a un cuarto del lado y no cambia medidas, selección ni colisiones. Además, WPF no ordena las transparencias: los muebles contenedores translúcidos (35 %) se mueven al final del árbol visual y de adentro hacia afuera (`Scene3DVisualBuilder.OrderTranslucentForDrawing`), de modo que su contenido, los marcadores y las paredes se dibujan antes y no desaparecen ni titilan detrás del vidrio al girar la cámara.
- **Corte una vez por encuadre:** `ApplyCamera` asigna posición, dirección y vector arriba con una marca interna; `CameraChanged` ignora esos eventos intermedios y el corte de paredes y caras se recalcula una sola vez, al final. Los cambios externos de cámara (rueda, animaciones) siguen actualizando el corte.
- **Puertas en el borde de una habitación:** si una pared coincide con el borde de su habitación y contiene puertas, no se dibujan sus tramos macizos ni el dintel gris: solo queda la hoja, que se ve desde ambos lados. La cara de habitación que quedaría detrás también se omite. Las paredes interiores conservan sus tramos y su dintel.
- **Validación:** 535 pruebas de escritorio y 1.165 en total (Domain 557 · API 73 · Desktop 535); compilación con advertencias tratadas como errores.

En la corrección del 2026-12-01 se incorpora la herramienta **Abertura**:

- Dos clics sobre una misma pared persistida definen los extremos del hueco; los puntos se ajustan a la pared y no se acepta el interior de la habitación ni el espacio sin pared. La altura es de 210 cm (limitada a la altura de la pared), y el dintel se conserva.
- El hueco se distingue de una puerta mediante `IsOpening`: en el plano 2D se omite la hoja y se interrumpe el muro; en 3D se conservan los tramos laterales y el dintel con las proporciones reales. La habitación, sus medidas, forma, posición y color no cambian.
- `Ctrl+Z` y `Ctrl+Y` deshacen y rehacen la abertura junto con el historial de paredes y puertas. La migración aditiva `AddWallOpenings` incorpora el indicador sin modificar los registros de puertas existentes.

En la corrección del 2026-12-01 las paredes guardadas se pueden seleccionar, editar y eliminar:

- Al seleccionar un tramo aparecen controles en sus extremos; al arrastrarlos se actualiza la pared con el mismo ajuste a otros tramos. `Supr` elimina la pared seleccionada con el historial habitual. Editar o eliminar conserva las puertas y aberturas restantes del conjunto.
- El color de las paredes se toma de la habitación a la que pertenecen. En 3D, los pisos y habitaciones conservan su forma rectangular, ovalada o poligonal y las paredes siguen ese color, en vez de mostrar un contorno rectangular genérico.
- La creación encadenada y el cierre del perímetro para crear una habitación siguen funcionando.
- Validación: 547 pruebas de escritorio pasan.

En la corrección del 2026-12-01:

- Seleccionar un espacio en 3D no inicia una transformación ni mueve la cámara. El arrastre de muebles captura el puntero solo al superar el umbral de movimiento.
- Las aberturas se reflejan en paredes coincidentes de habitaciones contiguas al construir la escena 3D, para que el hueco se vea desde ambos lados sin duplicar datos guardados.
- Las paredes 2D y 3D usan el color de relleno elegido para cada habitación. Los bordes blancos del plano 2D se interrumpen en puertas y aberturas, también en el borde de una habitación contigua que comparte el hueco; el resaltado de selección conserva prioridad.
- Seleccionar un espacio en el plano 2D no inicia el arrastre ni reinicia el desplazamiento actual: el puntero debe desplazarse al menos 8 px. El paneo del lienzo no cambia las posiciones guardadas de los espacios.
- La órbita 3D con Q/E conserva la distancia y el campo de visión actuales de la cámara.

En la corrección del 2026-12-04 la búsqueda y la navegación quedan en el plano principal:

- **Plano único:** la vista 2D y la 3D muestran siempre la casa completa, con todas las habitaciones y los muebles anidados. Ya no hay subplanos de habitación ni de mueble: seleccionar, crear, editar o eliminar un espacio recarga el plano principal sin cambiar de nivel.
- **Búsqueda:** al elegir un resultado, el panel derecho muestra el artículo y el plano principal resalta en dorado el mueble contenedor (o la habitación si el artículo está directamente en ella). Un artículo guardado en una caja dentro de un estante dentro de una alacena resalta la alacena completa, sin abrir su interior, tanto en 2D como en 3D.
- **Navegación:** se retiraron las migas de pan, el botón «Subir», los atajos `Alt` + `←` / `Retroceso` y la navegación del árbol oculto. El doble clic solo enfoca y acerca el espacio dentro del plano principal; el menú contextual permite crear subespacios, agregar artículos, editar y eliminar sin cambiar de plano.
- **Color:** el borde del resultado de búsqueda es dorado en ambos temas y conserva 3 px de grosor también en los muebles anidados.
- **Validación:** 569 pruebas de escritorio y 1.200 en total (Domain 558 · API 73 · Desktop 569); compilación con advertencias tratadas como errores.

En `T-9.06` (2026-12-04) se mide y optimiza la escena con más de 300 cajas:

- **Pruebas de escala:** `Scene3DPerformanceTests` arma una casa con 20 habitaciones, 300 muebles y 20 estantes (341 cajas más el piso) y mide por separado la geometría, el ViewModel con 300 marcadores y la carga completa de `Scene3DView`. Los presupuestos de la prueba son 1,5 s, 0,5 s y 2 s; en la PC de referencia la geometría tarda unos 23 ms y la carga unos 48 ms.
- **Refresco incremental:** al cambiar la selección solo se reconstruye el material de las cajas cuyo estado cambió, no el de las 300. Al cargar la escena tampoco se duplican los materiales. Así el clic, la selección y el arrastre siguen fluidos con cientos de cajas.
- **Validación:** 572 pruebas de escritorio (569 + 3 de rendimiento) y 1.203 en total; compilación con advertencias tratadas como errores.

## 7. Editor 3D

La selección de un mueble en la vista 3D habilita el inspector lateral: las tres dimensiones se editan en milímetros y, por defecto, mantienen las proporciones. Junto a esos controles se muestra el mismo detalle del plano, con nombre, tipo, descripción, dimensiones, subespacios, lotes y acciones para editar, crear subespacios, agregar artículos o eliminar. Así se puede administrar el contenido del mueble sin perder la selección 3D. El giro permitido es alrededor del eje Y. El candado bloquea cualquier cambio de posición, sin impedir la escala o el giro. La selección permanece activa después de guardar y recargar los cambios.

El arrastre sobre el suelo modifica X/Z, se detiene ante las paredes, desliza a lo largo de ellas y se imanta al suelo y a las paredes próximas. La flecha superior, `Mayús` + arrastre y el campo de distancia al suelo mueven el mueble en Y sin volver a pegarlo al suelo durante movimientos pequeños; estos controles permiten atravesar paredes, pero nunca dejan que el objeto quede bajo el suelo. Las dimensiones, la posición y el giro se persisten al confirmar y al recargar la escena. `Ctrl+Z` y `Ctrl+Y`, y los botones de deshacer/rehacer, comparten el historial entre los cambios del plano 2D y del editor 3D. Al abrir la vista 3D se vuelve a leer el diseño guardado, para que la escena y su historial partan de los últimos cambios hechos en 2D (`T-9.12`).

**Historial unificado (`T-10.05`, 2026-12-10).** Hay una sola pila de deshacer/rehacer (`PlanLayoutHistory`, 50 pasos) para el plano 2D, el editor 3D, las paredes, las puertas y las aberturas. Cada paso guarda una descripción (`IPlanHistoryCommand.Description`): los botones la muestran en su descripción emergente («Deshacer: «Alacena» editado en 3D (Ctrl+Z)», también con el botón desactivado) y, al deshacer o rehacer, la barra de estado dice «Deshecho: …» o «Rehecho: …». El historial sobrevive a pasar entre 2D y 3D y a recargar el mismo nivel (duplicar o crear un sub mueble en 3D, editar con el formulario, crear un artículo); se vacía al abrir otro nivel y al eliminar un espacio, porque sus pasos podrían apuntar a lo borrado. Eliminar un espacio sigue sin poder deshacerse.

Las paredes interiores sin un lado exterior definido también se recortan desde el lado de la cámara. La cara de habitación que quedaría detrás de una puerta se omite.

En `T-10.02` (2026-12-10) el editor 3D gana manipuladores y un corte de paredes más claro:

- **Corte de paredes:** una pared se oculta si la cámara está de su lado exterior o si se interpone entre la cámara y el punto que se mira (`Scene3DWallCulling.FindFocus` y `BlocksView`). Las puertas, dinteles y aberturas comparten el tramo de su pared (`SpanStart`/`SpanEnd`) y desaparecen con ella; antes las puertas y aberturas quedaban siempre visibles. En lugar de la pared oculta se dibuja un zócalo de 12 cm, así el límite de la habitación se sigue entendiendo, y las paredes del fondo quedan enteras.
- **Selección en dos pasos:** el primer clic elige el mueble principal; un segundo clic sobre un sub mueble que esté dentro elige ese sub mueble, y desde un sub mueble un clic en otro hermano lo elige directamente (`Scene3DSelectionResolver`).
- **Asas de tamaño:** el mueble seleccionado muestra cuatro puntos blancos pequeños (tamaño constante en pantalla) en los vértices de la cara que mira a la cámara. Al arrastrar uno se elige el eje cuya proyección en pantalla está más alineada con el movimiento y solo cambia esa medida, con la cara opuesta fija y sin bajar del piso; con «Mantener proporciones» escalan las tres (`Scene3DResizeCalculator`). El cambio se guarda al soltar y entra al historial.
- **Campos numéricos:** ancho, profundidad, altura, distancia al suelo y giro solo aceptan dígitos (también al pegar, máximo 6). El valor se aplica con `Enter` o al salir del campo y `Esc` lo descarta; antes el guardado ocurría antes de actualizar el enlace y el valor volvía al anterior.
- **Menú contextual 3D:** clic derecho sobre un mueble o sub mueble ofrece Agregar artículo, Crear sub espacio, Editar, Duplicar… y Eliminar. Duplicar pide un nombre nuevo, copia los sub muebles, paredes y aberturas pero no los artículos, y coloca la copia junto al original donde haya lugar (`DuplicateSpaceHandler`). El plano 2D suma «Duplicar espacio…» en su menú.

Ajustes del 2026-12-10 (corrección sobre `T-10.02`):

- **3D:** las asas de tamaño miden unos 6 px (máximo 4 cm) y se meten un 35 % dentro del mueble, así apenas sobresalen del vértice. La ayuda bajo el visor se muestra al entrar y se quita con el primer clic, giro de rueda o tecla de cámara.
- **2D, sub espacios en dos clics:** un sub espacio (hijo de un mueble, no de una habitación) se dibuja al 40 % de opacidad y deja pasar el clic a su mueble hasta que ese mueble, o uno de sus sub espacios, está seleccionado (`PlanSpaceViewModel.IsPickable`). El primer clic toma y arrastra el mueble completo; el segundo, el sub espacio bajo el puntero.
- **2D, navegación con zoom:** el lienzo tiene alrededor un margen de media ventana (`PlanViewportCalculator.CalculatePanMargin`), así cualquier punto se puede llevar al centro y el plano ya no queda pegado a una esquina. Los botones de zoom y el enfoque mantienen fijo el centro de la ventana (la rueda con `Ctrl` sigue anclada al cursor) e «inicio» centra el contenido.
- **2D, herramienta Paredes** (`PlanWallSnapCalculator`, al estilo de Sweet Home 3D o Floorplanner): el inicio libre se redondea al paso de longitud; el final se une a extremos cercanos o, si no, ajusta el ángulo en pasos de 15° (0° y 90° exactos), redondea la longitud a una décima de la cuadrícula (1 a 10 cm), se detiene donde cruza otra pared y, si es horizontal o vertical, se alinea con las esquinas de las demás paredes (extremos libres o giros de 30° o más; los tramos de una pared curva no cuentan). Mantener `Alt` traza libre. Reemplaza la dirección «pegajosa» de dos cuadrículas.
- **2D, búsqueda:** además del borde, el mueble que contiene el artículo buscado se rellena en dorado (`PlanSearchBrush` al 45 %), como en 3D. Si el artículo está en un sub mueble se resalta el mueble principal.


## 8. Pantallas y diálogos

| Pantalla | Contenido |
|---|---|
| Inicio de sesión y registro | Usuario, contraseña, crear hogar o cuenta |
| Principal | Barra superior, paneles y vista central |
| Formulario de artículo | Campos base más los de la categoría, lotes, foto, stock mínimo, alertas |
| Formulario de espacio | Tipo, nombre, medidas, color, forma del plano y foto |
| Préstamos | «Lo que presté», nuevo préstamo, devolución |
| Notificaciones | Bandeja con leer, posponer y descartar |
| Categorías | Crear y definir campos |
| Ajustes | Tema, idioma y unidad por defecto; asistente de Telegram (credenciales, modelo, prueba, activación y lista blanca); días de aviso y ruta de datos (pendientes). Los respaldos están en «Seguridad y respaldo» (sección 8.3) |
| Historial | Movimientos de un artículo |

En `T-4.03` se implementaron `LoginWindow`, `RegisterWindow` y `ChangePasswordWindow`, junto con `SessionService`. El inicio de sesión es obligatorio al arrancar y el botón «Cuenta» de la barra superior abre el cambio de contraseña.

En `T-4.05` el botón de ajustes (⚙) abre `PreferencesWindow`, donde se eligen tema, idioma (por ahora `es`) y unidad por defecto. El tema también se puede cambiar desde el botón de la barra superior; ambos caminos guardan la preferencia de la cuenta y la aplican al volver a iniciar sesión.

En `T-8.02` el botón «Préstamos» de la barra superior abre `LoansWindow` («Lo que presté»). La ventana lista los préstamos con estado vigente, vencido o devuelto y filtros por estado; permite prestar un lote indicando contacto, cantidad, fecha prevista y notas; crear contactos en línea; y devolver el préstamo seleccionado eligiendo el espacio destino. Al cerrar, si hubo cambios, la pantalla principal refresca el árbol y el stock. Las consultas de apoyo `ListContacts` y `ListLendableLots` viven en la capa de aplicación.

En `T-8.07` la barra superior incorpora una campana con el contador de avisos sin leer, que abre `NotificationsWindow`. La ventana lista los avisos ordenados por severidad y fecha con etiquetas de tipo y estado; permite marcar uno como leído, marcar todos, posponerlo 1, 3 o 7 días y descartarlo. El contador se actualiza al iniciar la app, al pulsar «Actualizar» y al cerrar la ventana. Al cerrar, si hubo cambios, la pantalla principal refresca el contador.

En `T-14.06` la sección «Asistente» de Ajustes permite cargar, reemplazar y borrar el token del bot y la clave de Gemini (siempre enmascarados), elegir el modelo, probar la conexión con Telegram y Gemini, activar o desactivar el asistente, habilitar grupos y administrar la lista blanca con códigos de vinculación de 6 dígitos y revocación por chat. Los secretos se guardan con DPAPI y nunca se escriben en los registros.

### 8.1 Sistema visual (T-12.06)

Todos los controles salen de `Themes/BaseStyles.xaml` y los colores de `Themes/Dark.xaml` y `Themes/Light.xaml`, que definen exactamente las mismas claves (lo verifica `ThemedWindowsSmokeTests`). No se usan colores fijos en las vistas: siempre `DynamicResource` del tema.

| Elemento | Regla |
|---|---|
| Tipografía | `AppFontFamily` (Segoe UI Variable Text) y `AppDisplayFontFamily` para títulos; `PageTitle` (22 px) en la cabecera de cada ventana, `SectionTitle` (11 px) para rótulos de campos y secciones |
| Forma | Radio `ControlCornerRadius` (8 px) en controles y `PanelCornerRadius` (12 px) en paneles; alto mínimo `ControlMinHeight` (34 px) |
| Botones | Una sola plantilla (`BaseButton`) con capa de estado para hover y presionado, anillo de foco de teclado y opacidad 0,42 deshabilitado. Variantes: `PrimaryButton` (acción principal, una por grupo), `BaseButton`/`SecondaryButton`/`EditButton` (secundarias), `GhostButton` e `IconButton` (barras de herramientas), `DangerButton` (destructiva en contexto, tono suave) y `DangerSolidButton` (confirmación final) |
| Campos | `TextBox`, `PasswordBox`, `ComboBox`, `CheckBox` y `Slider` con plantillas propias: borde que se intensifica al pasar el mouse y se vuelve acento con el foco |
| Colores | Acento reservado para la acción principal, la selección y el foco. En el tema oscuro el texto sobre el acento es oscuro (`AccentTextBrush`) para mantener contraste. Estados semánticos con versión suave: `DangerSoftBrush`, `SuccessSoftBrush`, `WarningSoftBrush` |
| Marca | Logotipo vectorial `AppLogoImage` (casa con caja de inventario) en la carga, el inicio de sesión y la barra superior; icono `Assets/AppIcon.ico` en el ejecutable, las ventanas principales y la bandeja. Los tamaños de 16 a 128 px van en mapa de bits de 32 bits y solo el de 256 px en PNG: con PNG en todos los tamaños, Windows mostraba el icono genérico en la barra de tareas |
| Iconos | Iconos de línea propios en `BaseStyles.xaml` (`Icon…Geometry`: campana, actualizar, sol, luna, engranaje, cuenta, préstamo, ubicación, lupa), dibujados con el estilo `IconGlyph` (18 px, trazo 1,7) dentro de un `IconButton` de 34 px. Toman el color del botón y cambian con el tema. No se usan emojis como iconos |
| Barra superior | Acciones de creación con texto (`＋ Artículo`, `＋ Espacio`, `Préstamos`), separador `ToolbarSeparator` y acciones de la app solo con icono y descripción emergente: notificaciones (con contador), actualizar, tema (sol o luna según `IsDarkTheme`), configuración y cuenta |
| Campos de texto | La plantilla no repite el relleno en `PART_ContentHost`: WPF ya lo aplica por dentro, y duplicarlo desplazaba el texto y lo recortaba en altura (lo cubre `TextBox_AppliesItsPaddingOnce_AndKeepsTheTextVisible`) |
| Panel de detalle | Artículo: cabecera con foto pequeña, nombre y píldoras de categoría y estado, ubicación con icono, cifras de stock en tarjetas y, debajo, tarjetas `DetailSection` con título `DetailSectionTitle` para movimientos, lotes y vencimientos, traslado y «Más información» (etiqueta / valor). Espacio: la misma estructura, con el tipo en una píldora y los lotes en su tarjeta. Cada fila de lote (en el artículo y en el espacio) tiene «−1» (`RowIconButton`) para quitar una unidad y una papelera (`RowDangerIconButton`, `IconTrashGeometry`) para eliminar el lote completo con confirmación (`T-3.11`). Eliminar un artículo con stock pide confirmación indicando cuántos lotes y unidades se borrarán con él |
| Paleta de herramientas | Cada herramienta muestra su icono (`Tool…Geometry`: cursor, rectángulo, óvalo, polígono, ladrillos para Paredes, el símbolo de puerta de los planos y un hueco entre muros para Abertura) sobre su nombre; la activa toma el acento. Al pasar el cursor, una descripción a la derecha dice qué hace, cómo se usa y su atajo. Las herramientas de forma van arriba y las de estructura (Paredes, Puerta, Abertura) bajo el rótulo «Estructura»; «Encuadrar» (`F`) cierra la lista. La paleta entra completa sin desplazamiento con la ventana en su alto mínimo. No hay texto de ayuda fijo debajo: solo aparece un recuadro de advertencia cuando el dibujo tiene un problema real («demasiado pequeño»), con `PlanToolWarning`. Deshacer, rehacer y girar usan los mismos iconos de línea |
| Tabla de contenido | Columnas redimensionables arrastrando el divisor del encabezado (`PART_HeaderGripper`, mínimo 48 px); doble clic en el encabezado o el divisor ajusta la columna al texto más largo de las filas cargadas (`GridViewColumnFit`). Filas con franjas alternas, marca de selección y texto recortado con «…» (`TableRowStyle`, `TableCellText`). |

La pantalla de carga es una tarjeta sin marco con sombra, logotipo y barra de progreso indeterminada animada. El inicio de sesión tiene dos columnas: presentación de la app con el degradado de marca a la izquierda y formulario a la derecha, con mensajes de estado y error en tarjetas suaves. Registro, cambio de contraseña, confirmación, préstamos, notificaciones y ajustes usan el mismo encabezado `PageTitle`.

### 8.2 Paneles desplegables y navegación entre niveles (T-12.07)

Préstamos, notificaciones, configuración y cuenta se abren como paneles que bajan desde la barra superior, a la derecha, sobre el plano y la tabla. Antes cada uno abría su propia ventana. Ya no hace falta salir de la pantalla principal.

| Elemento | Regla |
|---|---|
| Contenedor | `MainWindow` implementa `IPanelHost` (`Services/PanelHost.cs`): un solo panel abierto a la vez (`PanelDrawer`), con encabezado de icono, título y cerrar, y entrada con fundido y deslizamiento. Se cierra con `Esc`, con un clic fuera o con un segundo clic en el botón que lo abrió (los comandos usan `allow_concurrent_executions`). Con el panel abierto, los atajos del plano no reciben las teclas escritas dentro del panel |
| Servicio | `IDialogService` suma `Show…PanelAsync`. Por defecto delegan en las ventanas de siempre, que se conservan para los servicios sin contenedor (pruebas, otras ventanas) |
| Préstamos | `LoansPanel` a todo lo alto (560 px). Filtros en píldoras (`FilterChip`) con contadores: Todos, Vigentes, Vencidos (en rojo si hay) y Devueltos. «Prestar un artículo» despliega el formulario en el lugar, con la disponibilidad del lote, un contacto nuevo sin salir del formulario y atajos de fecha (1 semana, 2 semanas, 1 mes). Las tarjetas van ordenadas por urgencia: primero los vencidos, después los vigentes por fecha y al final los devueltos. Cada tarjeta lleva una franja de estado y un plazo en palabras («Vence en 3 días», «Vence hoy», «Vencido hace 2 días»), en ámbar si vence hoy o mañana y en rojo si ya venció. «Devolver» abre abajo la confirmación con el espacio de origen ya elegido. El botón «Préstamos» de la barra muestra cuántos siguen prestados, en rojo si alguno venció |
| Notificaciones | `NotificationsPanel` (440 px): tarjetas con franja de severidad y la marca «Nuevo»; la tarjeta elegida despliega Marcar leída, Descartar y Posponer. «Marcar todas como leídas» y un estado vacío «Todo al día» |
| Configuración | `PreferencesPanel` (480 px): el mismo contenido de `PreferencesWindow`, con Guardar y Cancelar |
| Cuenta | `AccountPanel` (360 px): avatar con iniciales, nombre, usuario y hogar, y cambio de contraseña en el mismo panel |
| Subir de nivel | Flecha hacia arriba (`IconArrowUpGeometry`, `IconButton` de 22 px) en el encabezado de la tabla de contenido, sin cambiar su alto. Sube al espacio padre de lo que muestra la tabla, tanto en 2D como en 3D. La descripción emergente nombra el destino («Subir a «Cocina»») y la flecha se desactiva en el nivel más alto |
| Clic en sub muebles | En el plano 2D, el primer clic sobre un sub mueble elige siempre el mueble principal y muestra su información al instante; cada clic siguiente baja un nivel y, desde un sub mueble, un clic en un hermano lo elige directamente. Es la misma regla que en 3D (`ResolvePlanClickTarget`, `Scene3DSelectionResolver`): las habitaciones no cuentan como nivel y vale también con una habitación enfocada. Corrección del 2026-12-10: con la habitación enfocada (doble clic) el sub mueble se elegía de entrada sin mostrar el mueble, y un clic sin arrastre que se soltaba fuera del elemento no cargaba la información |
| Barra superior (T-12.08) | Orden por uso, como en la mayoría de las apps: primero las funciones principales con icono y texto («Artículos» y «Préstamos»), después las herramientas de la vista (Actualizar, tema), el grupo de administración que solo ven los administradores (Auditoría y Seguridad y respaldo, `CanManageSecurity`) y al final lo personal: Configuración, Notificaciones y la cuenta en el extremo derecho. Se quitaron «+ Artículo» y «+ Espacio»: se crean desde el plano, la paleta y el detalle (siguen `Ctrl+N` y `Ctrl+Mayús+N`) |
| Artículos (T-12.08) | `ItemsPanel` a todo lo alto (560 px) con `ItemsBrowserViewModel` y el caso de uso `ListItemsHandler`: todos los artículos del hogar en tarjetas (icono `IconBoxGeometry`, nombre, lugar, categoría, cantidad con unidad y una etiqueta de estado en ámbar o en rojo si está vencido o sin stock). Filtro de texto (nombre, categoría o lugar), selector de categoría y píldoras con contadores: Todos, Por vencer (incluye vencidos, ordenados por fecha), Stock bajo (hay stock y no supera el mínimo) y Sin stock. «Limpiar filtros» vuelve a todos. Un clic (o `Enter`) cierra el panel y ubica el artículo en el plano igual que la búsqueda |
| Auditoría (T-12.08) | Botón propio en la barra (`IconAuditGeometry`, solo administradores) que abre `AuditPanel` (600 px): filtros compactos (desde, hasta, tipo, usuario y texto) y cambios en tarjetas; la tarjeta elegida despliega cada campo antes y después. Ya no está dentro de «Seguridad y respaldo». `AuditWindow` queda como respaldo sin contenedor de paneles |
| Buscador (T-12.08) | Los resultados muestran el icono del artículo en lugar de la manija «⠿» con cursor de mover. Un clic en cualquier parte del resultado lo abre; arrastrar desde el icono al plano sigue sirviendo para guardarlo en otro lugar |
| Selección por arrastre (T-12.08) | El recuadro de selección del plano 2D parte del punto donde se presionó y llega hasta el cursor. Antes quedaba centrado porque es hijo de una `Grid` y `Canvas.Left`/`Canvas.Top` no tenían efecto; ahora se ubica con márgenes (`MainWindow.PlaceSelectionRectangle`) |
| Calendario (T-12.09) | Estilo `ThemedCalendar` en `BaseStyles.xaml` (con `CalendarItem`, `CalendarDayButton` y `CalendarButton` propios) que el estilo de `DatePicker` asigna como `CalendarStyle`. Fondo `PanelBrush`, números en `TextBrush`, días de otro mes en `MutedBrush`, hoy con borde `AccentBrush` y el día elegido en `AccentBrush`. Antes el desplegable quedaba blanco y en modo noche los números (blancos) no se veían. Vale para todos los `DatePicker` de la app. |
| Auditoría por tandas (T-12.09) | Nada se borra de la auditoría: el visor pide los 200 cambios más nuevos y «Cargar cambios más viejos» trae la tanda siguiente (`ListAuditEntriesQuery.Offset`). El contador dice «N cambios más recientes» mientras quedan más. |
| Préstamos devueltos (T-12.09) | Las tarjetas devueltas tienen una papelera (`DeleteLoanCommand`) y, con el filtro «Devueltos», «Borrar devueltos» los quita todos. Ambos piden confirmación. `DeleteLoanHandler` hace borrado lógico y rechaza los préstamos vigentes (`Loan.NotReturned`); el stock y sus movimientos no cambian. |
| Carga rápida (T-12.11) | Al crear un artículo no se abre su ficha: el espacio sigue elegido y el próximo «Agregar» lo propone. Un aviso breve abajo («X creado en Y», `SuccessSoftBrush`) se oculta solo a los 3,5 s.  «Guardar y agregar otro» vuelve a abrir el editor con la misma categoría, unidad y espacio; la categoría y la unidad se recuerdan en toda la sesión. Mientras se escribe el nombre se sugieren artículos parecidos (`ItemNameSuggestions`, sin tildes ni mayúsculas); elegir uno copia su categoría y unidad. Si el nombre ya existe, se ofrece sumar la cantidad como lote nuevo en vez de duplicarlo. Debajo de la tabla de contenido hay una barra de carga rápida (nombre, cantidad, vencimiento, categoría): Enter guarda en el espacio de la tabla y deja el cursor en el nombre. |
| Mover y filtrar por espacio (T-12.11) | «Mover a otro espacio» usa `MoveDestinationPicker`: un desplegable por nivel (habitación → mueble → estante → caja) y «Dejar en …» para guardar en un espacio con subespacios. Mover ya no salta al destino (abría la vista interior del mueble). El panel «Artículos» usa el mismo selector como filtro («Todos los espacios», «Todo …»), incluyendo lo que está dentro. |
| Puertas en 3D (T-12.11) | Una puerta en una pared compartida abre también el hueco en la pared de la habitación vecina, así se ve desde los dos lados. La hoja la dibuja solo su habitación. |
| Categoría al editar (T-12.11) | El editor permite cambiar la categoría: los campos en común (misma clave o mismo nombre) conservan su valor y los demás se quitan al guardar. |
| Registro de errores y versión (T-12.11) | `ErrorLogWindow` con tarjetas y franja por nivel (error, aviso, información), selección marcada y detalle con origen, fecha y mensaje; la carpeta va en la ayuda de «Abrir carpeta». La barra de estado muestra «Versión X» abajo a la derecha y ya no la ruta de los datos. |
| Planos legibles 2D (T-12.12) | Las puertas se dibujan con hoja y arco de apertura (`PlanDoorLeaf.Swing`) y las paredes con `PlanWallBrush`, con un mínimo de 2,5 px. Cada espacio muestra su nombre en una píldora con fondo del tema (`PlanLabelBrush`), con letra más chica o «…» si no entra; los sub espacios de un mueble lo muestran recién cuando se pueden elegir. Las habitaciones muestran su superficie en m² según la figura real y una sombra plana desplazada (sin `DropShadowEffect`). |
| Capas del plano (T-12.12) | Botón «Capas» con Nombres, Superficie, Medidas, Artículos y avisos y Cuadrícula (`PlanLayerOptions`). Arrancan encendidas salvo Medidas; ocultar una capa no quita datos, que siguen en la ayuda emergente y el detalle. Por ahora no se guardan entre sesiones. |
| Insignias de inventario (T-12.12) | Cada espacio muestra cuántos artículos guarda, contando sus contenedores, con color de acento, ámbar (por vencer o bajo el mínimo) o rojo (vencido) y el detalle en la ayuda. `PlanSpaceBadges` usa una sola consulta (`ListItemsAsync`) por recarga del plano y no consulta nada con la capa apagada. |
| Camino al artículo buscado (T-12.12) | Al abrir un resultado, además del mueble dorado se marcan con borde punteado la habitación y los sub espacios del camino, y el resto del plano se atenúa 4 s (`SearchDimDuration`). |
| 3D casa de muñecas (T-12.12) | Selector «Paredes: Completas, Medias, Bajas» que rehace solo el visual de paredes (`Scene3DViewModel.ApplyWallHeight`, mínimo 25 cm). Sombras de contacto bajo los muebles apoyados en el piso: una única malla plana congelada (`Scene3DContactShadows`), sin luces ni efectos extra. |

### 8.3 Seguridad y respaldo (F11)

El escudo (`IconShieldGeometry`) de la barra superior, en el grupo de administración junto a Auditoría (T-12.08), abre el panel `SecurityPanel` (480 px, a todo lo alto) con `SecurityService`. Las operaciones que cambian archivos abiertos (cambio de clave, restauración) se aplican al reiniciar: `AppRestart` lanza la instancia nueva con `--after-exit <pid>` y esta espera a que termine la anterior antes de abrir la base.

| Fecha | Tarea | Cambio |
|---|---|---|
| 2026-12-10 | T-11.01 | Sección «Clave de cifrado»: «Exportar clave de recuperación…» (archivo `.txt` elegido por el usuario, con aviso) y «Cambiar clave…» con confirmación; queda pendiente hasta reiniciar («Cancelar cambio pendiente»). Al iniciar se informa el resultado: clave cambiada (pide exportar la nueva clave) o vuelta atrás con el detalle. |
| 2026-12-10 | T-11.02 | Sección «Respaldos»: carpeta (por defecto `backups` en la carpeta de datos; «Cambiar…» abre el selector de carpetas), casilla «Respaldo automático diario», último respaldo y último error, «Respaldar ahora», «Verificar» y «Restaurar…» (`DangerButton`) sobre la lista de respaldos (fecha, tamaño y fotos). Restaurar confirma, verifica, pide la clave de recuperación si el respaldo se hizo con otra clave y se aplica al reiniciar («Cancelar restauración pendiente»). `BackupScheduler` revisa cada hora si toca el respaldo diario, también con la app en la bandeja. |
| 2026-12-10 | T-11.03 | El escudo solo se ve con una cuenta Administrador (`CanManageSecurity`); si otra cuenta llega al panel, se le avisa que hace falta un administrador. Sección «Cuentas y roles»: lista de cuentas con usuario y rol («(tú)» en la propia), selector de rol y «Cambiar rol»; no deja al hogar sin administradores. Con una cuenta de solo lectura la barra superior muestra la píldora «Solo lectura» (`ChipBorder`) y cualquier intento de modificar muestra el aviso del rol en lugar de un error inesperado. |
| 2026-12-10 | T-11.04 | Visor de auditoría `AuditWindow` (`AuditViewModel`): filtros por fecha desde/hasta, tipo de entidad, usuario y texto (Enter o «Buscar»; «Limpiar» los quita), lista de cambios en tarjetas (acción en `ChipBorder`, entidad, fecha, usuario y resumen) y detalle con cada campo antes/después. Solo para administradores. | T-12.08: pasa a su propio botón y panel en la barra superior (§8.2) y se quita de este panel.
| 2026-12-10 | T-11.03 (revisión) | Formulario «Nueva cuenta» en «Cuentas y roles» (pedido del usuario tras la revisión visual): usuario, nombre visible, contraseña dos veces y rol (Solo lectura por defecto) con «Crear cuenta» (`PrimaryButton`). La sesión del administrador no cambia; la cuenta nueva queda seleccionada en la lista y esa persona entra luego con su usuario desde el inicio de sesión. |
| 2026-12-11 | T-11.07 | Bloque «Editar perfil» en «Cuentas y roles», bajo el cambio de rol: al elegir una cuenta en la lista se cargan su nombre visible y dos campos para la contraseña nueva (opcional; vacía no la cambia) con «Guardar perfil» (`BaseButton`). La contraseña se valida igual que en «Nueva cuenta». Con la propia cuenta seleccionada los campos de contraseña se desactivan y un texto indica que se cambia desde la cuenta, con la actual. En el inicio de sesión (`LoginWindow`), «¿Primera vez aquí? Crear cuenta» solo aparece con la base vacía; si ya hay cuentas se ve «¿Sin cuenta? Pídesela a un administrador del hogar.» y `RegisterWindow` rechaza crear otra. |
| 2026-12-11 | T-15.04 | El panel se ordena en pestañas: «Datos y hogares» (ubicación de los datos y hogares; se oculta si no hay secciones), «Clave y respaldos» (se oculta en modo nube) y «Cuentas» (solo administradores). «Configuración» (`PreferencesPanel`) también: «General», «Asistente» (token y clave de Gemini del hogar abierto) y «Registro y versión». La sección «Hogares» agrega «Eliminar este hogar» (`DangerButton`, solo administradores). |

### 8.4 Registro de errores (T-12.02)

- **Registro local:** `AppLog` escribe con Serilog (`Serilog` 4.4.0 y `Serilog.Sinks.File` 7.0.0, Apache-2.0, aprobados por el usuario) un archivo por día, `inventario-AAAAMMDD.log`, en la carpeta `logs` de los datos (`%LOCALAPPDATA%\InventarioDelHogar\logs`). Cada archivo tiene un tope de 10 MB y se conservan 14 días. Se registran el inicio y el cierre, los errores de arranque, bandeja, asistente, respaldos y alertas, y los errores inesperados de los comandos de la ventana principal. Reemplaza al antiguo `crash.log` junto al ejecutable.
- **Sin secretos:** todo texto pasa por `LogRedactor`, que oculta el token del bot (va en la URL de Telegram), las claves de Gemini (`AIza…`), los parámetros `key`, `token`, `api_key`, `access_token` y `password`, y las cabeceras `x-goog-api-key` y `Authorization`.
- **Errores no controlados:** un error en la interfaz se registra y muestra un aviso amable, sin detalle técnico, mientras la app sigue abierta (`UnhandledErrorPolicy`). Si llegan varios seguidos no se apilan avisos. Las tareas no observadas se registran y los errores fatales se escriben antes de cerrar. Si falla el arranque, el mensaje indica dónde quedó el detalle.
- **Pantalla «Registro de errores»:** en Configuración, el botón «Ver registro de errores» abre `ErrorLogWindow`, con las últimas 300 entradas (por defecto solo errores; la casilla «Solo errores» muestra también avisos e información), el detalle técnico en letra de ancho fijo, «Copiar detalle», «Actualizar» y «Abrir carpeta». Lee los archivos compartidos, así funciona mientras la app escribe.

### 8.5 Instalación y versión (T-12.04)

- **Instalador:** `HomeInventory-win-Setup.exe`, generado con `tools/publish-release.ps1` (Velopack, ADR-025). Instala sin pedir permisos de administrador en `%LOCALAPPDATA%\HomeInventory`. Crea accesos directos en el escritorio y en el menú Inicio, que se quitan al desinstalar desde «Aplicaciones instaladas» de Windows. Los datos (`%LOCALAPPDATA%\InventarioDelHogar`) no se tocan al instalar, actualizar ni desinstalar.
- **Versiones nuevas:** la app no busca actualizaciones. Se instala el `Setup.exe` de la versión nueva encima de la anterior.
- **Versión instalada:** se ve al final de Configuración («Inventario del Hogar, versión X.Y.Z») y queda en el registro al iniciar.
- **Una sola copia:** la app no se abre dos veces para el mismo usuario de Windows (`SingleInstanceGuard`, mutex `Local\HomeInventory.Desktop.Instance`). Al abrirla de nuevo, la copia que ya corre, aunque esté oculta en la bandeja, muestra su ventana y la nueva termina. Al reiniciar (restaurar un respaldo o cambiar la clave), la copia nueva espera hasta 30 s a que la anterior se cierre. Si una copia se cerró a la fuerza, la siguiente arranca igual.

## 9. Experiencia de uso

- Atajos: `Ctrl+K` buscar, `Ctrl+N` nuevo artículo, `Ctrl+Shift+N` nuevo espacio, `Supr` eliminar con confirmación, `Ctrl+Z/Y`, `F5` actualizar, `Esc` cerrar. En el plano 2D: `WASD` desplaza, `Q`/`E` giran la vista, `F` ajusta la vista, `V`/`R`/`O`/`P` eligen herramienta, `M` activa Paredes y `Mayús+P` la herramienta de puertas. Con Paredes, `Esc` cancela la cadena; con Rectángulo, Óvalo o Polígono, `Esc` descarta el borrador.
- Estados vacíos útiles («Todavía no hay espacios: crea tu primera habitación»), mensajes de error entendibles y confirmación en acciones destructivas.
- Accesibilidad: navegación con teclado, contraste suficiente, tamaños de letra escalables.
- Todos los textos en archivos de recursos.
- **Textos y accesibilidad (T-12.03):** los textos de las vistas XAML están en `Resources/Strings.resx` (español como idioma neutro; claves `Vista_Texto`) y se usan con `{res:Text Clave}` (`TextExtension`; desde código, `UiText.Get`). Otro idioma se agrega con un `Strings.xx.resx`, sin tocar las vistas. Una clave inexistente se ve como `[Clave]`. Los mensajes que arman los ViewModels siguen en código (tarea futura). Todos los campos, combos, fechas y listas tienen `AutomationProperties.Name` para lectores de pantalla. Los colores de texto de ambos temas cumplen contraste WCAG AA 4,5:1 sobre ventana, panel, tarjeta, campo, fila seleccionada y fila bajo el cursor. Ajustes: en claro, gris secundario `#4F5F6B`, peligro `#B32E3D`, éxito `#1E6E43`, aviso `#87560E` y fila seleccionada `#DDEFF5`; en oscuro, gris `#9AA8B4`, peligro `#F47D87` y texto oscuro sobre botones de peligro. `AccessibilityAndResourcesTests` vigila todo esto.

## 10. Rendimiento

Operaciones siempre asíncronas; listas virtualizadas (`VirtualizingStackPanel`); carga bajo demanda por nivel; caché de miniaturas. La escena 3D con más de 300 cajas se cubre con `Scene3DPerformanceTests` y, al seleccionar, refresca solo los materiales que cambian para sostener el arrastre fluido. Objetivos medibles en el documento 11. Con 50.000 artículos la búsqueda tarda menos de 100 ms, un nivel con 500 espacios abre en menos de 15 ms y la evaluación de alertas baja de 57 s a 1,3 s (`T-12.01`, documento 11 §6.1).

## 11. Asistente por Telegram (F14)

### 11.1 Alcance y límites

Un bot opcional permite que varios miembros del hogar consulten **dónde está** un artículo y **cuánto queda**, carguen artículos desde una foto, una frase o una nota de voz, eliminen, muevan o presten artículos y pidan **sugerencias de comidas** con lo que hay. El bot vive dentro de la app WPF, usa long polling de Telegram (sin webhook ni puertos públicos) y llama a los casos de uso existentes. Solo está disponible mientras la app está abierta o en la bandeja; si se cierra del todo, el bot se detiene.

No es un canal de notificaciones ni un asistente con acceso libre a la base:

- Las consultas son de solo lectura.
- Toda escritura se muestra antes con nombre, cantidad y destino, y requiere una confirmación explícita; eliminar, mover y prestar también piden confirmación por botones.
- Gemini interpreta texto, imágenes y audio, pero no elige identificadores internos ni ejecuta operaciones.
- Los audios se procesan y se descartan. De las fotos solo se guarda, cifrado, el recorte de cada artículo nuevo como foto del artículo (`T-14.12`, ADR-023 actualizado); la foto completa se descarta.

### 11.2 Componentes

| Pieza | Capa | Responsabilidad |
|---|---|---|
| `AssistantOrchestrator` | Application | Intenciones, validación, estados pendientes, confirmación y errores |
| `IAssistantModel` / `GeminiAssistantModel` | Application / Infrastructure | Texto, visión y transcripción de audio con salida JSON estructurada; modelo configurable |
| `IAssistantInventory` / `AssistantInventoryAdapter` | Application / Desktop | Buscar sin mayúsculas ni tildes, leer detalle, listar espacios y categorías, crear artículo, sumar stock, eliminar y mover |
| `ITelegramGateway` / `TelegramGateway` | Application / Infrastructure | `getUpdates`, mensajes, botones, fotos, audios y `getFile` por HTTPS |
| `ITelegramUpdateStore` / `JsonTelegramUpdateStore` | Infrastructure | Último `update_id` procesado, en `telegram.lastsync.json` |
| `IAssistantSecretStore` / `DpapiAssistantSecretStore` | Application / Infrastructure | Token del bot y clave de Gemini cifrados con DPAPI |
| `IAssistantAccessStore` / `JsonAssistantAccessStore` + `AssistantAccessService` | Application / Infrastructure | Lista blanca, modelo y activación en `assistant.settings.json` |
| `AssistantPairingService` / `AssistantMessageGuard` | Application | Código de vinculación de 6 dígitos, mención en grupos y límites por usuario |
| `AssistantRateLimiter` / `FileAssistantAuditLog` | Application / Infrastructure | 20 mensajes por minuto, 200 por día, 10 fotos y 10 audios por día, y auditoría local sin secretos |
| `AssistantHostService` | Desktop | Arranque, parada, estado, polling, callback y autoría; no bloquea la interfaz |
| `PreferencesWindow` (sección Asistente) | Desktop | Credenciales, modelo, prueba de conexión, activación y lista blanca |

El orquestador no arma JSON de Telegram: devuelve una respuesta neutral (texto, opciones y botones) y el gateway la traduce. Así se prueba sin Telegram y se puede cambiar de canal sin tocar las reglas. El adaptador de inventario usa la fachada `IInventoryService` o los casos de uso de Application; no hace llamadas HTTP a la API local.

`GeminiAssistantModel` tampoco usa SDK: envía `responseMimeType` y un `responseSchema` cerrado, valida el JSON en el equipo y solo entonces lo entrega al orquestador. La clave va en una cabecera; no se registra ni se incluye en la URL. Las llamadas se limitan a dos simultáneas, 30 s y 20 MB de foto, y los `429` o `5xx` se reintentan con espera creciente.

```mermaid
flowchart LR
  U[Miembro del hogar] -->|mensaje o foto| TG[Telegram Bot API]
  TG <-->|long polling HTTPS| GW[TelegramGateway]
  GW --> ORQ[AssistantOrchestrator]
  ORQ --> INV[AssistantInventoryAdapter]
  ORQ --> MODEL[GeminiAssistantModel]
  INV --> APP[Casos de uso de Application]
  MODEL -.->|HTTPS| GEM[Gemini API]
  ORQ --> PENDING[Estados pendientes en memoria]
```

No hay flechas entrantes desde Internet hacia la PC: la app inicia todas las conexiones y no expone ninguna API.

### 11.3 Ciclo de vida y ajustes

- El servicio arranca después del inicio de sesión, en paralelo con la evaluación de alertas. Queda desactivado por defecto hasta que se carguen las credenciales y se active; si falta el token, la app funciona normalmente.
- Al arrancar llama a `deleteWebhook` para asegurar el long polling y luego itera `getUpdates` con un tiempo de espera de 25 a 30 s.
- El último `update_id` se guarda en `telegram.lastsync.json` dentro del directorio de datos para no reprocesar mensajes al reiniciar; el gateway además descarta en cada lote los identificadores ya vistos.
- Ante errores de red o `429`, reintenta con espera creciente y jitter; nunca tumba la app. Un `409 Conflict` por otra instancia con el mismo token se informa y se detiene el polling hasta que se libere.
- La barra de estado y Ajustes muestran «Asistente activo», «Asistente inactivo», «Asistente sin credenciales» o «Asistente con error». Un error al iniciar se avisa con un globo en la bandeja. Se puede desactivar y volver a activar sin reiniciar la app.
- Ajustes permite cargar, reemplazar y borrar las credenciales, elegir el modelo, probar la conexión con Telegram y Gemini, activar o desactivar el asistente, habilitar grupos y administrar la lista blanca con códigos de vinculación de 6 dígitos.
- La sesión de escritorio no se reutiliza para el bot. Cada chat autorizado se vincula a una cuenta del hogar para la autoría; si no se vincula, se usa la cuenta que inició sesión y se registra el chat en la auditoría local. El adaptador abre el contexto con ese usuario para que `CreatedByUserId` y `UpdatedByUserId` queden correctos.
- Requisitos previos: crear el bot con `@BotFather` y obtener el token; generar una clave en Google AI Studio y revisar la cuota gratuita vigente. Las credenciales se ingresan en Ajustes, nunca en el código, el repositorio o el chat.

### 11.4 Consultas de ubicación y stock

1. El usuario escribe «¿dónde está el taladro?», «¿cuánta leche queda?» o usa `/buscar`, `/stock`, `/ayuda` y `/cancelar`.
2. El orquestador prueba primero una ruta determinista: quita palabras de la pregunta, busca con FTS5 y, si hay una coincidencia clara, responde sin llamar a Gemini. La búsqueda ignora mayúsculas y tildes y acepta fragmentos del nombre, así que «mueble marron», «Mueble Marrón» y «marr» encuentran el mismo artículo.
3. Si no hay resultados o la frase es ambigua, Gemini extrae una consulta y sinónimos en JSON; se vuelve a buscar. El modelo no recibe la base ni identificadores.
4. La respuesta incluye nombre, categoría, ruta completa (`Casa › Cocina › Alacena › Estante 2`), cantidad total y unidad. Para stock, agrega el desglose por lote, vencimientos y un aviso si está por debajo del mínimo.
5. Si hay varias coincidencias, se muestran hasta cinco botones para elegir; si no hay ninguna, se ofrece cargar el artículo.

Las consultas no escriben nada y se pueden responder con la app en la bandeja. Implementado en `T-14.04` (2026-12-06): la ruta determinista usa `AssistantQueryPlanner` y `AssistantQueryHandler`; los botones guardan tokens opacos durante 10 minutos en `AssistantQueryStore`, y un `/buscar` o `/stock` explícito no cambia de intención por una sugerencia del modelo. `T-14.09` sumó la normalización sin tildes y la coincidencia parcial sobre el nombre.

### 11.5 Alta desde foto

1. Se valida que el chat esté autorizado y dentro de los límites; se rechazan archivos demasiado grandes o que no sean imágenes. Se aceptan `photo` y `document` de imagen; para etiquetas pequeñas conviene enviarla como archivo. En v1 se procesa una foto por operación: si llega un álbum, se pide enviarlas de a una.
2. Se descarga la foto más grande con `getFile` a memoria, con un límite de 20 MB.
3. `PhotoProcessor` la reencuadra a un máximo de 1600 px, la recodifica como JPEG de calidad 85 y descarta los metadatos (incluida la ubicación GPS) antes de enviarla a Gemini.
4. Gemini devuelve una lista cerrada de candidatos: nombre, categoría sugerida, marca, cantidad estimada, unidad, atributos visibles, fecha de vencimiento opcional, código de barras o etiqueta y confianza. Se limita a 10 artículos y se ignoran objetos que no sean inventariables.
5. El orquestador valida cada candidato: nombre no vacío, cantidad entre 0,1 y 9999, unidad permitida (normaliza sinónimos), categoría existente o «Otros», vencimiento válido si viene, código de 6 a 14 dígitos y atributos permitidos por la categoría. Lo dudoso se marca como estimado, no se inventa.
6. Se buscan duplicados por nombre exacto y código de barras. Si existe, se ofrece **sumar al artículo existente** (al lote del destino o a uno nuevo) o **crear uno nuevo**; nunca se duplica en silencio.
7. Se elige el destino: botones con los últimos espacios hoja usados y «🔎 Buscar otro espacio» para escribir un nombre. Si hay ambigüedad, se muestran opciones; el destino queda recordado por chat. Si no existe, se ofrece elegir otro o cancelar: el bot no crea espacios desde el chat.
8. Se muestra el resumen con nombre, cantidad, unidad, vencimiento si existe y ruta del destino. El usuario confirma con «✅ Guardar» o cancela con «❌ Cancelar». Recién entonces se ejecutan `CreateItem` (con su primer lote) y, si corresponde, `AddStock`. Si el resumen supera los 4096 caracteres de Telegram, se divide en varios mensajes y los botones van en el último.
9. Cada artículo se guarda de forma atómica; si uno falla, se informan los guardados y los fallidos con una opción de reintentar. Si Gemini bloquea la respuesta o devuelve un JSON inválido, no se escribe nada y se pide otra foto. La foto se borra de memoria y de cualquier archivo temporal en `finally`.

La confirmación usa un token opaco por operación, válido unos 10 minutos y de un solo uso, para que un botón viejo o repetido no duplique el alta. Los mensajes de Telegram reenviados se deduplican por `update_id`. Implementado en `T-14.05` (2026-12-06): `SkiaAssistantPhotoSanitizer`, `AssistantCandidateValidator`, `AssistantPhotoLoadHandler`, `AssistantOrchestrator`, `AssistantMessageChunker` y `AssistantInventoryAdapter` sobre la base local.

Desde `T-14.12` (2026-12-09):

- **Foto recortada con el artículo.** Gemini devuelve siempre el recuadro de cada artículo (`box_2d`, obligatorio en el esquema, escala 0–1000; también se aceptan `box` y fracciones de 0 a 1). La foto saneada queda en memoria hasta confirmar; al guardar, `SkiaAssistantPhotoSanitizer.Crop` recorta cada artículo nuevo con un 6 % de margen y `IAssistantInventory.AttachItemPhotoAsync` lo guarda cifrado con `AttachPhotoHandler` (foto principal si es la primera). Sin recuadro, solo se guarda la foto entera si es el único artículo. El mensaje de guardado indica «📸 foto recortada» o «📸 foto completa (no se detectó el recuadro)». La foto completa nunca se guarda y se borra de memoria al confirmar, cancelar o vencer.
- **Cambiar nombre antes de guardar.** La vista previa suma el botón «✏️ Cambiar nombre». Con un artículo pide el nombre directamente; con varios muestra un botón por artículo. El siguiente mensaje (texto o nota de voz) es el nombre nuevo (sin vacíos, hasta 200 caracteres) y se vuelve a la vista previa; «↩️ Volver» sale sin cambios. Los artículos que se suman a uno existente no se renombran. El mismo botón está en la vista previa del alta por texto y por voz (prefijos `rn:`, `ri:`, `rb:` en foto y `trn:`, `trb:` en texto).

Desde `T-14.15` (2026-12-11) — **varios artículos y lugar de cada uno**:

- **Lista escrita o dictada.** «Guardá leche, 2 arroces y fideos en la alacena» o `/nuevo leche, arroz` (también por nota de voz) se separa por comas, «y» o «e» con `AssistantTextLoadPlanner.ParseItems`; cada parte admite cantidad. Con dos o más artículos el orquestador usa el flujo de carga múltiple de `AssistantPhotoLoadHandler.StartFromTextItemsAsync` (duplicados, destino, vista previa y confirmación, sin foto); con uno solo sigue el alta por texto de §11.6.
- **Guardar todo junto o elegir el lugar de cada uno.** Con dos o más artículos, la pregunta de destino dice «¿Dónde guardo todo junto?» y suma el botón «🗂️ Elegir lugar de cada uno», que también aparece en la vista previa. Ese botón pregunta artículo por artículo («Lugar de cada artículo (1 de 3)») con los lugares ya elegidos en la carga, los últimos usados, «🔎 Buscar otro espacio» (o escribir el nombre) y, si se suma a uno existente, «📦 Junto al existente». La vista previa y el mensaje de guardado muestran «Cada uno en su lugar» y la ruta debajo de cada artículo.
- **Duplicados junto al existente.** Al elegir «➕ Sumar al existente», la cantidad va por defecto al lugar donde ya está ese artículo (el lote con más cantidad). Si todo lo que queda son sumas, no se pregunta el lugar y se pasa directo a la vista previa; «📍 Cambiar destino» permite elegir otro para todas. En una carga mixta, el lugar común vale para lo nuevo y lo que se suma queda junto a su existente, salvo que se elija el lugar de cada uno.
- Prefijos nuevos: `ia:` (empezar lugar de cada uno), `ip:` (elegir opción), `ie:` (junto al existente) e `is:` (buscar). El paso nuevo es `AssistantPendingStep.ChooseItemDestination`; cada `AssistantDraftItem` guarda su `Destination` y `AssistantDuplicateMatch.Location` el lugar del existente.

### 11.6 Alta por texto y datos opcionales

1. Se reconoce «guardá leche en la heladera», «agregar arroz a la alacena» o los comandos `/nuevo`, `/agregar` y `/guardar`, con el cuerpo «nombre + lugar».
2. `AssistantTextLoadPlanner` extrae el nombre y una búsqueda de destino; si la frase no expresa un alta, no la intercepta (por ejemplo «cargar foto» sigue siendo la función de fotos).
3. Se resuelve el destino por nombre entre los espacios hoja existentes y se muestra una vista previa con nombre, cantidad inicial 1 y ruta completa, más los botones «Guardar» y «Cancelar». Todavía no se escribe nada.
4. Al pulsar «Guardar» se crea el artículo con cantidad 1 unidad y la primera categoría de alimentos disponible (o la primera de la lista), y se abre una secuencia de seis datos opcionales: vencimiento, cantidad y unidad, descripción, marca, categoría y stock mínimo.
5. Cada campo acepta un valor o se omite con «Omitir»; «Terminar» cierra la secuencia sin completar el resto. Un valor inválido conserva el mismo campo y explica el formato esperado.
6. Los campos con opciones cerradas se eligen **solo con botones**: categorías, unidades de medida y los campos `Choice` de la categoría. No se acepta texto libre para ellos (se responde con un aviso y se vuelve a mostrar la lista) para evitar valores mal escritos. Las opciones se muestran de a 8 con «⬅️ Anteriores»/«➡️ Ver más» y los nombres repetidos (sin distinguir mayúsculas ni tildes) aparecen una sola vez. La cantidad se carga eligiendo primero la unidad y después escribiendo el número. Los cambios se aplican con casos de uso aditivos (`SetLotExpiryHandler`, `SetItemStockHandler`, `UpdateItemHandler` y `ChangeItemCategoryHandler`); si el artículo no tiene un único lote activo, el vencimiento no se modifica y se informa. Cada paso confirma su resultado.

Implementado en `T-14.08` (2026-12-08): `AssistantTextLoadPlanner`, `AssistantTextLoadHandler`, `AssistantPendingKind.OptionalDetails` y los casos de uso de ajuste. `T-14.09` agregó los botones para categorías, unidades y campos `Choice` y `MergeExtraData` para no borrar los datos extra existentes. La confirmación usa tokens opacos de un solo uso, con prefijos de callback propios (`tdp:`, `tdo:`, `tok:`, `tsk:`, `tfin:`, `tc:`, `tcp:`, `tu:`, `tcf:`, `tfp:`) distintos de los de foto. Desde `T-14.10` (2026-12-09) se quitó la escritura libre de esos campos y el botón «Otro (escribir)», que duplicaba categorías u opciones llamadas «Otro»/«Otros».

Desde `T-14.11` (2026-12-09) la frase puede empezar con una cantidad: «agregá 2 leches», «media docena de huevos», «1,5 kg de harina» o «3 litros de leche». `AssistantTextLoadPlanner` reconoce números en cifras o palabras (dos a veinte, docena), unidades (unidad, kg, g, L, ml, paquete), quita el «de» y pasa el nombre a singular cuando no hay unidad explícita («2 leches» → Leche, 2 unidades). Si la cantidad vino en la frase, la vista previa la muestra y la secuencia de datos opcionales **omite** el paso de cantidad.

### 11.7 Sugerencias de comidas

1. El usuario escribe `/comidas`, `/sugerencias`, `/cocinar` o una frase como «¿qué puedo cocinar con lo que hay?».
2. `AssistantMealHandler` lee hasta 80 alimentos de las categorías afines (Comida, despensa, condimentos, bebidas, lácteos, verduras, carnes, congelados, etc.) y descarta los que no tienen stock.
3. A Gemini viaja solo nombre, cantidad, unidad y vencimiento; nunca fotos, rutas, identificadores internos ni el resto del inventario.
4. La respuesta se valida contra un esquema cerrado y se muestran hasta cinco sugerencias con nombre, preparación, ingredientes usados y extras opcionales. Las sugerencias no escriben en la base ni abren estado pendiente.
5. Si no hay alimentos o Gemini falla, se responde con un mensaje claro y no se altera el inventario.

Implementado en `T-14.08` (2026-12-08): `AssistantMealPlanner`, `AssistantMealHandler`, `IAssistantInventory.ListFoodItemsAsync` y `GeminiAssistantModel.SuggestMealsAsync`.

Desde `T-14.11` (2026-12-09) también se reconocen «recetas» y frases como «recetas con lo que se vence» o «para aprovechar lo que caduca». En ese caso (`AssistantMealOptions.PrioritizeExpiring`) el mensaje a Gemini incluye la fecha de hoy, los días que faltan para vencer de cada alimento (`diasParaVencer`) y la instrucción de que cada comida use al menos uno que venza en los próximos 7 días, sin usar vencidos. La respuesta se titula «Comidas para aprovechar lo que vence», lista primero esos alimentos y marca con ⏰ los ingredientes que vencen pronto. Sin ese pedido, el modelo igual prefiere lo más próximo a vencer.

### 11.7.1 Consulta de vencimientos

1. El usuario pregunta «¿qué está por vencer?», «¿qué se vence esta semana?», «¿qué vence en 3 días?», «¿hay algo vencido?» o usa `/vencimientos [días]` y `/vencidos`. «¿Cuándo vence la leche?» sigue siendo una consulta de stock.
2. `AssistantExpiryPlanner` lee el horizonte (hoy, mañana, N días, N semanas, quincena, mes; máximo 90). Sin horizonte usa los días de aviso de vencimiento de Ajustes (14 por defecto).
3. `IAssistantInventory.ListExpiringAsync` devuelve los lotes activos con stock y vencimiento hasta ese día, incluidos los ya vencidos, con nombre, cantidad, unidad y ruta.
4. `AssistantExpiryHandler` responde en dos bloques, «❌ Ya vencidos» y «⏰ Por vencer», ordenados por fecha, con «vence hoy/mañana/en N días» o «venció hace N días», la fecha y la ruta; muestra hasta 25 lotes y sugiere pedir recetas con lo que vence. No llama a Gemini ni escribe nada.

### 11.7.2 Resumen diario de avisos

1. Cada día, desde las 9:00 (hora local), el host envía a cada chat autorizado un resumen de los avisos pendientes del centro de notificaciones: vencidos, por vencer, sin stock y stock bajo. Si la app se abre después de esa hora, el resumen sale al iniciar.
2. Usa `ListNotificationsHandler` con el usuario vinculado al chat, así que respeta los avisos descartados, resueltos o pospuestos. Garantías y préstamos no se incluyen.
3. `AssistantDailySummary` arma el mensaje (hasta 15 líneas por grupo) y es solo informativo, sin botones. Si no hay avisos, no se envía nada.
4. La fecha del último resumen se guarda por chat en `AssistantChatAccess.LastSummaryDate` (archivo de acceso, sin secretos) para no repetirlo el mismo día; si el envío falla, se reintenta en la siguiente revisión (una por minuto dentro del bucle de polling). Con la app cerrada no se envía nada.

### 11.7.3 Avisos al instante

Además del resumen diario, el host revisa los avisos nuevos cada 15 segundos dentro del bucle de polling y los manda a cada chat autorizado en **un solo mensaje**.

1. Usa `ListNotificationsHandler` con el usuario vinculado al chat y `Notification.CreatedAtUtc` como cursor (`AssistantChatAccess.LastNotificationAtUtc`). Al arrancar por primera vez manda una vez los avisos pendientes; después solo los que aparezcan. El cursor se guarda en `assistant.settings.json`, sin secretos.
2. `AssistantNotificationDigest` agrupa todos los tipos —vencidos, sin stock, préstamos vencidos, stock bajo, por vencer, devoluciones próximas, garantías y cambios de otros usuarios— en un mensaje corto: hasta 20 avisos detallados; si hay más, agrega el conteo restante. Respeta descartados, resueltos y pospuestos.
3. El mensaje es informativo, sin botones. Si el envío falla, el cursor no avanza y se reintenta en la próxima revisión. Si el aviso del día ya salió, el resumen de las 9:00 de ese chat se omite para no repetir la lista; en días sin avisos nuevos, el resumen diario sigue como recordatorio de la mañana.
4. En grupos autorizados también se envía, igual que el resumen diario; la lista blanca y la cuenta vinculada siguen siendo la única autorización.

### 11.7.4 Horario de los avisos (T-14.16)

En Configuración › Asistente, el bloque «Avisos por Telegram» elige cada cuánto manda el bot los avisos y desde qué hora (cada media hora, de 00:00 a 23:30). Se guarda por hogar en `AssistantAccessSettings.NotificationSchedule` (`AssistantNotificationSchedule`), así que en modo nube el servidor usa el mismo horario. Un texto debajo resume la elección.

- **No enviar avisos:** el bot no escribe por su cuenta; se sigue pudiendo consultar desde el chat.
- **Al instante (y resumen diario):** lo de siempre (§11.7.2 y §11.7.3); la hora elegida es la del resumen diario (antes fija a las 9:00). Es el valor por defecto, también para ajustes guardados antes de esta versión.
- **Cada 1, 2, 3, 4, 6, 8 o 12 horas, o una vez al día:** los avisos ya no salen al instante; en cada turno (la hora de inicio y cada tantas horas desde ahí, igual todos los días) se manda a cada chat un solo mensaje «Avisos pendientes» con `AssistantNotificationDigest` y todos los avisos pendientes. Sin avisos no se manda nada. `AssistantChatAccess.LastScheduledSendAt` guarda el último turno enviado para no repetirlo; si la app estuvo cerrada, el turno perdido sale una vez al volver a abrirla. Si el envío falla, se reintenta en la próxima revisión (una por minuto).

### 11.7.5 Avisos a pedido y mensajes de error (T-14.17)

- **Avisos a pedido.** `/avisos` (también `/notificaciones`, `/alertas` o `/resumen`) o frases cortas como «mandame los avisos», «¿tengo notificaciones?» o «pasame el resumen» responden al momento con el mismo resumen «🔔 Tus avisos pendientes» (`AssistantNotificationDigest`), sin esperar el horario. Si no hay nada: «🔔 No tenés avisos pendientes». No cambia el horario ni el cursor de los envíos automáticos. El puerto suma `IAssistantInventory.ListNotificationsAsync` (usa `ListNotificationsHandler` con la cuenta vinculada) y la ayuda muestra el comando.
- **Mensajes de error claros.** `AssistantErrorMessages` traduce cada error en título, explicación y qué hacer, sin detalles técnicos: «📡 Sin conexión con el asistente» (Gemini no responde o la computadora no tiene internet), «⏳ La respuesta tardó demasiado», «🚦 Demasiados pedidos seguidos», «🔑 La clave de Gemini no es válida» y «🧩 El modelo de Gemini no está disponible» (con la ruta Preferencias › Asistente), «🤔 No entendí la respuesta del asistente» y «📡 Problema de conexión con Telegram» al descargar fotos o audios. Un fallo inesperado responde «Algo salió mal… no se guardó ningún cambio» y, si es de red, el mensaje de conexión. Lo usan el orquestador y `AssistantHostService` en lugar del genérico «Revisá la configuración en Ajustes». Si la computadora no tiene internet, el bot tampoco recibe los mensajes: lo verá apenas vuelva la conexión.

### 11.8 Eliminar y mover artículos

1. Se reconoce «eliminá el taladro», «borrar la leche», «mové el taladro al garaje», «trasladar arroz a la alacena» o los comandos `/eliminar`, `/borrar`, `/quitar`, `/mover` y `/trasladar`.
2. `AssistantItemActionPlanner` separa el artículo y, para mover, el destino; la búsqueda usa el mismo criterio tolerante a mayúsculas, tildes y coincidencia parcial.
3. Si hay varias coincidencias se muestran hasta cinco botones para elegir el artículo. Para mover, el destino se propone con los espacios recientes y «🔎 Buscar otro espacio» para buscar por nombre.
4. Antes de escribir se muestra qué va a pasar: para eliminar, nombre, categoría, ubicación y cantidad; para mover, origen, destino y cantidad. La acción se ejecuta solo al pulsar «Eliminar» o «Mover», con token opaco de 10 minutos y consumo único.
5. Eliminar es un borrado lógico recuperable: el adaptador vacía primero los lotes activos con `RemoveStockHandler` y luego aplica `DeleteItemHandler`, que exige que no queden lotes con stock. Mover usa `MoveItemHandler` para trasladar los lotes activos y reindexa la búsqueda.

### 11.8.1 Préstamos desde el chat

Desde `T-14.13` (2026-12-10) el bot registra préstamos con el mismo caso de uso que la pantalla de Préstamos (`LendItemHandler`), así que descuenta el stock y deja el préstamo abierto.

1. Se reconoce «prestale el taladro a Juan por una semana», «le presté 2 sillas a Marta hasta el 20/12», «le presté a Juan el taladro» o los comandos `/prestar` y `/prestamo`. `AssistantLoanPlanner` separa artículo, cantidad (número o palabra), contacto (después de «a», «al» o «para») y plazo («por/durante N días, semanas o meses», «hasta el dd/mm[/aaaa]»; una fecha ya pasada sin año se toma del año siguiente).
2. `AssistantLoanHandler` completa en orden lo que falta, siempre con botones y la posibilidad de escribir: artículo (solo los que tienen stock), lote si está en varios lugares, cantidad («1» o «Todo», o se escribe), contacto (hasta seis contactos; uno nuevo se ofrece y se crea recién al confirmar) y fecha de devolución («1 semana», «2 semanas», «1 mes», «3 meses» o una fecha; no se aceptan fechas pasadas).
3. El resumen muestra artículo, contacto («contacto nuevo» si corresponde), cantidad, fecha prevista y lugar de salida, con «🤝 Sí, prestar», «❌ Cancelar», «👤 Cambiar contacto» y «📅 Cambiar fecha». El token es opaco, dura 10 minutos y se consume una sola vez (prefijos `lni:` a `lnx:`).
4. Al confirmar se crea el contacto si es nuevo, se llama a `LendAsync` y se reindexa la búsqueda.
5. **Consulta.** «¿Qué tengo prestado?», «mis préstamos», «¿qué le presté a Juan?» o `/prestamos [contacto]` listan los préstamos sin devolver (`AssistantLoanReturnHandler.ListAsync`): artículo, cantidad, contacto y fecha prevista, con «⏰ Vencido» si ya pasó y el total de vencidos. El botón «↩️ Registrar devolución» empieza una devolución. «¿Cuándo me devuelve Juan el taladro?» también responde con la lista.
6. **Devolución.** «Juan me devolvió el taladro», «me devolvió Juan el taladro», «Ana me devolvió todo» o `/devolver [artículo]`. Se buscan los préstamos abiertos por artículo (sin tildes, singular o plural) y contacto; con varios se elige con botones. El resumen indica quién lo devolvió, la cantidad, la fecha prevista y que vuelve al lugar del que salió; «📍 Guardar en otro lugar» ofrece los espacios recientes o la búsqueda por nombre. Se registra solo con «✅ Sí, devuelto» mediante `ReturnLoanHandler` (repone el stock y cierra el préstamo) y se reindexa la búsqueda. Prefijos `lri:` a `lrx:` y `lrs`.
7. **Búsqueda.** El detalle de un artículo muestra «🤝 Prestado: 1 unidad a Juan» con la fecha prevista o el vencimiento; en la lista de coincidencias se marca «🤝 prestado a Juan». Si todo está prestado, la ubicación dice «Todo prestado».
8. El mensaje de bienvenida (`/start`, `/ayuda`) suma la sección «🤝 Préstamos» con prestar, consultar y devolver.

### 11.9 Notas de voz

1. Telegram entrega la nota de voz como `voice` (también se aceptan `audio` y documentos de audio); el gateway la descarga en memoria con `getFile` (máximo 20 MB) y el orquestador la procesa antes del flujo de texto.
2. `AssistantVoiceHandler` rechaza audios de más de 1 minuto. `GeminiAssistantModel.TranscribeAudioAsync` envía el audio en línea con su tipo MIME y pide texto plano. Como el servidor de archivos de Telegram responde `application/octet-stream`, el gateway deduce el tipo por la extensión (`.oga`/`.ogg`/`.opus` → `audio/ogg`, `.mp3`, `.m4a`, `.wav`, `.flac`…); lo mismo vale para las fotos (`.jpg`, `.png`, `.webp`, `.heic`) y el sanitizador acepta `octet-stream` y decide al decodificar. Sin esa corrección Gemini rechazaba los audios y las fotos no se reconocían; la transcripción se recorta a 4.000 caracteres.
3. La transcripción se trata exactamente como si el usuario la hubiera escrito: puede ser una consulta, un alta, una eliminación, un movimiento o una sugerencia de comidas, con las mismas confirmaciones y límites. Antes de la respuesta se muestra «🎙️ Entendí: …» para detectar enseguida un error de transcripción.
4. Se permiten 10 notas de voz por día por usuario; el audio se descarta después de transcribirlo y no se registra su contenido.

### 11.10 Seguridad, privacidad y errores

- **Lista blanca:** por defecto solo chats privados. El alta usa un código de vinculación de 6 dígitos, válido 10 minutos y de un solo uso, generado en Ajustes. En grupos el bot solo responde si se lo menciona y el remitente está autorizado.
- **Secretos:** token y clave se guardan cifrados con DPAPI en el perfil de Windows, se muestran enmascarados y nunca se registran ni se versionan. Se pueden rotar desde BotFather y Google AI Studio.
- **Límites:** 20 mensajes por minuto y 200 por día por usuario; 10 fotos y 10 notas de voz por día; 2 llamadas simultáneas a Gemini; 10 s para envíos y descargas de Telegram, hasta 50 s para cada `getUpdates` de long polling, y 30 s para Gemini. Al agotar la cuota se responde con un mensaje claro y se conserva la app operativa.
- **Inyección de instrucciones:** el texto de una etiqueta o de la foto es dato, no orden. La salida del modelo se valida contra un esquema cerrado, no puede elegir IDs ni saltar la confirmación, y se registra solo la intención y el resultado.
- **Privacidad:** los mensajes pasan por los servidores de Telegram (no es cifrado de extremo a extremo) y las fotos y los audios se envían a Gemini para analizarlos o transcribirlos. A Gemini solo viaja la consulta puntual, la foto o el audio, nunca la base, las rutas internas ni los identificadores. La función es opt-in y se explica en Ajustes. Sin conexión o sin cuota, quedan los comandos y la búsqueda local.
- **Registros:** sin tokens, sin claves, sin imágenes ni audios y sin el texto completo de los mensajes o transcripciones. `assistant.audit.jsonl` guarda chat, usuario, cuenta vinculada, acción, resultado y duración; nunca el texto, la foto, el audio ni identificadores secretos. Rota a `.1` al llegar a 2 MB.
- **Errores:** mensajes en español, códigos estables y opción de reintentar. Un fallo de Telegram o Gemini no bloquea la interfaz ni corrompe datos.
- **Formato de los mensajes (`T-14.10`):** los mensajes usan HTML de Telegram (`parse_mode=HTML`) con un ícono de estado y título en negrita: ✅ hecho, ❓ pregunta, ⚠️ aviso o error, ❌ cancelado, ℹ️ información; los datos usan íconos fijos (📦 artículo, 📍 ubicación, 🔢 cantidad, 🏷️ categoría, 📅 vencimiento). `AssistantText` centraliza íconos, etiquetas de botones y el escape de todo valor dinámico; las rutas se muestran con «›». Si Telegram rechaza el formato, el gateway reenvía una vez el mismo mensaje como texto plano. Los botones de opción (espacios, artículos, categorías) van uno por fila y los de acción (Guardar, Cancelar, Omitir…) se agrupan de a tres por fila.

Implementado en `T-14.06` (2026-12-07): `DpapiAssistantSecretStore` cifra el token y la clave con entropía por propósito y los escribe de forma atómica; `JsonAssistantAccessStore` guarda solo la lista blanca y las preferencias; `AssistantPairingService` genera códigos de 6 dígitos de un solo uso con 5 intentos por minuto; `AssistantMessageGuard` aplica lista blanca, mención en grupos y cuotas; `AssistantRateLimiter` limita 20 mensajes por minuto, 200 por día y 10 fotos por día; `FileAssistantAuditLog` registra sin texto ni secretos; `AssistantHostService` arranca tras el login, se detiene al salir y conecta el gateway con el orquestador usando la cuenta vinculada para la autoría. La sección Asistente de `PreferencesWindow` permite cargar y borrar credenciales enmascaradas, elegir modelo, probar la conexión, activar el bot y gestionar chats.

### 11.11 Pruebas y criterios de aceptación

Se prueban con dobles de `HttpMessageHandler` y reloj falso, sin llamar a Telegram ni a Gemini en CI: intenciones, validación del JSON, deduplicación, estados pendientes, lista blanca, límites, troceado de botones, búsqueda normalizada, acciones de eliminar/mover, notas de voz, imágenes sintéticas y borrado de temporales. Presupuestos y cobertura en el documento 11.

**Pruebas integrales (`T-14.07`, 2026-12-10).** `AssistantEndToEndTests` arma la cadena completa sin red: `AssistantHostService` real, `TelegramGateway` y `GeminiAssistantModel` reales sobre `HttpMessageHandler` falsos y la base SQLite real. El Telegram falso imita el long polling (`getUpdates` espera hasta que la prueba encola un update), `getFile`, la descarga con `application/octet-stream`, `sendMessage` con botones y `answerCallbackQuery`; el Gemini falso reconoce la operación por la instrucción de sistema y responde con el formato de `generateContent`. Cubre:

| Flujo | Qué verifica |
|---|---|
| Consulta directa | Respuesta con la ruta, en HTML, en menos de 1 s y sin llamar a Gemini; solo se contacta `api.telegram.org` |
| Consulta con sinónimos | Gemini recibe solo la frase (sin datos del inventario), la clave viaja en la cabecera y no en la URL, y se encuentra el artículo con el sinónimo |
| Alta por texto | «Agregá 2 leches en la heladera»: nada se escribe hasta «Guardar»; queda 2 unidades en la heladera |
| Alta por foto | Descarga, saneado (≤ 1600 px antes de salir hacia Google), análisis, destino, confirmación, recorte guardado como foto principal; cancelar no escribe |
| Nota de voz | Transcripción con tipo `audio/*`, «🎙️ Entendí» y el mismo flujo de alta por texto |
| Mover y eliminar | Confirmación por botones; el artículo cambia de lugar o sale del inventario |
| Préstamos (T-14.13) | Prestar, `/prestamos` y devolver: el préstamo se abre y se cierra en la base y el stock vuelve |
| Roles | Un chat vinculado a una cuenta de solo lectura consulta, pero su «Guardar» no escribe nada |
| Presupuestos | 11.ª foto del día rechazada antes de `getFile` y de Gemini; 21.º mensaje del minuto limitado; con `429` permanente se hacen 3 intentos, el usuario ve el motivo y la búsqueda local sigue andando |
| Privacidad | Ni la auditoría ni `telegram.lastsync.json` contienen texto del mensaje, token ni clave |
| Ciclo de vida | El host arranca en menos de 2 s, llama primero a `deleteWebhook` y se detiene limpio |

Al hacerlas apareció un caso sin aviso: si una consulta no tenía coincidencias locales y Gemini fallaba por cuota, red, tiempo, clave o modelo, el bot respondía solo «No encontré …». Ahora agrega «⏳ No pude consultar a Gemini, así que solo busqué el texto tal cual» con el motivo, como pide ADR-023. Una respuesta inválida del modelo no agrega ese aviso.

Se acepta cuando:

- Un usuario autorizado consulta ubicación y stock y recibe la ruta y la cantidad correctas.
- Un usuario no autorizado no obtiene datos.
- Una foto con varios artículos muestra el resumen, permite elegir destino, confirmar y cancelar; al confirmar, los artículos y lotes aparecen en la app; al cancelar, no se escribe nada.
- Un duplicado ofrece sumar al existente antes de crear otro.
- Una frase de alta muestra nombre y destino y no escribe hasta pulsar «Guardar»; después se pueden completar u omitir los seis datos opcionales, y categorías, unidades y campos cerrados se eligen solo con botones, paginados y sin repetidos.
- Eliminar y mover muestran el artículo, la ubicación y el destino, y solo escriben al confirmar; eliminar deja el artículo fuera del inventario como borrado lógico y mover traslada todos los lotes activos.
- Una nota de voz se transcribe y sigue el mismo flujo que el texto, sin superar 1 minuto ni 10 audios por día.
- Las sugerencias de comidas usan solo los alimentos del hogar y no escriben en la base.
- El audio y la foto completa no quedan en disco ni en la base después del flujo; solo se guarda, cifrado, el recorte de cada artículo nuevo (`T-14.12`).
- El bot se detiene al cerrar la app y se reanuda al abrirla; la interfaz nunca se bloquea.
- No hay secretos en el repositorio, los registros ni las pruebas.

### 11.12 Presupuestos de uso y calibración (`T-14.07`)

**Presupuesto de uso por usuario y por día.** Todo mensaje cuenta para los límites, incluidos los botones, las fotos y las notas de voz.

| Recurso | Límite | Dónde se define |
|---|---|---|
| Mensajes | 20 por minuto y 200 por día | `AssistantRateLimiter` |
| Fotos | 10 por día | `AssistantRateLimiter.photos_per_day` |
| Notas de voz | 10 por día, de hasta 1 minuto | `AssistantRateLimiter.audios_per_day`, `AssistantVoiceHandler` |
| Llamadas simultáneas a Gemini | 2 | `GeminiAssistantModelOptions.MaximumConcurrentCalls` |
| Tiempo por llamada a Gemini | 30 s, con 2 reintentos ante `429`/`5xx` | `GeminiAssistantModelOptions` |
| Tokens de salida | 2.048 (intención y audio), 4.096 (comidas), 8.192 (foto) | `GeminiAssistantModel` |

Cuántas llamadas a Gemini consume cada operación:

| Operación | Llamadas | Nota |
|---|---|---|
| Consulta con coincidencia local, comandos, alta por texto, mover, eliminar, préstamos, vencimientos | 0 | Ruta determinista |
| Consulta sin coincidencia local | 1 | Interpretación con sinónimos |
| Foto | 1 | Análisis de visión |
| Nota de voz | 1 o 2 | Transcripción, más una interpretación si resulta ser una consulta sin coincidencia |
| Sugerencias de comidas | 1 | Hasta 80 alimentos, solo nombre, cantidad, unidad y vencimiento |

Con los límites vigentes, un usuario no puede pasar de unas 210 llamadas lógicas por día (200 mensajes con una llamada como máximo, más la transcripción de hasta 10 notas de voz); ante `429` o `5xx` cada llamada puede convertirse en hasta 3 pedidos HTTP. El uso normal de un hogar es de unas decenas. La cuota gratuita de Gemini la fija Google y cambia; se revisa en Google AI Studio para el modelo elegido en Ajustes. Si se agota, el bot avisa el motivo y sigue respondiendo con la búsqueda local y los comandos.

**Parámetros calibrables.** Son los umbrales que deciden qué hace el bot con la salida del modelo y del usuario. Están fijados en código y cubiertos por pruebas; cambiarlos requiere ajustar las pruebas correspondientes.

| Parámetro | Valor | Efecto | Dónde |
|---|---|---|---|
| Confianza mínima de un artículo de la foto | 0,7 | Por debajo el artículo se muestra como «(estimado)» en la vista previa | `AssistantCandidateValidator.confidence_threshold` |
| Cantidad válida | 0,1 a 9.999 | Fuera de rango se rechaza o se pide de nuevo | `AssistantCandidateValidator` |
| Recuadro mínimo de un artículo | 20 (escala 0–1000) | Un recuadro más chico se ignora y no se recorta | `AssistantBoundingBox.minimum_side` |
| Margen del recorte | 6 % | Aire alrededor del artículo en la foto guardada | `SkiaAssistantPhotoSanitizer` |
| Foto enviada a Gemini | 1.600 px, JPEG 85, sin EXIF | Tamaño y privacidad de lo que sale hacia Google | `SkiaAssistantPhotoSanitizer` |
| Coincidencias mostradas | 5 | Botones por consulta, eliminación o movimiento | `AssistantQueryHandler`, `AssistantItemActionHandler` |
| Vida de una operación pendiente | 10 minutos | Después hay que empezar de nuevo | Stores del asistente |
| Ventana de vencimientos por defecto | 7 días (máximo 90) | `/vencimientos` sin número | `AssistantExpiryPlanner` |
| Plazo de préstamo por defecto | 7 días | Fecha propuesta al prestar | `AssistantLoanHandler.default_return_days` |
| Temperatura de Gemini | 0 (intención y audio), 0,1 (foto), 0,7 (comidas) | Estable donde se extraen datos; algo de variedad en las recetas | `GeminiAssistantModel` |

Los prompts de sistema (intención, foto, transcripción y comidas) están en `GeminiAssistantModel` y piden salida JSON con esquema cerrado; la comprobación con el modelo real de T-14.10 confirmó que la foto y el audio llegan con su tipo MIME correcto.

**Calibración con el modelo real (la hace el usuario).** Las pruebas automáticas no llaman a Telegram ni a Gemini y no pueden medir la calidad del modelo. Para calibrar se usa la app con las credenciales propias, desde Ajustes, y se anota el resultado:

1. «Probar conexión» en Ajustes responde «Conexión con Telegram y Gemini correcta».
2. Consultas: tres artículos con nombre exacto, tres con sinónimo («perforadora» para «Taladro») y una frase que no corresponde a nada. Las dos primeras encuentran el artículo; la última responde «No encontré» sin inventar.
3. Fotos: una de un solo producto con etiqueta legible, una de una compra con 4 a 6 productos y una borrosa o con poca luz. Se revisa que los nombres sean breves y en español, que las cantidades sean razonables, que no aparezcan objetos inexistentes y que los recortes guardados encuadren cada artículo. Si muchos artículos bien reconocidos salen como «(estimado)», se puede bajar el umbral de confianza; si los dudosos no se distinguen de los seguros, subirlo. Los artículos inventados se corrigen en el prompt, no con el umbral.
4. Notas de voz: una frase de alta («agregá dos paquetes de fideos en la alacena») y una consulta; «Entendí» debe reproducir la frase.
5. Comidas: `/comidas` con al menos 10 alimentos, uno a punto de vencer; las sugerencias usan lo de la despensa y marcan con ⏰ lo que vence.
6. Tiempos y memoria: la consulta con Gemini tarda menos de 8 s, la foto menos de 20 s hasta la vista previa y, mientras se analiza, el Administrador de tareas no muestra más de 50 MB extra para la app (documento 11, sección 6).

Si algún punto falla, se ajusta el prompt o el umbral en código junto con su prueba y se registra en este apartado con la fecha.

## 12. Documentos relacionados

03 Dominio · 04 Aplicación · 06 Conectividad · 09 Notificaciones · 11 Calidad
