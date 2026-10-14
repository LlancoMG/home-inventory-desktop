# 01 · Requisitos y funcionalidades

*Proyecto Inventario del Hogar · Documento 01 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Propósito

Define **qué** debe hacer la aplicación. Cada requisito tiene un ID para poder referenciarlo desde las tareas del plan (documento 13).

Prioridades (MoSCoW): **M** = imprescindible para la v1 · **S** = importante · **C** = deseable · **W** = fuera de alcance por ahora.

## 2. Contexto de uso

- Hasta **5 cuentas** por hogar; uso personal y familiar.
- Un **PC con Windows** (cliente principal y servidor) y un **celular Android** (carga y consulta).
- Se inventariaría principalmente **comida** y **objetos importantes de uso poco frecuente** (para saber dónde están).
- Datos poco sensibles hoy, pero se deja la base lista (cifrado desde el inicio) por si el proyecto se comercializa.
- Todo gratuito: sin servicios ni paquetes de pago.

## 3. Requisitos funcionales

### 3.1 Espacios

| ID | Requisito | Prio |
|---|---|---|
| RF-01 | Jerarquía fija: Casa → Habitación → Mueble → Estante → Caja, con reglas de qué puede contener qué | M |
| RF-02 | Crear, editar, renombrar, mover y eliminar (lógico) espacios; al mover un espacio, su contenido se mueve con él | M |
| RF-03 | Cada espacio tiene dimensiones, posición, rotación y color | M |
| RF-04 | Foto de referencia opcional por espacio | S |

### 3.2 Artículos, categorías y stock

| ID | Requisito | Prio |
|---|---|---|
| RF-10 | Alta de artículo con categoría, nombre, descripción, cantidad, unidad de medida, ubicación y foto | M |
| RF-11 | Datos extra según la categoría (ejemplos: comida con marca, código de barras y vencimiento; ropa con talla y temporada; objetos con valor, número de serie y garantía) | M |
| RF-12 | Categorías iniciales: Comida, Ropa, Objetos importantes, Herramientas, Documentos, Electrónica, Otros. El usuario puede crear categorías y definir sus campos | S |
| RF-13 | Lotes: un mismo artículo con varias cantidades y vencimientos distintos | M |
| RF-14 | Stock mínimo por artículo | M |
| RF-15 | Movimientos con historial: entrada, salida, traslado y ajuste | M |
| RF-16 | Mover artículos entre espacios desde formulario, árbol o arrastrando en el plano | M |
| RF-17 | Etiquetas y notas libres | S |
| RF-18 | Todo artículo puede tener una foto de referencia (una principal, más adicionales) | M |
| RF-19 | Precio de compra, fecha de compra y garantía opcionales | S |

### 3.3 Búsqueda

| ID | Requisito | Prio |
|---|---|---|
| RF-20 | Buscador fijo en la barra superior que lista todas las coincidencias; filtros por categoría, espacio y estado | M |
| RF-21 | Al elegir un resultado se muestran sus datos a la derecha y su ubicación (ruta de espacios) resaltada en el plano | M |
| RF-22 | Búsqueda tolerante a tildes, mayúsculas y errores leves | S |

### 3.4 Préstamos

| ID | Requisito | Prio |
|---|---|---|
| RF-30 | Registrar a quién se prestó un artículo, cuándo y fecha prevista de devolución | S |
| RF-31 | Apartado «Lo que presté» con estado y acción de devolver | S |

### 3.5 Notificaciones (solo dentro de la app)

| ID | Requisito | Prio |
|---|---|---|
| RF-40 | Aviso de vencimiento próximo: 14 días por defecto, configurable por hogar, categoría y artículo | M |
| RF-41 | Aviso de stock bajo o agotándose | M |
| RF-42 | Aviso de garantía por vencer | S |
| RF-43 | Aviso de préstamo sin devolver | S |
| RF-44 | Aviso de cambios hechos por otro usuario | S |
| RF-45 | Centro de notificaciones: leer, posponer y descartar | M |

### 3.5 bis Cuentas

