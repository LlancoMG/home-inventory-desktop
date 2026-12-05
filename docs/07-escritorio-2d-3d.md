# 07 · Escritorio, plano 2D y vista 3D

*Proyecto Inventario del Hogar · Documento 07 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Describe la aplicación de Windows: tecnología, pantalla principal, plano 2D, vista y editor 3D, y cómo se conectan con la búsqueda. Proyecto: `HomeInventory.Desktop`.

## 2. Tecnología

| Tema | Decisión |
|---|---|
| UI | **WPF** sobre .NET 10 (estable y muy documentada para Windows) |
| Patrón | **MVVM** con `CommunityToolkit.Mvvm` (generadores de código para propiedades y comandos) |
| Inyección y host | `Microsoft.Extensions.Hosting`: el mismo host levanta la interfaz, la API (Kestrel) y las tareas en segundo plano |
| Tema | Claro y oscuro (oscuro por defecto) con diccionarios de recursos; evaluar el tema Fluent incluido en las versiones recientes de WPF |
| Bandeja del sistema | `NotifyIcon` de WinForms (`UseWindowsForms`) sin paquete adicional; mantiene el servidor activo al cerrar la ventana |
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
| Estado: hogar, usuario, servidor activo, version                    |
+--------------------------------------------------------------------+
```

- Buscador siempre arriba; atajo `Ctrl+K` o `Ctrl+F`.
- El árbol de espacios ya no se muestra: todo ocurre en el plano principal de la casa. El buscador, el plano y la vista 3D seleccionan espacios sin abrir subplanos de habitación ni de mueble. El panel izquierdo contiene la paleta de herramientas del plano 2D (seleccionar, crear rectángulo, óvalo o polígono, colocar puertas, dibujar paredes y ajustar la vista).
- El panel derecho se pliega para ganar espacio y recuerda su estado.
- Al elegir un resultado de búsqueda: el panel derecho muestra datos y foto, y el plano principal resalta en dorado el mueble contenedor, sin cambiar de nivel ni entrar a su interior.

### 3.1 Bandeja y servidor local

En `T-5.05` la app hospeda la API dentro del mismo proceso. Al cerrar la ventana con la X no se termina la aplicación: se oculta y sigue en la bandeja del sistema, de modo que el celular puede seguir conectándose. La primera vez se muestra un globo avisando que el servidor continúa activo.

- El menú de la bandeja ofrece **Abrir** (vuelve a mostrar la ventana, también con doble clic) y **Salir** (detiene Kestrel y cierra la aplicación).
- La barra de estado inferior muestra el estado del servidor local y el puerto (`Servidor local activo en el puerto 5080.`) o `no disponible` si no pudo arrancar.
- Si el icono de bandeja no se puede crear, la ventana se cierra normalmente y la app termina, para no quedar oculta sin forma de recuperarla.
- El puerto se cambia con `HOMEINVENTORY_API_PORT`; por defecto es 5080.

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
- Los artículos se muestran como marcadores pequeños dentro de su contenedor (opcional, desactivable).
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

- `GetSpaceItemCountsHandler` (capa de aplicación) cuenta **artículos distintos** con al menos un lote activo y cantidad mayor que cero, agrupados por espacio. Acepta una lista opcional de ids; una lista vacía no consulta nada. Es una consulta interna del escritorio: **no** se expone en la API ni cambia `contract/openapi.json`.
- `Scene3DItemMarkerPlanner` distribuye los marcadores en una rejilla centrada sobre la cara superior de cada caja, rotada con el espacio y elevada 1 cm para que no queden ocultos por las paredes. Se dibujan como máximo **9 cubos dorados de 4 cm** por contenedor; el total real aparece al seleccionarlo.
- `Scene3DViewModel` recibe `item_counts`, expone `Markers`, `HasItemMarkers`, `ItemCountFor(id)` y el interruptor `ShowItemMarkers`. Los artículos guardados directamente en el espacio visto se mapean al piso (`Guid.Empty`) y `SelectionText` agrega «· N artículo(s)».
- `Scene3DView` construye los marcadores aparte de las cajas, así la casilla **Artículos** los oculta o muestra sin recargar la escena ni perder la selección.
- `MainViewModel.OpenScene3DCommand` pasa a `AsyncRelayCommand`: carga los conteos al entrar a 3D y al navegar con la vista activa. Si la consulta falla, la escena queda visible sin marcadores. `Scene3DWindow` acepta los conteos como parámetro opcional.
- Cobertura: `Scene3DItemMarkerPlanner`, `Scene3DItemMarker`, `Scene3DVisualBuilder`, `Scene3DViewModel` y `GetSpaceItemCounts` al 100 %; `Scene3DView` 95,5 % de líneas y 82,4 % de ramas. La suite queda en **308 pruebas Desktop** y **893** en total (Domain 512 · API 73 · Desktop 308).

En `T-9.10` (2026-11-18) la vista 3D estrena navegación de cámara y un fondo arquitectónico:

- La **órbita usa el botón izquierdo** (`RotateGesture = MouseAction.LeftClick`); como el clic de selección ya exigía ≤ 4 px de movimiento, arrastrar para girar no cambia la selección. Los ejes de coordenadas y el **ViewCube quedan ocultos** (`ShowCoordinateSystem` y `ShowViewCube` en `False`).
- `Scene3DCameraNavigator` concentra el desplazamiento por teclado: `W`/`S` avanzan y retroceden sobre el piso, `A`/`D` se mueven a los lados y `Q`/`E` orbitan la cámara alrededor del objetivo (desde la corrección del 2026-11-21). `Scene3DCameraMotion` convierte las teclas mantenidas en movimiento continuo a 220 cm/s y 80°/s, con `Mayús` como multiplicador y una rampa de arranque y frenada de 0,09 s aplicada por un temporizador de 16 ms; así no depende del autorepeat del sistema y no da saltos. La altura del ojo nunca baja de 10 cm sobre el suelo. El objetivo se mueve con la cámara para conservar el ángulo de visión y los movimientos horizontales ignoran la inclinación.
- `Scene3DView` toma el foco del teclado al entrar en 3D y al hacer clic en el visor. Antes de mover con el teclado copia la cámara real del visor al modelo, así la órbita del mouse y las teclas se combinan sin saltos. La vista ahora escucha los cambios de `Camera` del modelo, de modo que `Q`/`E`, «Restablecer vista» y el centrado también actualizan el `PerspectiveCamera`; al perder el foco o al desactivarse la ventana se sueltan las teclas mantenidas para no dejar la cámara derivando.
- `Scene3DWallPlanner` agrega **dos paredes traseras de referencia** de 4 cm de grosor sobre los bordes lejanos del piso (X/Z mínimos), con la altura del espacio (mínimo 80 cm) y giradas con él. Se dibujan como un único visual agrupado, no son seleccionables, no generan marcadores y no alteran el encuadre ni el piso. Las paredes y puertas editables y persistentes llegan en `T-9.11`.
- La pista inferior resume los controles: botón izquierdo para orbitar, `WASD`, `Q`/`E` para girar, rueda para acercar, clic para seleccionar y doble clic para volar.
- Cobertura: `Scene3DWallPlanner` y `Scene3DViewModel` al 100 %, `Scene3DCameraNavigator` 91,0 % de líneas y 93,3 % de ramas, `Scene3DView` 96,0 % de líneas y 78,4 % de ramas. La suite queda en **400 pruebas Desktop** y **1.000** en total (Domain 527 · API 73 · Desktop 400).

En `T-9.11` (2026-11-18) las paredes y puertas del espacio visto se guardan y se dibujan en 2D y 3D:

- **Dominio:** `SpaceWall` guarda inicio y fin en XZ, grosor, altura y orden; `SpaceDoor` pertenece a una pared y guarda el desplazamiento desde su inicio, el ancho y el alto. `SpaceOpeningRules` comparte las longitudes válidas y la tolerancia de 0,01 cm, y una puerta no puede salir de su pared.
- **Persistencia aditiva:** la migración `20261119014511_AddSpaceOpenings` agrega `space_walls` y `space_doors` (decimales como texto, filtro por hogar y borrado en cascada) sin tocar tablas existentes. No cambia `contract/openapi.json`: son consultas internas del escritorio.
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

- **Sin parpadeo por caras coplanares:** además de los pisos interiores, las caras laterales de las habitaciones se separan 0,1 cm de su borde lógico, de modo que dos habitaciones contiguas (o una habitación y el piso del nivel) no comparten plano. Los tramos de pared se hunden 0,5 cm en el piso, el dintel se solapa con la hoja y la hoja sobresale 0,5 cm del hueco. La cámara usa planos de recorte de 5 y 100.000 cm en lugar de 1 y 1.000.000, lo que reparte mejor la precisión del búfer de profundidad.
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

## 7. Editor 3D

La selección de un mueble en la vista 3D habilita el inspector lateral: las tres dimensiones se editan en milímetros y, por defecto, mantienen las proporciones. Junto a esos controles se muestra el mismo detalle del plano, con nombre, tipo, descripción, dimensiones, subespacios, lotes y acciones para editar, crear subespacios, agregar artículos o eliminar. Así se puede administrar el contenido del mueble sin perder la selección 3D. El giro permitido es alrededor del eje Y. El candado bloquea cualquier cambio de posición, sin impedir la escala o el giro. La selección permanece activa después de guardar y recargar los cambios.

El arrastre sobre el suelo modifica X/Z, se detiene ante las paredes, desliza a lo largo de ellas y se imanta al suelo y a las paredes próximas. La flecha superior, `Mayús` + arrastre y el campo de distancia al suelo mueven el mueble en Y sin volver a pegarlo al suelo durante movimientos pequeños; estos controles permiten atravesar paredes, pero nunca dejan que el objeto quede bajo el suelo. Las dimensiones, la posición y el giro se persisten al confirmar y al recargar la escena. `Ctrl+Z` y `Ctrl+Y`, y los botones de deshacer/rehacer, comparten el historial entre los cambios del plano 2D y del editor 3D.

Las paredes interiores sin un lado exterior definido también se recortan desde el lado de la cámara. Las hojas de las puertas permanecen visibles desde ambos lados, y la cara de habitación que quedaría detrás de una puerta se omite.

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
| Ajustes | Tema, idioma y unidad por defecto; días de aviso, ruta de datos, respaldo, servidor y Tailscale (pendientes) |
| Historial | Movimientos de un artículo |

En `T-4.03` se implementaron `LoginWindow`, `RegisterWindow` y `ChangePasswordWindow`, junto con `SessionService`. El inicio de sesión es obligatorio al arrancar y el botón «Cuenta» de la barra superior abre el cambio de contraseña.

En `T-4.05` el botón de ajustes (⚙) abre `PreferencesWindow`, donde se eligen tema, idioma (por ahora `es`) y unidad por defecto. El tema también se puede cambiar desde el botón de la barra superior; ambos caminos guardan la preferencia de la cuenta y la aplican al volver a iniciar sesión.

En `T-8.02` el botón «Préstamos» de la barra superior abre `LoansWindow` («Lo que presté»). La ventana lista los préstamos con estado vigente, vencido o devuelto y filtros por estado; permite prestar un lote indicando contacto, cantidad, fecha prevista y notas; crear contactos en línea; y devolver el préstamo seleccionado eligiendo el espacio destino. Al cerrar, si hubo cambios, la pantalla principal refresca el árbol y el stock. Las consultas de apoyo `ListContacts` y `ListLendableLots` viven en la capa de aplicación.

En `T-8.07` la barra superior incorpora una campana con el contador de avisos sin leer, que abre `NotificationsWindow`. La ventana lista los avisos ordenados por severidad y fecha con etiquetas de tipo y estado; permite marcar uno como leído, marcar todos, posponerlo 1, 3 o 7 días y descartarlo. El contador se actualiza al iniciar la app, al pulsar «Actualizar» y al cerrar la ventana. Al cerrar, si hubo cambios, la pantalla principal refresca el contador.

## 9. Experiencia de uso

- Atajos: `Ctrl+K` buscar, `Ctrl+N` nuevo artículo, `Ctrl+Shift+N` nuevo espacio, `Supr` eliminar con confirmación, `Ctrl+Z/Y`, `F5` actualizar, `Esc` cerrar. En el plano 2D: `WASD` desplaza, `Q`/`E` giran la vista, `F` ajusta la vista, `V`/`R`/`O`/`P` eligen herramienta, `M` activa Paredes y `Mayús+P` la herramienta de puertas. Con Paredes, `Esc` cancela la cadena; con Rectángulo, Óvalo o Polígono, `Esc` descarta el borrador.
- Estados vacíos útiles («Todavía no hay espacios: crea tu primera habitación»), mensajes de error entendibles y confirmación en acciones destructivas.
- Accesibilidad: navegación con teclado, contraste suficiente, tamaños de letra escalables.
- Todos los textos en archivos de recursos.

## 10. Rendimiento

Operaciones siempre asíncronas; listas virtualizadas (`VirtualizingStackPanel`); carga bajo demanda por nivel; caché de miniaturas. Objetivos medibles en el documento 11.

## 11. Documentos relacionados

03 Dominio · 04 Aplicación · 06 API · 09 Notificaciones · 11 Calidad
