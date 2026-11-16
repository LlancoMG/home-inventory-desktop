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
| 3D | `HelixToolkit.Wpf` (verificar la versión vigente y la compatibilidad con .NET 10) |
| Pruebas | ViewModels con xUnit; pruebas de humo de la ventana con FlaUI |

Si Avalonia fuera necesaria en el futuro (Linux o macOS), los ViewModels y la capa de aplicación se reutilizan; solo se rehacen las vistas.

## 3. Pantalla principal

```text
+--------------------------------------------------------------------+
| [Buscador........................]  + Agregar  Notif(3)  Cuenta  Tema |
+--------------+----------------------------------+------------------+
| PANEL IZQ.   |                                  |  PANEL DERECHO   |
| Arbol de     |      PLANO 2D  /  VISTA 3D       |  Datos del       |
| espacios,    |      (centro de la pantalla)     |  articulo o      |
| filtros      |                                  |  espacio         |
| (minimizable)|                                  |  (minimizable)   |
+--------------+----------------------------------+------------------+
| Estado: hogar, usuario, servidor activo, version                    |
+--------------------------------------------------------------------+
```

- Buscador siempre arriba; atajo `Ctrl+K` o `Ctrl+F`.
- Los dos paneles laterales se pliegan para ganar espacio y recuerdan su estado.
- Al elegir un resultado de búsqueda: el panel derecho muestra datos y foto, y el plano resalta la ubicación.

### 3.1 Bandeja y servidor local

En `T-5.05` la app hospeda la API dentro del mismo proceso. Al cerrar la ventana con la X no se termina la aplicación: se oculta y sigue en la bandeja del sistema, de modo que el celular puede seguir conectándose. La primera vez se muestra un globo avisando que el servidor continúa activo.

- El menú de la bandeja ofrece **Abrir** (vuelve a mostrar la ventana, también con doble clic) y **Salir** (detiene Kestrel y cierra la aplicación).
- La barra de estado inferior muestra el estado del servidor local y el puerto (`Servidor local activo en el puerto 5080.`) o `no disponible` si no pudo arrancar.
- Si el icono de bandeja no se puede crear, la ventana se cierra normalmente y la app termina, para no quedar oculta sin forma de recuperarla.
- El puerto se cambia con `HOMEINVENTORY_API_PORT`; por defecto es 5080.

## 4. Búsqueda

1. El usuario escribe; se espera unos 150 ms sin teclear (debounce) y se consulta `SearchItems`.
2. Se despliega la **lista de coincidencias** bajo el buscador (nombre, categoría, ubicación abreviada, cantidad).
3. Al seleccionar un nombre: datos a la derecha, ruta completa (Casa › Cocina › Alacena › Estante 2) y resaltado en la vista central, entrando al nivel correcto del plano.
4. Filtros rápidos: categoría, espacio, «vence pronto», «stock bajo», «prestados».

## 5. Plano 2D (vista aérea) — prioridad alta

Es la vista principal por ser la más simple y útil.

- **Niveles:** el plano muestra los hijos del espacio actual desde arriba: al abrir una casa, sus habitaciones; al entrar en una habitación, sus muebles; al entrar en un mueble, estantes y cajas. Doble clic entra; hay migas de pan para volver.
- **Dibujo:** cada espacio usa un **rectángulo, un óvalo o un polígono libre** de su color con el nombre; el color y la figura los define el espacio.
- **Edición con el mouse:** arrastrar para mover, tiradores para redimensionar y rotar, imanes a una cuadrícula y a los bordes de los espacios vecinos, zoom con la rueda, desplazamiento con botón central o `Espacio` + arrastre. El clic derecho sobre el plano crea un espacio en ese punto.
- **Artículos:** se arrastran desde el panel o el buscador hacia un espacio del plano (cambia la ubicación), y entre espacios en el propio plano. Dentro de cajas y estantes se muestran como lista o pequeños marcadores.
- **Deshacer y rehacer:** patrón Command (`Ctrl+Z`, `Ctrl+Y`).
- **Escala real** en centímetros; todo se guarda en centímetros y las posiciones y tamaños se respetan tal cual al volver a abrir la aplicación (documento 03).

