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
| Bandeja del sistema | `H.NotifyIcon.Wpf` (MIT) para mantener el servidor activo al cerrar la ventana |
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

## 4. Búsqueda

1. El usuario escribe; se espera unos 150 ms sin teclear (debounce) y se consulta `SearchItems`.
2. Se despliega la **lista de coincidencias** bajo el buscador (nombre, categoría, ubicación abreviada, cantidad).
3. Al seleccionar un nombre: datos a la derecha, ruta completa (Casa › Cocina › Alacena › Estante 2) y resaltado en la vista central, entrando al nivel correcto del plano.
4. Filtros rápidos: categoría, espacio, «vence pronto», «stock bajo», «prestados».

## 5. Plano 2D (vista aérea) — prioridad alta

Es la vista principal por ser la más simple y útil.

- **Niveles:** el plano muestra los hijos del espacio actual desde arriba: al abrir una casa, sus habitaciones; al entrar en una habitación, sus muebles; al entrar en un mueble, estantes y cajas. Doble clic entra; hay migas de pan para volver.
- **Dibujo:** rectángulos de colores con el nombre; el color lo define el espacio.
- **Edición con el mouse:** arrastrar para mover, tiradores para redimensionar y rotar, imanes a una cuadrícula, zoom con la rueda, desplazamiento con botón central o `Espacio` + arrastre.
- **Artículos:** se arrastran desde el panel o el buscador hacia un espacio del plano (cambia la ubicación), y entre espacios en el propio plano. Dentro de cajas y estantes se muestran como lista o pequeños marcadores.
- **Deshacer y rehacer:** patrón Command (`Ctrl+Z`, `Ctrl+Y`).
- **Escala real** en centímetros; todo se guarda en las coordenadas locales del dominio (documento 03).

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
| Formulario de espacio | Tipo, nombre, medidas, color, foto |
| Préstamos | «Lo que presté», nuevo préstamo, devolución |
| Notificaciones | Bandeja con leer, posponer y descartar |
| Categorías | Crear y definir campos |
| Ajustes | Tema, días de aviso, ruta de datos, respaldo, servidor y Tailscale |
| Historial | Movimientos de un artículo |

## 9. Experiencia de uso

- Atajos: `Ctrl+K` buscar, `Ctrl+N` nuevo artículo, `Ctrl+Shift+N` nuevo espacio, `Supr` eliminar con confirmación, `Ctrl+Z/Y`, `F5` actualizar, `Esc` cerrar.
- Estados vacíos útiles («Todavía no hay espacios: crea tu primera habitación»), mensajes de error entendibles y confirmación en acciones destructivas.
- Accesibilidad: navegación con teclado, contraste suficiente, tamaños de letra escalables.
- Todos los textos en archivos de recursos.

## 10. Rendimiento

Operaciones siempre asíncronas; listas virtualizadas (`VirtualizingStackPanel`); carga bajo demanda por nivel; caché de miniaturas. Objetivos medibles en el documento 11.

## 11. Documentos relacionados

03 Dominio · 04 Aplicación · 06 API · 09 Notificaciones · 11 Calidad