| ID | Requisito | Prio |
|---|---|---|
| RF-50 | Registro e inicio de sesión con usuario y contraseña; hasta 5 cuentas por hogar | M |
| RF-51 | Roles: Administrador, Editor y Solo lectura | C |
| RF-52 | Autoría: saber quién hizo cada cambio | S |

### 3.6 Vistas y experiencia

| ID | Requisito | Prio |
|---|---|---|
| RF-60 | Plano 2D (vista aérea) editable con el mouse | M |
| RF-61 | Vista 3D minimalista con cuadros y colores | S |
| RF-62 | Editor 3D: mover espacios y artículos libremente con el mouse | S |
| RF-63 | Paneles laterales izquierdo y derecho minimizables; buscador y herramientas arriba; plano al centro | M |
| RF-64 | Tema oscuro por defecto y tema claro seleccionable | M |
| RF-65 | Atajos de teclado para las acciones frecuentes | S |

### 3.7 Móvil (Android)

| ID | Requisito | Prio |
|---|---|---|
| RF-70 | Iniciar sesión, buscar, ver detalle, alta y edición, ajustar stock y tomar fotos | M |
| RF-71 | Escaneo de código de barras (solo móvil) con autocompletado desde Open Food Facts | S |
| RF-72 | Si la PC no está disponible, mostrar un mensaje de error claro | M |
| RF-73 | Modo sin conexión con sincronización posterior; los conflictos se resuelven preguntando al usuario | C |
| RF-74 | Vista 3D en el móvil | W |

### 3.8 Futuro

| ID | Requisito | Prio |
|---|---|---|
| RF-90 | Funciones de IA (búsqueda en lenguaje natural, sugerencia de categoría, reconocimiento por foto) | C |
| RF-91 | Exportar e importar datos (CSV, JSON) y reportes en PDF | W |
| RF-92 | Despliegue en la nube y multihogar | W |

## 4. Requisitos no funcionales

| ID | Requisito |
|---|---|
| RNF-01 | **Rendimiento:** ver presupuestos en el documento 11 (búsqueda y plano fluidos; nunca más de 1 minuto en ninguna operación) |
| RNF-02 | **Seguridad:** base de datos y fotos cifradas desde el inicio; contraseñas con hash seguro |
| RNF-03 | **Calidad:** cobertura mínima de pruebas del 80 % en lógica, casos de uso y lógica de interfaz |
| RNF-04 | **Mantenibilidad:** capas separadas, nombres descriptivos, documentación al día |
| RNF-05 | **Escalabilidad:** modelo preparado para varios hogares, PostgreSQL y servidor en la nube |
| RNF-06 | **Costo cero:** solo herramientas y paquetes gratuitos |
| RNF-07 | **Plataformas:** Windows 10/11 x64 y Android 7 o superior (verificar el mínimo al iniciar el móvil) |
| RNF-08 | **Idioma:** interfaz en español, preparada para otros idiomas (archivos de recursos) |
| RNF-09 | **Usabilidad:** pocas pantallas, buscador siempre visible, mensajes de error entendibles |
| RNF-10 | **Observabilidad:** registros estructurados locales, sin telemetría hacia terceros |

## 5. Fuera de alcance inicial

Notificaciones push, correo o Telegram; exportación e importación; reportes PDF; despliegue en la nube; vista 3D en el móvil; aplicaciones para iPhone.

## 6. Criterios de aceptación por hito

- **M1, escritorio funcional:** se pueden crear espacios y artículos con lotes y fotos, buscar y ver la ubicación en el árbol.
- **M2, PC y celular:** desde el celular se inicia sesión, se busca y se da de alta un artículo con foto y código de barras; si la PC está apagada se informa el error.
- **M3, plano y alertas:** el plano 2D es editable y las alertas de vencimiento, stock y préstamos aparecen en la app.
- **M4, 3D:** vista y edición 3D de espacios.
- **M5, v1.0:** seguridad reforzada, respaldos probados, rendimiento medido e instalador.

## 7. Documentos relacionados

00 Índice · 02 Arquitectura · 03 Dominio · 13 Planificación