En `T-7.01` (2026-11-08) el lienzo incorpora una **cuadrícula adaptativa** (paso de 10 a 2000 cm según el zoom, con líneas principales cada cinco pasos), una **barra de escala en centímetros** y el **paneo** con botón central o `Espacio` + arrastre. El zoom con `Ctrl` + rueda, con los botones o con «100 %» va del 25 % al 300 % y se ancla al cursor; el lienzo conserva la escala real del dominio (0,4 px por cm al 100 %).

En `T-7.02` (2026-11-10) cada subespacio del nivel se dibuja con su **color** y sus **etiquetas**. El color se normaliza; si viene vacío o mal formado se usa el color sugerido para el tipo de espacio. El texto de la etiqueta pasa a claro u oscuro según la luminosidad del fondo y las líneas secundarias (tipo y medidas) se ocultan cuando el rectángulo es pequeño. El encabezado del plano indica de qué espacio son los subespacios y el nombre accesible y el tooltip incluyen tipo y medidas.

En `T-7.03` (2026-11-10) el plano permite **seleccionar** un subespacio (borde resaltado y estado con su posición) y **arrastrarlo** con el mouse. El movimiento se imanta a la cuadrícula visible; con `Alt` se mueve sin imán. Al soltar, las coordenadas se guardan en las unidades del dominio con control de versión; si el espacio cambió mientras tanto, el arrastre se revierte y se avisa. Un clic en el lienzo vacío quita la selección y el doble clic sigue entrando al espacio.

En `T-7.04` (2026-11-10) el espacio seleccionado muestra **cuatro tiradores de esquina y uno de giro**. Al arrastrar una esquina se redimensiona manteniendo fija la esquina opuesta, incluso si el espacio está girado; con `Alt` no se imanta a la cuadrícula y el tamaño mínimo es de 10 cm. El tirador superior gira en pasos de 15° en sentido horario, sin saltos al empezar. Medidas, posición y giro se guardan juntos al soltar, con el mismo control de versión y reversión que el arrastre.

En `T-7.05` (2026-11-10) la **navegación jerárquica** queda completa: un doble clic sobre un subespacio entra en él y reconstruye el plano con sus hijos. Las **migas de pan** muestran la ruta completa desde la casa, marcan el nivel actual como texto no clicable y permiten volver a cualquier ancestro con un clic; si la ruta es larga, se desplazan en horizontal. También se sube un nivel con el botón «Subir», con `Alt` + `←` o con `Retroceso` (salvo mientras se escribe en un cuadro de texto).

En `T-7.06` (2026-11-11) se pueden **mover artículos arrastrándolos** desde la lista «Contenido del espacio» o desde el buscador hasta un subespacio del plano. El resultado del buscador incluye un tirador «⠿» que inicia el arrastre sin seleccionar la fila, de modo que el panel no se cierre antes de soltar. Mientras se arrastra, el espacio compatible (habitación, mueble, estante o caja) se resalta en verde; al soltar se confirma el movimiento, se trasladan todos los lotes activos del artículo y se recargan los datos sin cambiar el nivel que se está viendo. La casa, que solo agrupa la jerarquía, rechaza el arrastre.

En `T-7.07` (2026-11-11) al elegir un **resultado de búsqueda** el plano se sitúa en el nivel padre del espacio que contiene el artículo y **resalta ese espacio con un borde azul**. Si el artículo está directamente en una habitación, se sube al nivel de la casa; si está en un mueble, se muestra la habitación con el mueble resaltado. El resaltado desaparece al navegar a otro espacio, al borrar la búsqueda o al mover el artículo.

En `T-7.08` (2026-11-11) los cambios de diseño del plano se pueden **deshacer y rehacer** con `Ctrl+Z` y `Ctrl+Y` (o `Ctrl+Mayús+Z`), o con los botones «↶» y «↷». Cada movimiento, redimensionado o giro guardado añade un comando a una pila de hasta 50 pasos; deshacer y rehacer guardan el diseño en la base de datos con el control de versión habitual. La pila se limpia al cambiar de nivel, y los atajos se ignoran mientras se escribe en un cuadro de texto. La misma pila se reutilizará en el editor 3D.

En `T-7.09` (2026-11-12) el plano pierde los **bordes redondeados** y cada espacio se dibuja con la figura elegida: **rectángulo, óvalo o polígono libre**. El formulario de espacio añade la sección «Forma en el plano»: el polígono se dibuja con clics sobre una cuadrícula y sus puntos se guardan normalizados (0 a 1), de modo que la figura conserva la forma al cambiar el tamaño o el zoom. La figura se guarda en las columnas `ShapeKind` y `ShapePoints` del espacio mediante una migración aditiva y viaja en el contrato y en los DTO de la API. Las bases creadas antes de existir la figura conservan sus espacios: si el texto guardado está vacío o no se reconoce, se dibujan como rectángulo.

En `T-7.10` (2026-11-12) los espacios se pueden **unir**: al arrastrar uno, sus bordes se pegan al borde más cercano de los espacios vecinos cuando están a menos de 12 cm; con `Alt` se mueve sin imán. El **clic derecho** sobre el plano abre un menú para crear un rectángulo, un óvalo o un polígono en el punto señalado; la posición sugerida se pega también a los vecinos antes de abrir el formulario. Los espacios anidados no participan del imán.

En `T-7.11` (2026-11-12) la **vista general muestra los espacios dentro de espacios** con su posición relativa, atenuados y con borde discontinuo, sin permitir arrastrarlos desde el nivel superior. Al entrar en un espacio se dibuja el **contorno del espacio padre** con su figura y tamaño reales para ubicar a sus hijos. El plano ya no reordena ni convierte unidades: las posiciones y los tamaños se guardan siempre en centímetros y sobreviven al reinicio. Al acercar o alejar el zoom se conserva la proporción de cada figura. Los lotes agotados se conservan como historial, pero dejan de aparecer en el espacio de origen cuando el artículo se mueve.

## 6. Vista 3D

- Misma información del dominio, dibujada como **cajas de colores** minimalistas (cada espacio es un prisma con sus medidas). Sin texturas ni modelos importados.
- Cámara orbital con mouse; selección por clic; resaltado del resultado de búsqueda y **vuelo de cámara** hasta él.
- Alternar 2D/3D desde la barra superior del área central.
- Los artículos se muestran como marcadores pequeños dentro de su contenedor (opcional, desactivable).
- Rendimiento: geometrías simples compartidas, sin sombras costosas, y solo se dibuja el nivel visible cuando hay muchos espacios.

## 7. Editor 3D

- Arrastrar espacios con el mouse sobre el plano de suelo (ejes X y Z); eje vertical con una tecla modificadora.
- Manipuladores para rotar y redimensionar; imanes y límites dentro del espacio padre; colisiones simples entre hermanos.
- Arrastrar artículos de un contenedor a otro (casa, caja, estante o mueble).
- Mismas operaciones y misma pila de deshacer que el plano 2D.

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

## 9. Experiencia de uso

- Atajos: `Ctrl+K` buscar, `Ctrl+N` nuevo artículo, `Ctrl+Shift+N` nuevo espacio, `Supr` eliminar con confirmación, `Ctrl+Z/Y`, `F5` actualizar, `Esc` cerrar.
- Estados vacíos útiles («Todavía no hay espacios: crea tu primera habitación»), mensajes de error entendibles y confirmación en acciones destructivas.
- Accesibilidad: navegación con teclado, contraste suficiente, tamaños de letra escalables.
- Todos los textos en archivos de recursos.

## 10. Rendimiento

Operaciones siempre asíncronas; listas virtualizadas (`VirtualizingStackPanel`); carga bajo demanda por nivel; caché de miniaturas. Objetivos medibles en el documento 11.

## 11. Documentos relacionados

03 Dominio · 04 Aplicación · 06 API · 09 Notificaciones · 11 Calidad
