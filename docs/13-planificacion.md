# 13 · Planificación y lista de tareas

*Proyecto Inventario del Hogar · Documento 13 de 15 · v0.1 · 13 de octubre de 2026*

## 1. Cómo usar este documento

- Cada tarea tiene un **ID** (`T-fase.número`), una **estimación en horas** (incluye el tiempo de aprender lo necesario, porque no hay experiencia previa), una **prioridad** (M imprescindible, S importante, C deseable) y un **agente sugerido** (Claude, Copilot o Simple, según el documento 14).
- Se trabaja **una tarea por vez**, de arriba hacia abajo. Al terminarla (con pruebas y documentación) se marca la casilla y se agrega la fecha: `- [x] **T-1.01** ... (2026-11-03)`.
- Los agentes marcan las casillas solo después de cumplir la definición de terminado.

**Nota (2026-12-09):** las fases F5, F6 y F13 y el hito M2/M6 se retiraron con ADR-024; el celular se usa solo mediante el bot de Telegram (F14). T-0.10 conserva su marca histórica, aunque este checkout no versiona la configuración de hooks mencionada por la tarea.

## 2. Resumen de fases

| Fase | Nombre | Horas | Hito |
|---|---|---|---|
| F0 | Preparación y aprendizaje | 39 | M1 |
| F1 | Dominio y datos | 47 | M1 |
| F2 | Casos de uso | 49 | M1 |
| F3 | Escritorio base | 61 | M1 |
| F4 | Cuentas y hogar | 23 | M2 |
| F5 | API y conectividad (retirada) | 43 | M2 |
| F6 | Móvil Android (MVP, retirada) | 73 | M2 |
| F7 | Plano 2D | 48 | M3 |
| F8 | Préstamos y notificaciones | 50 | M3 |
| F9 | Vista 3D | 32 | M4 |
| F10 | Editor 3D | 34 | M4 |
| F11 | Seguridad y respaldo | 42 | M5 |
| F12 | Calidad, rendimiento y publicación | 30 | M5 |
| F13 | Móvil sin conexión (retirada) | — | — |
| F14 | Asistente con Telegram y Gemini (opcional) | 68 | — |
| F15 | Futuro (sin estimar) | — | — |

## 3. Hitos y calendario estimado

Los tiempos suponen que las horas indicadas (mínimo 2 y máximo 6) son **por semana**. Si fueran por día, el calendario se reduce unas 5 a 7 veces.

| Hito | Qué se logra | Horas acumuladas | Semanas a 2 h | Semanas a 4 h | Semanas a 6 h |
|---|---|---|---|---|---|
| M1 | Inventario funcional en la PC (árbol, artículos, lotes, fotos, búsqueda) | 196 | 98 | 49 | 33 |
| M2 | *(retirado con ADR-024)* Cuentas, API y app móvil; hoy el celular usa el bot de Telegram | 335 | 168 | 84 | 56 |
| M3 | Plano 2D editable, préstamos y notificaciones | 433 | 217 | 108 | 72 |
| M4 | Vista y editor 3D | 499 | 250 | 125 | 83 |
| M5 | Versión 1.0: segura, medida y con instalador | 571 | 286 | 143 | 95 |
| M6 | *(retirado con ADR-024: no hay celular sin conexión)* | — | — | — | — |

Lectura honesta: es un proyecto grande para empezar de cero. Para acortarlo se puede recortar el alcance o aumentar las horas. Las estimaciones se recalibran al terminar F1 con el ritmo real.

## 4. Orden y dependencias

F0 → F1 → F2 → F3 → F4 → F7 → F8 → F9 → F10 → F11 → F12 → F14. (F5, F6 y F13 se retiraron con ADR-024.)

- F5 (API) y F6 (móvil) se completaron y luego se retiraron con ADR-024; ninguna fase vigente depende de ellas.
- F7 (plano) necesita F1 (servicio de diseño) y F3 (pantalla base).
- F9 y F10 reutilizan el servicio de diseño y la pila de deshacer de F7.
- F14 es **opcional** y solo necesita F1–F4; no bloquea M5.
- El acceso desde el celular lo cubre F14 (asistente de Telegram); F5, F6 y F13 se retiraron con ADR-024.

## 5. Fases y tareas

### F0 · Preparación y aprendizaje (39 h)

- [x] **T-0.01** Instalar entorno: Visual Studio Community (versión vigente) con cargas .NET de escritorio y MAUI, SDK de .NET 10, Android SDK, Git · 2 h · M · Simple (2026-10-14)
- [x] **T-0.02** Crear los dos repositorios privados, `.gitignore`, rama `main` y README inicial · 1 h · M · Simple (2026-10-14)
- [x] **T-0.03** Aprender C# básico (tipos, colecciones, LINQ, async/await, nulos) con Microsoft Learn; Claude como tutor · 12 h · M · Claude (2026-10-14)
- [x] **T-0.04** Aprender Git y GitHub: ramas, Pull Requests, commits convencionales · 3 h · M · Claude (2026-10-14)
- [x] **T-0.05** Mini-aplicación de práctica WPF con MVVM (lista de tareas) · 8 h · M · Claude (2026-10-14)
- [x] **T-0.06** Mini-aplicación de práctica con EF Core y SQLite · 5 h · M · Claude (2026-10-14)
- [x] **T-0.07** Crear la solución (`HomeInventory.sln`), proyectos, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig` y analizadores · 3 h · M · Claude (2026-10-14)
- [x] **T-0.08** Copiar al repo `AGENTS.md`, `CLAUDE.md`, `copilot-instructions.md` y la carpeta `docs/` · 1 h · M · Simple (2026-10-14)
- [x] **T-0.09** CI mínima en GitHub Actions (compilar y probar) · 2 h · M · Claude (2026-10-14)
- [x] **T-0.10** Hooks locales con Husky.Net: bloquear commits a `main` y validar el formato de commits · 2 h · S · Claude (2026-10-14)

### F1 · Dominio y datos (47 h)

- [x] **T-1.01** Clase base `Entity` (Id Guid v7, hogar, auditoría, `Version`, eliminación lógica) e `IClock` · 3 h · M · Claude (2026-10-14)
- [x] **T-1.02** `Space`, `SpaceType` y reglas RN-01 y RN-02, con pruebas · 5 h · M · Claude (2026-10-14)
- [x] **T-1.03** `Category`, `CategoryField` e `Item` con validaciones · 4 h · M · Copilot (2026-10-14)
- [x] **T-1.04** `StockLot` y `StockMovement` con reglas RN-03 a RN-09, con pruebas · 6 h · M · Claude (2026-10-14)
- [x] **T-1.05** Objetos de valor `Dimensions`, `Position3D`, `Quantity` · 3 h · M · Copilot (2026-10-14)
- [x] **T-1.06** `SpaceLayoutService`: coordenadas locales a absolutas, con pruebas · 4 h · M · Claude (2026-10-14)
- [x] **T-1.07** `AppDbContext`, configuraciones de EF Core, SQLite, filtros globales (eliminados y hogar) y concurrencia por `Version` · 6 h · M · Claude (2026-10-14)
- [x] **T-1.08** Spike: SQLCipher con EF Core y comprobar que FTS5 funciona; decidir alternativa si no · 4 h · M · Claude (2026-10-14)
- [x] **T-1.09** Migración inicial y datos semilla (categorías y campos del sistema) · 3 h · M · Claude (2026-10-14)
- [x] **T-1.10** Gestor de clave de la base: generación, DPAPI y exportación de clave de recuperación · 4 h · M · Claude (2026-10-14)
- [x] **T-1.11** Búsqueda FTS5: tabla virtual, sincronización y consulta con ranking · 5 h · M · Claude (2026-10-14)

### F2 · Casos de uso (49 h)

- [x] **T-2.01** Base de aplicación: `Result`, `Error`, validación, `ICurrentUser`, `IAppDbContext` · 4 h · M · Claude (2026-10-14)
- [x] **T-2.02** Casos de uso de espacios CU-01 a CU-07 · 8 h · M · Claude (2026-10-14)
- [x] **T-2.03** Casos de uso de categorías CU-10 a CU-13 · 4 h · M · Copilot (2026-10-14)
- [x] **T-2.04** Casos de uso de artículos CU-20 a CU-23 (alta con primer lote) · 8 h · M · Claude (2026-10-14)
- [x] **T-2.05** Casos de uso de stock CU-30 a CU-35 (entrada, salida, ajuste, traslado, historial) · 8 h · M · Claude (2026-10-14)
- [x] **T-2.06** Búsqueda CU-40 con filtros y ruta de ubicación · 6 h · M · Claude (2026-10-19)
- [x] **T-2.07** Fotos: almacenamiento cifrado, redimensionado y miniaturas (CU-24) · 8 h · M · Claude (2026-10-28)
- [x] **T-2.08** Generador de datos de prueba (1.000, 10.000 y 50.000 artículos) · 3 h · S · Copilot (2026-10-28)

### F3 · Escritorio base (61 h)

- [x] **T-3.01** Ventana principal con host y DI, tema oscuro/claro y las zonas (barra superior, paneles laterales plegables, centro) · 8 h · M · Claude (2026-10-28)
- [x] **T-3.02** Base MVVM: navegación, mensajería y diálogos · 5 h · M · Claude (2026-10-28)
- [x] **T-3.03** Panel izquierdo: árbol de espacios y filtros · 8 h · M · Claude (2026-10-28)
- [x] **T-3.04** Buscador superior con lista de coincidencias y debounce · 6 h · M · Claude (2026-10-28)
- [x] **T-3.05** Panel derecho: detalle de artículo o espacio, foto y ruta de ubicación · 6 h · M · Copilot (2026-10-28)
- [x] **T-3.06** Formulario de alta y edición de artículo con campos dinámicos por categoría · 10 h · M · Claude (2026-10-28)
- [x] **T-3.07** Gestión de espacios por formulario (crear, editar, mover, eliminar) · 6 h · M · Copilot (2026-10-28)
- [x] **T-3.08** Fotos: seleccionar o arrastrar archivo y visor · 4 h · M · Copilot (2026-10-28)
- [x] **T-3.09** Lotes y ajustes de stock desde la interfaz · 5 h · M · Copilot (2026-10-28)
- [x] **T-3.10** Atajos de teclado, estados vacíos y mensajes de error · 3 h · S · Simple (2026-10-28)
- [x] **T-3.11** Mejora de lotes: quitar unidades y eliminar lotes desde cada fila, y eliminar artículos con stock vaciando sus lotes · 3 h · M · Claude (2026-12-10)

> F3 completada (2026-10-28): los formularios de artículo y espacio incluyen campos dinámicos, edición y traslado de espacios, y fotos con arrastre y visor ampliado.

**Resultado de M1:** se puede usar la app en la PC para organizar y encontrar cosas.

### F4 · Cuentas y hogar (23 h)

- [x] **T-4.01** Identity: usuarios, hash de contraseña y bloqueo por intentos · 6 h · M · Claude (2026-10-28)
- [x] **T-4.02** Hogar y alta de hasta 5 cuentas (límite configurable) · 4 h · M · Claude (2026-10-28)
- [x] **T-4.03** Pantallas de inicio de sesión, registro y cambio de contraseña · 6 h · M · Copilot (2026-10-28)
- [x] **T-4.04** `ICurrentUser` real y autoría de cada cambio · 4 h · M · Claude (2026-10-28)
- [x] **T-4.05** Preferencias de usuario (tema, valores por defecto) · 3 h · S · Copilot (2026-10-28)

### F5 · API y conectividad (retirada)

Las tareas T-5.01 a T-5.09 (API con Minimal APIs, JWT con refresco, endpoints, fotos por HTTP, Kestrel dentro del escritorio, `ETag`, guía de Tailscale, pruebas de integración y exportación de `openapi.json`) se completaron entre el 2026-10-28 y el 2026-11-15. El 2026-12-09 se retiraron junto con el cliente móvil (ADR-024). Del trabajo de T-5.05 se conserva el icono en la bandeja del sistema; la evaluación de alertas pasó a `AlertEvaluationService` en el escritorio.

### F6 · Móvil Android MVP (retirada)

Las tareas T-6.01 a T-6.12 se completaron entre el 2026-11-01 y el 2026-11-08 en el repositorio `home-inventory-mobile`. El 2026-12-09 el cliente móvil se retiró y el bot de Telegram (F14) lo reemplaza (ADR-024). El detalle histórico queda en el historial de Git de este documento.

### F7 · Plano 2D (48 h)

- [x] **T-7.01** Lienzo 2D con zoom, desplazamiento, cuadrícula y escala en centímetros · 8 h · M · Claude (2026-11-08)
- [x] **T-7.02** Dibujo de espacios por nivel, con colores y etiquetas · 8 h · M · Claude (2026-11-10)
- [x] **T-7.03** Selección y arrastre con mouse e imanes a la cuadrícula · 8 h · M · Claude (2026-11-10)
- [x] **T-7.04** Redimensionar y rotar con tiradores · 6 h · M · Claude (2026-11-10)
- [x] **T-7.05** Navegación jerárquica (doble clic) y migas de pan · 4 h · M · Copilot (2026-11-10)
- [x] **T-7.06** Mover artículos entre espacios arrastrando desde panel o plano · 6 h · M · Claude (2026-11-11)
- [x] **T-7.07** Resaltado del resultado de búsqueda en el plano · 3 h · M · Copilot (2026-11-11)
- [x] **T-7.08** Deshacer y rehacer (patrón Command) · 5 h · S · Claude (2026-11-11)
- [x] **T-7.09** Plano sin bordes redondeados y figuras por espacio (rectángulo, óvalo y polígono libre) · 6 h · M · Claude (2026-11-12)
- [x] **T-7.10** Unión de espacios por imán y alta con clic derecho en el plano · 4 h · S · Claude (2026-11-12)
- [x] **T-7.11** Espacios anidados en la vista general, contorno del padre, persistencia en centímetros y proporción al zoom · 6 h · M · Claude (2026-11-12)

### F8 · Préstamos y notificaciones (50 h)

- [x] **T-8.01** Contactos y préstamos: dominio y casos de uso CU-50 a CU-53 · 6 h · S · Claude (2026-11-12)
- [x] **T-8.02** Pantalla «Lo que presté» y devoluciones en el escritorio · 6 h · S · Copilot (2026-11-12)
- [x] **T-8.03** Entidad `Notification` y su ciclo de vida · 4 h · M · Claude (2026-11-12)
- [x] **T-8.04** Evaluador de alertas: vencimiento, stock bajo, garantía y préstamos · 8 h · M · Claude (2026-11-12)
- [x] **T-8.05** `BackgroundService` con `PeriodicTimer` y deduplicación · 4 h · M · Claude (2026-11-12)
- [x] **T-8.06** Configuración de umbrales por hogar, categoría y artículo (14 días por defecto) · 5 h · M · Claude (2026-11-14)
- [x] **T-8.07** Centro de notificaciones del escritorio (campana, lista, leer, posponer, descartar) · 6 h · M · Copilot (2026-11-14)
- [x] **T-8.08** Notificación de cambios hechos por otro usuario · 4 h · S · Claude (2026-11-14)
- [x] **T-8.09** Préstamos y notificaciones en la app móvil · 7 h · S · Claude (2026-11-15) — retirada con la app móvil (ADR-024)

**Resultado de M3:** el plano está vivo y la app avisa de lo importante.

### F9 · Vista 3D (32 h)

- [x] **T-9.01** Spike de HelixToolkit.Wpf con .NET 10 (cajas, cámara, selección) · 4 h · M · Claude (2026-11-15)
- [x] **T-9.02** Escena 3D de espacios como cajas de colores desde el servicio de diseño · 8 h · M · Claude (2026-11-15)
- [x] **T-9.03** Cámara orbital, selección, resaltado de búsqueda y vuelo hasta el objeto · 8 h · M · Claude (2026-11-15)
- [x] **T-9.04** Alternar 2D y 3D en el área central · 4 h · M · Claude (2026-11-16)
- [x] **T-9.05** Marcadores de artículos dentro de contenedores · 4 h · C · Copilot (2026-11-16)
- [x] **T-9.06** Rendimiento con 300 o más cajas · 4 h · S · Claude (2026-12-04)
- [x] **T-9.07** Rediseño, fase 1: árbol oculto, selección compartida 2D/3D, tabla plana de contenido y herramientas en la cabecera · 6 h · M · Claude (2026-11-16)
- [x] **T-9.08** Rediseño, fase 2: transformaciones jerárquicas, reparentado manual y desde el editor · 8 h · M · Claude (2026-11-17)
- [x] **T-9.09** Rediseño, fase 3: zoom sin recorte, WASD/QE y paleta de herramientas en 2D · 8 h · M · Claude (2026-11-18)
- [x] **T-9.10** Rediseño, fase 4: cámara 3D con botón izquierdo, WASD/QE y paredes posteriores sin ejes ni ViewCube · 6 h · M · Claude (2026-11-18)
- [x] **T-9.11** Rediseño, fase 5: paredes y puertas persistentes, migraciones aditivas y dibujo 2D/3D · 14 h · L · Claude (2026-11-18)
- [x] **T-9.12** Rediseño, fase 6: pruebas integrales y estabilización del editor · 6 h · M · Claude (2026-12-10)

### F10 · Editor 3D (34 h)

- [x] **T-10.01** Mover espacios con el mouse sobre el plano de suelo (altura con tecla modificadora) · 10 h · S · Claude (2026-11-30)
- [x] **T-10.02** Rotar y redimensionar con manipuladores · 8 h · S · Claude (2026-12-10)
- [x] **T-10.05** Deshacer y rehacer unificado entre 2D y 3D · 2 h · S · Claude (2026-12-10)

### F11 · Seguridad y respaldo (42 h)

- [x] **T-11.01** Revisión del cifrado de fotos y rotación de clave · 6 h · S · Claude (2026-12-10)
- [x] **T-11.02** Respaldos automáticos cifrados y restauración probada · 10 h · S · Claude (2026-12-10)
- [x] **T-11.03** Roles: Administrador, Editor y Solo lectura · 8 h · C · Claude (2026-12-10)
- [x] **T-11.04** Auditoría completa y visor · 8 h · C · Claude (2026-12-10)
- [x] **T-11.05** Cabeceras de seguridad, revisión de dependencias vulnerables y Dependabot · 4 h · S · Claude (2026-12-10; cabeceras no aplican sin API HTTP, ADR-024)
- [x] **T-11.07** Perfil de cuentas por el administrador (restablecer contraseña y nombre) y registro solo para la primera cuenta · 3 h · S · Claude (2026-12-11)

### F12 · Calidad, rendimiento y publicación (30 h)

- [x] **T-12.01** Mediciones con 10.000 y 50.000 artículos y optimizaciones · 8 h · S · Claude (2026-12-10)
- [x] **T-12.02** Registros con Serilog y pantalla de errores · 4 h · S · Copilot (2026-12-10)
- [x] **T-12.03** Accesibilidad y textos en archivos de recursos · 6 h · C · Copilot (2026-12-10)
- [x] **T-12.04** Instalador y autoactualización (Velopack u otra alternativa) · 6 h · S · Claude (2026-12-10)
- [ ] **T-12.05** README con capturas y GIF, y revisión final de `docs/` · 6 h · C · Simple (README y revisión hechos el 2026-12-10; faltan las capturas y el GIF del usuario)
- [x] **T-12.06** Sistema visual unificado (botones, campos, temas), pantalla de carga, inicio de sesión, icono de la app y corrección del parpadeo 3D de muebles anidados o superpuestos · 8 h · S · Claude (2026-12-09)
- [x] **T-12.07** Paneles desplegables (préstamos rediseñados, notificaciones, configuración y cuenta), flecha para subir de nivel en la tabla y selección de sub muebles al primer clic · 6 h · S · Claude (2026-12-10)
- [x] **T-12.08** Barra superior reordenada por uso (sin «+ Artículo» ni «+ Espacio»), panel «Artículos» con filtros por estado y categoría, auditoría en su propio panel para administradores, icono en los resultados del buscador y recuadro de selección 2D desde el clic · 5 h · S · Claude (2026-12-10)
- [x] **T-12.09** Calendario desplegable con los colores del tema (se leía mal en modo noche), auditoría por tandas con «Cargar cambios más viejos» y borrado de préstamos devueltos (uno o todos, con confirmación). (2026-12-11)
- [x] **T-12.11** Carga rápida (el artículo creado no se abre; aviso breve), «Guardar y agregar otro», valores recordados, sugerencias y suma al existente, barra de carga rápida en la tabla, mover sin abrir el interior del destino y con selector por niveles («Dejar en …»), filtro por espacio en «Artículos», puertas visibles desde las dos habitaciones en 3D, cambio de categoría al editar, registro de errores rediseñado y versión abajo a la derecha. (2026-12-13)
- [x] **T-12.12** Planos legibles: puertas con arco, paredes estructurales, etiquetas en píldora, superficie, capas, insignias de inventario, camino al artículo buscado, paredes bajas y sombras de contacto en 3D · 6 h · M · Claude (2026-12-13)

**Resultado de M5:** versión 1.0 lista para el uso diario.


### F13 · Asistente con Telegram y Gemini, opcional (76 h)

Objetivo: consultar «dónde está» y «cuánto queda», cargar artículos desde una foto, una frase o una nota de voz, y eliminar o mover artículos, sin abrir puertos y sin depender de la nube para los datos. El bot vive en el proceso WPF, usa long polling de Telegram y llama a los casos de uso existentes. Gemini interpreta texto, fotos y audio; toda escritura se confirma en el chat y se ejecuta recién entonces. Las fotos y los audios se procesan y se descartan (ADR-022 y ADR-023).

Depende de F1–F4. Es opcional y no bloquea M5. Desde ADR-024 es el único acceso desde el celular. La propuesta no agrega paquetes: `HttpClient`, `System.Text.Json`, SkiaSharp y DPAPI ya están en la solución.

- [x] **T-14.01** Puertos, intenciones y máquina de estados de la conversación · 8 h · C · Claude (2026-12-06)
- [x] **T-14.02** Gateway de Telegram con long polling, botones, fotos y deduplicación · 12 h · C · Claude (2026-12-06)
- [x] **T-14.03** Cliente de Gemini de texto y visión con salida JSON, límites y errores · 12 h · C · Claude (2026-12-06)
- [x] **T-14.04** Consultas de ubicación y stock en lenguaje natural, sin escrituras · 8 h · C · Claude (2026-12-06)
- [x] **T-14.05** Alta desde foto con duplicados, destino, vista previa, confirmación y cancelación · 14 h · C · Claude (2026-12-06)
- [x] **T-14.06** Seguridad: DPAPI, emparejamiento, lista blanca, límites, auditoría y Ajustes · 7 h · C · Claude (2026-12-07)
- [x] **T-14.07** Pruebas integrales, presupuestos, documentación y calibración · 6 h · C · Claude (2026-12-10; la calibración con Gemini y Telegram reales queda para el usuario, documento 07, sección 11.12)
- [x] **T-14.08** Alta por texto con datos opcionales y sugerencias de comidas · 6 h · C · Claude (2026-12-08)
- [x] **T-14.09** Búsqueda tolerante, eliminar/mover con confirmación, botones de campos cerrados y notas de voz · 8 h · C · Claude (2026-12-08)
- [x] **T-14.10** Corrección: audios y fotos de Telegram reconocidos, botones sin duplicados y mensajes visuales · 6 h · C · Claude (2026-12-09)
- [x] **T-14.11** Cantidad en la frase de alta, consulta de vencimientos, recetas priorizando lo que vence y resumen diario de avisos · 6 h · C · Claude (2026-12-09)
- [x] **T-14.12** Foto recortada guardada con el artículo y botón para cambiar el nombre en cargas por foto, texto y voz · 5 h · C · Claude (2026-12-09)
- [x] **T-14.13** Préstamos desde el chat: prestar con botones (artículo, lote, cantidad, contacto y fecha), consultar lo prestado, registrar devoluciones y ver el préstamo al buscar; sección «Préstamos» en el mensaje inicial · 8 h · C · Claude (2026-12-10)
- [x] **T-14.14** Avisos al instante: un solo mensaje resumen en cuanto aparezca una notificación nueva, con cursor por chat y sin duplicados · 3 h · C · Claude (2026-12-11)
- [x] **T-14.15** Varios artículos por texto, voz o foto: guardar todo junto o elegir el lugar de cada uno con un botón; lo que se suma a un existente va junto a él · 4 h · C · Claude (2026-12-11)
- [x] **T-14.17** Avisos a pedido desde el chat (`/avisos`, «mandame los avisos») y mensajes de error claros (sin conexión, demora, clave inválida) · 2 h · C · Claude (2026-12-12)

**Resultado de F14:** un miembro autorizado consulta «dónde está» y «cuánto queda», recibe un resumen único de los avisos nuevos, carga artículos desde una foto, una frase o una nota de voz con destino y confirmación, elimina o mueve artículos con confirmación y recuperación lógica, presta artículos y registra devoluciones con confirmación, y pide sugerencias de comidas con los alimentos del hogar; el bot se puede desactivar, no abre puertos y no cambia la API ni el esquema de datos.

### F15 · Futuro (sin estimar)

- [x] **T-15.03** Servidor `HomeInventory.Server` en Docker con PostgreSQL y nube; elegir y cambiar entre local y nube migrando los datos; en la nube el bot y los avisos corren siempre en el servidor · C · Claude (2026-12-11; ADR-026, documento 16. Falta la prueba contra un PostgreSQL real, a cargo del usuario)
- [x] **T-15.04** Multihogar y preparación para comercializar (documento 10, sección 6) · C · Claude (2026-12-11; selector de hogar, aislamiento probado y borradores legales en `docs/legal/`, pendientes de revisión profesional; ajustes tras la revisión del usuario: eliminar hogares, bot propio por hogar, cerrar sesión, aviso al cerrar, pestañas y cierre ordenado)

## 6. Riesgos y mitigaciones

| Riesgo | Probabilidad | Mitigación |
|---|---|---|
| Alcance enorme para empezar sin experiencia | Alta | F0 de aprendizaje, una tarea por vez, recalibrar horas tras F1, posponer F9 a F14 |
| SQLCipher sin FTS5 o con problemas de compatibilidad | Media | Spike T-1.08 antes de construir encima; alternativa con índice propio |
| HelixToolkit con .NET 10 | Baja | T-9.01 a T-9.05 y T-9.10 superados: HelixToolkit.Wpf 3.1.2 compila, dibuja la escena del layout, anima la cámara, se embebe en el área central, muestra marcadores y navega con teclado en `net10.0-windows` |
| Perder la clave de cifrado = perder los datos | Media | Clave de recuperación exportable y respaldos probados |
| Dependencia de agentes sin entender el código | Media | Reglas del documento 14, informes por tarea y repasar cada cambio importante |
| Cuota o condiciones del plan gratuito de Gemini cambian | Media | Modelo configurable, límites de uso, mensajes claros y proveedor local como alternativa futura |
| Filtración del token del bot o de la clave de Gemini | Baja | DPAPI, máscara, rotación, lista blanca y prohibición de registrarlos |
| La IA identifica mal un objeto o inventa una cantidad | Media | Validación contra esquema, marcar estimados, vista previa, duplicados y confirmación obligatoria |
| El bot no está disponible con la app cerrada | Alta | Comportamiento esperado y documentado; la app queda en la bandeja y muestra el estado |
| Datos enviados a Telegram y Gemini | Media | Opt-in, aviso de privacidad, reencuadre sin EXIF, descarte de fotos y registros mínimos |

## 7. Registro de avance

| Fecha | Tarea | Horas reales | Notas |
|---|---|---|---|
| 2026-11-16 | T-9.07 | 6 h | Fase 1 del rediseño del editor: árbol oculto, selección compartida 2D/3D y tabla plana de contenido con arrastre. |
| 2026-11-17 | T-9.08 | 8 h | Fase 2: reparentado por arrastre y desde el editor, colocación automática sin solapes, descendientes solidarios y rotación de hijos con undo/redo agrupado. |
| 2026-11-18 | T-9.09 | 8 h | Fase 3: paleta de herramientas 2D, WASD/QE, ajuste a la ventana, zoom mínimo del 10 % y lienzo que incluye la rotación de los espacios. |
| 2026-11-18 | T-9.10 | 6 h | Fase 4: órbita con botón izquierdo, WASD/QE en 3D, sin ejes ni ViewCube y paredes traseras de referencia. |
| 2026-11-18 | T-9.11 | 14 h | Fase 5: paredes y puertas persistentes con migración aditiva, editor numérico y dibujo con huecos en 2D y 3D. |
| 2026-11-21 | Corrección | 3 h | Notificaciones visibles con texto ampliado y entidad afectada; cambio de enfoque con doble clic entre espacios; `Q`/`E` rotan la vista 2D y orbitan la cámara 3D; movimiento 3D continuo y suave con `WASD`/`Q`/`E`. |
| 2026-11-22 | Corrección | 4 h | Crear espacios ya no cambia de nivel; herramienta manual de puertas con vista previa válida/no válida, reutilización de paredes y recarga inmediata del plano. |
| 2026-11-23 | Corrección | 4 h | Se retira el editor de paredes y el perímetro de referencia; la herramienta Puerta elimina puertas con deshacer y rehacer, y las puertas se dibujan en 3D en todo el nivel. |
| 2026-11-25 | Corrección | 3 h | Vista 3D estilo Sims: las paredes cercanas se ocultan según la cámara real, el piso queda siempre visible y no se dibuja techo; el corte se actualiza al orbitar, con `WASD` o durante los vuelos. |
| 2026-11-27 | Corrección | 5 h | Herramienta Paredes con dos clics, vista previa, longitud/ángulo y unión automática a extremos o tramos; el corte 3D usa una prueba de interior y funciona en rectángulos, óvalos y polígonos cóncavos. |
| 2026-11-30 | Corrección | 4 h | Paredes encadenadas desde el último extremo con cancelación por `Esc` o cambio de herramienta, dirección recta pegajosa con umbral de dos cuadrículas, creación de espacios por arrastre o polígono con nombre al soltar, y contorno cerrado de paredes que genera una habitación con esas paredes. |
| 2026-11-30 | T-10.01 / Corrección | — | Arrastre 3D de espacios y muebles en X/Z, altura Y con `Mayús`, edición de medidas en el panel lateral (ancho, profundidad y altura en mm, proporciones, giro Y y bloqueo) y guardado de cambios; eliminación del parpadeo por caras coplanares y puertas visibles por ambos lados sin pared posterior. La cámara queda bajo navegación de teclado y rueda. Suite completa: 1.144 pruebas. |
| 2026-12-01 | Corrección | 3 h | Vista 3D estable: caras de habitación separadas de los bordes contiguos, solape entre paredes, piso, dintel y hoja, planos de cámara 5/100.000 cm y un solo recálculo del corte por encuadre. Las puertas sobre el borde de una habitación se dibujan solo como hoja, sin tramos grises ni dintel. Suite completa: 1.165 pruebas. |
| 2026-12-01 | Corrección | — | Herramienta Abertura: dos clics sobre una misma pared, hueco de altura de puerta sin hoja, dintel visible en 3D, persistencia aditiva y deshacer/rehacer; se conserva intacta la habitación. |
| 2026-12-04 | Corrección | 3 h | La búsqueda y la navegación quedan en el plano principal de la casa: se resalta en dorado el mueble contenedor sin abrir subplanos de habitación ni de mueble, en 2D y 3D; se retiran las migas, el botón «Subir», los atajos de subir y la navegación del árbol oculto, y crear/editar/eliminar recargan el plano principal sin cambiar de nivel. La suite Desktop ejecutada pasó 1.200 pruebas (558 Domain, 73 API y 569 Desktop). |
| 2026-12-04 | T-9.06 | 4 h | Escena 3D con 341 cajas medidas en tres pruebas de rendimiento (geometría, ViewModel con 300 marcadores y carga de la vista) y refresco incremental de materiales al seleccionar, sin duplicar el trabajo al cargar. En la PC de referencia: 23 ms de geometría y 48 ms de carga. Suite Desktop: 572; total: 1.203. |
| 2026-12-06 | Planificación F14 | — | Se define el asistente opcional por Telegram alojado en la app, con Gemini para texto y visión, long polling sin puertos públicos, lista blanca, confirmación obligatoria, destino en el chat y fotos descartadas. Se agregan ADR-022 y ADR-023 y las tareas T-14.01 a T-14.07 (68 h). |
| 2026-12-06 | T-14.01 | 6 h | Puertos `IAssistantModel`/`IAssistantInventory`, contrato neutral de mensajes y respuestas, parser de comandos e intenciones cerradas, y `AssistantConversation`/`AssistantConversationStore` con una operación pendiente por chat, token opaco, vencimiento de 10 minutos y consumo único. 42 pruebas nuevas; suite completa: 1.245. |
| 2026-12-06 | T-14.02 | 9 h | `TelegramGateway` por HTTPS con `getUpdates` de long polling, `deleteWebhook`, mensajes con teclado en línea, `answerCallbackQuery`, descarga de fotos con límite de 20 MB y deduplicación por `update_id` con `JsonTelegramUpdateStore`. 31 pruebas nuevas; suite completa: 1.276. |
| 2026-12-06 | T-14.03 | 7 h | `GeminiAssistantModel` por HTTPS con esquemas JSON cerrados para intención y foto, validación local, texto de 4.000 caracteres, foto de 20 MB, 30 s por llamada, dos llamadas simultáneas y reintentos con espera creciente y `Retry-After`. 37 pruebas nuevas; suite completa: 1.313. |
| 2026-12-06 | T-14.04 | 5 h | `AssistantQueryPlanner` (detección de intención y limpieza de la frase), `AssistantQueryStore` (tokens opacos por artículo, vencimiento de 10 minutos) y `AssistantQueryHandler` con ruta determinista primero, respaldo de Gemini con sinónimos, detalle de ubicación y stock por lote, y hasta cinco botones. 55 pruebas nuevas; suite completa: 1.368. |
| 2026-12-06 | T-14.05 | 6 h | `SkiaAssistantPhotoSanitizer` (JPEG <= 1600 px sin EXIF), `AssistantCandidateValidator`, `AssistantMessageChunker`, `AssistantPhotoLoadHandler`, `AssistantOrchestrator` y `AssistantInventoryAdapter`: duplicados por código de barras y nombre exacto, destino reciente o buscado, vista previa, confirmación atómica con reintento de fallidos, cancelación sin escrituras y borrado de memoria en `finally`. 34 pruebas nuevas; suite completa: 1.402. |
| 2026-12-07 | T-14.06 | 7 h | `DpapiAssistantSecretStore` (token y clave con DPAPI y entropía por propósito), `JsonAssistantAccessStore`, `AssistantPairingService` (6 dígitos, 10 minutos, un solo uso, 5 intentos/min), `AssistantMessageGuard` (lista blanca, mención en grupos), `AssistantRateLimiter` (20/min, 200/día, 10 fotos/día), `FileAssistantAuditLog` sin secretos y `AssistantHostService` (arranque tras login, parada, estados, `deleteWebhook`, long polling, callbacks y autoría). Sección Asistente en `PreferencesWindow` con credenciales enmascaradas, modelo, prueba de conexión, activación, grupos y revocación de chats. 65 pruebas nuevas; suite completa: 1.467. |
| 2026-12-07 | Corrección | 1 h | Modelo por defecto de Gemini actualizado a `gemini-3.5-flash-lite` porque `gemini-2.5-flash` ya no admite `generateContent` para cuentas nuevas. `TestConnectionAsync` ahora propaga cualquier error del modelo en lugar de informar una conexión correcta. |
| 2026-12-07 | Corrección | 1 h | El gateway de Telegram arma sus URL de forma absoluta: el `:` del token se interpretaba como un esquema y toda llamada real fallaba con «The 'bot…' scheme is not supported». Se agregó una prueba de regresión con un `HttpClient` sin `BaseAddress`. |
| 2026-12-08 | T-14.08 | 6 h | `AssistantTextLoadPlanner`/`AssistantTextLoadHandler`: alta por texto con vista previa, botón «Guardar» y seis datos opcionales omitibles con los casos de uso `SetLotExpiry`, `SetItemStock`, `UpdateItem` y `ChangeItemCategory`. `AssistantMealPlanner`/`AssistantMealHandler`: sugerencias de comidas con hasta 80 alimentos de categorías afines, enviando a Gemini solo nombre, cantidad, unidad y vencimiento. 40 pruebas nuevas; suite completa: 1.508. |
| 2026-12-08 | T-14.09 | 8 h | Búsqueda sin mayúsculas ni tildes con coincidencia parcial en artículos y espacios. `AssistantItemActionPlanner`/`AssistantItemActionHandler`: eliminar (vacía lotes con `RemoveStockHandler` y borra lógicamente con `DeleteItemHandler`) y mover (`MoveItemHandler` con reindexado), con selección, destino, confirmación por botones y tokens de 10 minutos. Alta por texto con categorías, unidades y campos `Choice` como botones y «Otro» para escribir; `MergeExtraData` conserva datos extra. `AssistantVoice`/`AssistantVoiceHandler` y `TranscribeAudioAsync` procesan notas de voz de hasta 1 minuto con límite de 10 por día. 43 pruebas nuevas; suite completa: 1.551. |
| 2026-12-09 | T-14.10 | 6 h | Causa de audios y fotos no reconocidos: el servidor de archivos de Telegram responde `application/octet-stream`, que Gemini y el sanitizador rechazaban; `TelegramGateway` deduce el tipo MIME por la extensión, acepta `audio` y documentos de audio como nota de voz, y `SkiaAssistantPhotoSanitizer` decide al decodificar (verificado con Gemini real). `AssistantText` centraliza íconos, etiquetas de botones, escape HTML, rutas con «›», cantidades en plural y texto plano de respaldo; todos los mensajes del asistente usan `parse_mode=HTML` con ícono de estado y título en negrita, y si Telegram rechaza el formato se reenvían como texto plano. Botones de opción uno por fila y de acción de a tres. Categorías, unidades y campos `Choice` solo con botones (sin «Otro (escribir)» ni texto libre), paginados de a 8 y sin nombres repetidos. Las notas de voz muestran «🎙️ Entendí: …». 30 pruebas nuevas y pruebas de textos actualizadas; suite completa: 1.581. |
| 2026-12-09 | ADR-024 | — | Se retiran la app móvil, `HomeInventory.Api` (con sus pruebas, JWT, contrato OpenAPI y export en CI), la consulta de códigos de barras y Tailscale; Telegram queda como único acceso remoto. La evaluación de alertas pasa a `AlertEvaluationService` en el escritorio (8 pruebas nuevas). Build `Release` sin advertencias y 1.474 pruebas correctas (886 Domain, 588 Desktop). |
| 2026-12-09 | ADR-024 (tabla) | — | Con aprobación del usuario: respaldo verificado de la carpeta de datos, eliminación de la entidad `RefreshToken` y migración `RemoveRefreshTokens` (solo `DROP TABLE refresh_tokens`). Prueba nueva con SQLCipher real: la tabla desaparece y las 16 tablas del inventario conservan sus filas. Suite: 941 Domain y 591 Desktop en `Release`. |
| 2026-12-09 | T-14.11 | 6 h | `AssistantTextLoadPlanner` extrae cantidad y unidad al inicio de la frase («2 leches», «media docena de huevos», «1,5 kg de harina») y pasa el nombre a singular; esa cantidad se guarda y el paso de cantidad se omite. Consulta de vencimientos («¿qué está por vencer?», «¿qué vence esta semana?», `/vencimientos [días]`, `/vencidos`) con `AssistantExpiryPlanner`, `AssistantExpiryHandler` e `IAssistantInventory.ListExpiringAsync`, sin Gemini. Recetas: se reconocen «recetas» y «con lo que vence»; Gemini recibe la fecha de hoy y `diasParaVencer`, y la respuesta marca con ⏰ los ingredientes próximos a vencer. Resumen diario a las 9:00 en los chats autorizados con avisos pendientes de vencimiento y stock, solo informativo, una vez por día por chat (`LastSummaryDate`). 66 pruebas nuevas; suite completa: 1.540 (950 Domain, 590 Desktop). |
| 2026-12-09 | T-12.06 | 8 h | Sistema visual unificado en `Themes/` (temas con las mismas claves, una plantilla de botón con variantes, campos, casillas, deslizadores, progreso y pestañas propios), pantalla de carga sin marco, inicio de sesión de dos columnas, logotipo vectorial e icono `AppIcon.ico` en ejecutable, ventanas y bandeja. Parpadeo 3D: separación de caras por anidamiento (0,5 cm por nivel) y por `Guid` entre hermanos, y contenedores translúcidos dibujados al final de adentro hacia afuera; planos de cámara 10/50.000 cm. Las pruebas Desktop pasan a correr en serie por fallos intermitentes previos de WPF/Helix en paralelo. 11 pruebas nuevas; suite completa: 1.543 (941 Domain, 602 Desktop). |
| 2026-12-09 | T-12.06 (ajustes) | 3 h | Icono de la barra de tareas (cuadros < 256 px en mapa de bits), iconos de línea uniformes en la barra superior, relleno duplicado en `TextBox`/`PasswordBox` que desfasaba y recortaba el buscador y todos los campos, y panel de detalle reorganizado en tarjetas. 1 prueba nueva. |
| 2026-12-09 | T-14.12 | 5 h | Gemini devuelve el recuadro (`box_2d`, obligatorio; se aceptan `box` y fracciones) de cada artículo; la foto saneada se conserva en memoria hasta confirmar y cada artículo nuevo recibe su recorte (SkiaSharp, margen del 6 %) guardado cifrado con `AttachPhotoHandler` vía `IAssistantInventory.AttachItemPhotoAsync`. La foto completa se borra al confirmar, cancelar o vencer. Botón «✏️ Cambiar nombre» en la vista previa de foto (elige el artículo si hay varios) y de texto/voz, con «↩️ Volver». ADR-023 actualizado. 10 pruebas nuevas y una ajustada (la foto saneada ya no se borra antes de confirmar); suite completa con `main` integrado: 1.554 (950 Domain, 604 Desktop). |
| 2026-12-10 | T-10.02 | 10 h | Corte 3D: puertas y aberturas se ocultan con su pared, zócalo de 12 cm y paredes que tapan el foco; se retiran los marcadores de artículos 3D. Asas de tamaño por eje en la cara visible, selección de sub muebles en dos clics, campos numéricos solo con dígitos aplicados con `Enter` o al salir, menú contextual 3D y duplicado de espacios sin artículos (`DuplicateSpaceHandler`, también en 2D). Suite con T-14.12 integrado: 1.597 pruebas (957 Domain, 640 Desktop). |
| 2026-12-10 | T-3.11 | 3 h | `DeleteLotHandler` (CU-36): registra la salida de lo que quedaba, deja el lote agotado y lo borra de forma lógica. `DeleteItemCommand.DeleteActiveLots` vacía los lotes con stock antes de borrar el artículo. En el detalle, cada fila de lote (artículo y espacio) tiene «−1» y una papelera con confirmación (`RowIconButton`, `RowDangerIconButton`, `IconTrashGeometry`); eliminar un artículo con stock avisa cuántos lotes y unidades se borran. 7 pruebas de aplicación y 8 del ViewModel nuevas; suite completa: 1.612 (964 Domain, 648 Desktop). |
| 2026-12-10 | T-12.06 (paleta) | 2 h | Paleta de herramientas con iconos propios, descripciones emergentes con nombre, uso y atajo, y grupo «Estructura». Se quita el texto de ayuda fijo bajo la paleta y se compactan los botones para que entren sin desplazamiento; los avisos del dibujo quedan en un recuadro que solo aparece cuando hacen falta. Deshacer, rehacer y girar con iconos de línea. 8 pruebas nuevas. |
| 2026-12-10 | T-12.06 (tabla) | 1,5 h | Tabla de contenido inferior: columnas redimensionables, ajuste al contenido con doble clic, franjas alternas y marco redondeado. 3 pruebas nuevas (`GridViewColumnFitTests`). |
| 2026-12-10 | T-12.06 (icono) | 0,5 h | Icono de la barra de tareas desde el primer arranque: al mostrarse el login y la ventana principal se reenvía el icono grande y pequeño (`AppWindowIcon`, WM_SETICON). 2 pruebas nuevas. |
| 2026-12-10 | Corrección T-10.02 | 4 h | Asas 3D más chicas y metidas en el vértice; ayuda del visor 3D que se oculta al interactuar. Plano 2D: sub espacios translúcidos que se eligen con un segundo clic, margen de paneo de media ventana con zoom anclado al centro, herramienta Paredes con imanes (15°, longitud por zoom, cruces, alineación a esquinas, `Alt` libre) y relleno dorado del resultado de búsqueda. 24 pruebas nuevas en `PlanEditingTests` y la vista 3D; suite de 1.632 (957 Domain, 675 Desktop). |
| 2026-12-10 | T-12.07 | 6 h | Préstamos, notificaciones, configuración y cuenta pasan a paneles desplegables desde la barra superior (`IPanelHost`; las ventanas quedan como respaldo). Préstamos rediseñado: filtros con contadores, formulario desplegable con contacto nuevo y atajos de fecha, tarjetas por urgencia con plazo en palabras, devolución desde la tarjeta y contador en el botón. Flecha para subir de nivel en la tabla de contenido (2D y 3D) y primer clic en un sub mueble anidado que elige su contenedor y muestra la información. 19 pruebas nuevas. |
| 2026-12-10 | T-9.12 | 1,5 h | `EditorIntegrationTests`: 6 pruebas integrales del editor contra la base SQLCipher real (mover, redimensionar y girar en 2D con deshacer/rehacer, persistencia en una sesión nueva, reparentado con sus hijos, movimiento 3D relativo al padre, historial compartido 2D/3D y deshacer tras borrar el espacio). Corrige que la vista 3D se abriera con el diseño anterior a los cambios guardados en 2D (y que su historial partiera de posiciones viejas): `ShowScene3DAsync` vuelve a leer el diseño. Suite completa: 1.674 (964 Domain, 710 Desktop). |
| 2026-12-10 | T-14.13 | 8 h | Préstamos desde el chat. Prestar: `AssistantLoanPlanner` reconoce «prestale el taladro a Juan por una semana», «le presté 2 sillas a Marta hasta el 20/12» y `/prestar`; `AssistantLoanHandler` pide con botones artículo con stock, lote, cantidad, contacto (uno nuevo se crea al confirmar) y fecha, y registra con `LendItemHandler`. Consultar: «¿qué tengo prestado?», «¿qué le presté a Juan?» o `/prestamos` listan pendientes con vencidos y el botón «↩️ Registrar devolución». Devolver: «Juan me devolvió el taladro» o `/devolver`; vuelve al lugar de origen o a otro elegido, con `ReturnLoanHandler` (`AssistantLoanReturnHandler`). La búsqueda muestra «🤝 Prestado: … a Juan» y «Todo prestado». Puerto `IAssistantInventory`: `ListContactsAsync`, `CreateContactAsync`, `LendAsync`, `ListOpenLoansAsync`, `ReturnLoanAsync`. Mensaje inicial con la sección «🤝 Préstamos». 49 pruebas nuevas; suite completa: 1.723 (1.011 Domain, 712 Desktop). |
| 2026-12-10 | T-11.01 | 6 h | Revisión del cifrado de fotos: `PhotoCipher` reúne el formato AES-256-GCM, las fotos se escriben con temporal y reemplazo, y las rutas que vienen de la base solo se aceptan dentro de la carpeta de datos. `MasterKeyRotation` (aprobada por el usuario): clave nueva, copia previa de la base, fotos re-cifradas, `PRAGMA rekey` y clave guardada con DPAPI al final; cada paso es idempotente y se retoma tras un corte, y si falla vuelve a la clave anterior. Se aplica al iniciar, antes de abrir la base. Panel «Seguridad y respaldo» con exportación de la clave de recuperación y cambio de clave. 24 pruebas nuevas. |
| 2026-12-10 | T-11.02 | 10 h | `BackupArchive`: .zip con la base copiada con la API de respaldo de SQLite (sigue cifrada con SQLCipher), las fotos cifradas, `household.id` y un manifiesto con SHA-256 y huella HMAC de la clave; escritura con `.partial`. `BackupService`: respaldo verificado (hashes, apertura con la clave e `integrity_check`), retención de 7, automático diario configurable por carpeta, restauración diferida al inicio con pedido protegido por DPAPI, copia previa de los datos actuales en `restore-safety` y clave de recuperación para respaldos de otra PC. `BackupScheduler` cada hora; tras cambiar la clave se fuerza un respaldo nuevo. Sección «Respaldos» en el panel. 26 pruebas nuevas, entre ellas la ida y vuelta completa con SQLCipher real. |
| 2026-12-10 | T-11.03 | 8 h | `UserRole` en `UserAccount` y migración aditiva `AddUserRoles` aprobada por el usuario (cuentas existentes como Administrador, nuevas como Editor; la primera del hogar, Administrador). `RolePolicy` y control en `AppDbContext`: el rol se lee de la base en cada guardado y una cuenta de solo lectura solo puede guardar sus preferencias, avisos y datos de su cuenta (`ForbiddenOperationException`). `ChangeUserRoleHandler` (CU-76) y `UpdateHouseholdHandler` exigen Administrador sin dejar el hogar sin administradores. Escritorio: rol en la sesión, escudo solo para administradores, sección «Cuentas y roles» y píldora «Solo lectura». 17 pruebas nuevas. |
| 2026-12-10 | T-11.04 | 8 h | `AuditEntry` y migración aditiva `AddAuditEntries` aprobada por el usuario. `AppDbContext` registra en el mismo guardado cada creación, modificación y eliminación (también la lógica) con autor y campos antes/después, sin contraseñas ni hashes y sin el ruido de versión, fechas, inicios de sesión y avisos. `ListAuditEntriesHandler` (CU-77) solo para administradores, con filtros por fecha, tipo, usuario y texto. Visor `AuditWindow` desde el panel «Seguridad y respaldo». 12 pruebas nuevas. |
| 2026-12-10 | T-11.05 | 1 h | Por decisión del usuario, las cabeceras de seguridad HTTP se marcan como no aplicables (sin API HTTP desde ADR-024). La CI ahora falla si hay paquetes vulnerables, directos o transitivos (lee el JSON de `dotnet list package --vulnerable`), y `.github/dependabot.yml` revisa cada semana NuGet y Actions. Revisión local del 2026-12-10: ningún proyecto tiene paquetes vulnerables. |
| 2026-12-10 | Revisión T-11.03 | 1 h | Pedido del usuario tras la revisión visual: alta de cuentas con rol desde el panel «Seguridad y respaldo» (`RegisterUserCommand.Role`, solo administradores; `SessionService.CreateAccountAsync` no cambia la sesión). 3 pruebas nuevas. |
| 2026-12-10 | T-11.06 | 0 h | Retirada por decisión del usuario: no se agrega la autenticación en dos pasos (TOTP) y la tarea se quitó del plan. F11 cierra con T-11.01 a T-11.05. |
| 2026-12-10 | T-14.07 | 5 h | `AssistantEndToEndTests`: 14 pruebas de punta a punta del asistente sin red, con `AssistantHostService`, `TelegramGateway` y `GeminiAssistantModel` reales sobre `HttpMessageHandler` falsos y la base SQLite real: consulta directa y con sinónimos, alta por texto, foto (saneado, recorte guardado y cancelación) y voz, mover, eliminar, prestar/listar/devolver, chat vinculado a una cuenta de solo lectura, presupuestos (11.ª foto, 21.º mensaje del minuto, `429` permanente), privacidad de auditoría y `telegram.lastsync.json`, y arranque en menos de 2 s. Corrección: una consulta sin coincidencias con Gemini caído por cuota, red, tiempo, clave o modelo ahora explica el motivo (2 pruebas unitarias). Documento 07 §11.12 con presupuesto de llamadas, parámetros calibrables y protocolo de calibración manual con las credenciales del usuario (pendiente). F14 terminada. Suite completa: 1.821 (1.058 Domain, 763 Desktop). |
| 2026-12-10 | T-10.05 | 2 h | Historial único de deshacer/rehacer entre 2D, 3D, paredes, puertas y aberturas: cada paso tiene descripción (`IPlanHistoryCommand.Description`, `PlanHistoryText`), visible en la descripción emergente de los botones y en la barra de estado («Deshecho: …»). El historial ya no se vacía al recargar el mismo nivel (duplicar o crear sub muebles en 3D, formularios, artículos, cambio 2D/3D); se vacía al cambiar de nivel o eliminar un espacio. 12 pruebas nuevas (`PlanHistoryDescriptionTests`). |
| 2026-12-10 | T-12.01 | 3 h | `PerformanceBudgetTests` mide con 10.000 y 50.000 artículos (más 500 espacios en un nivel) búsqueda, búsqueda parcial, apertura de nivel y evaluación de alertas. La evaluación de alertas era cuadrática (57,5 s con 50.000): ahora agrupa lotes por artículo y guarda las rutas por espacio (1,3 s). `TestDataGenerator` vacía el seguimiento de EF Core por bloque (63,7 s → 16 s). Búsqueda (< 100 ms) y nivel (< 15 ms) ya cumplían. Resultados en el documento 11 §6.1. 2 pruebas nuevas. |
| 2026-12-10 | T-12.02 | 3 h | Registros con Serilog 4.4.0 y `Serilog.Sinks.File` 7.0.0 (aprobados por el usuario): `AppLog` escribe un archivo por día en `logs` de los datos (10 MB, 14 días) y reemplaza `crash.log`. `LogRedactor` oculta el token del bot, las claves de Gemini y los parámetros o cabeceras con secretos. Errores de interfaz no controlados: registro y aviso amable sin cerrar la app (`UnhandledErrorPolicy`); tareas no observadas y errores fatales también se registran. Pantalla «Registro de errores» (`ErrorLogWindow`, `ErrorLogViewModel`, `ErrorLogReader`) desde Configuración. 19 pruebas nuevas (`ErrorLoggingTests`). |
| 2026-12-10 | Corrección T-12.07 (clic en sub muebles 2D) | 1 h | Pedido del usuario: el primer clic sobre un sub mueble vuelve a elegir siempre el mueble principal y mostrar su información, y el segundo baja al sub mueble. Con la habitación enfocada (doble clic) los sub muebles pasaban a ser editables y `ResolvePlanClickTarget` los elegía de entrada; ahora usa la regla de `Scene3DSelectionResolver` (mueble principal primero, habitaciones fuera de la cadena, hermano directo). Además, un clic sin arrastre soltado fuera del elemento cancelaba el arrastre sin cargar la información; `OnPlanPreviewMouseUp` ahora la carga. `PlanNestedClickTests`: 3 pruebas nuevas y la primera ajustada (antes esperaba la habitación como primer nivel). |
| 2026-12-10 | T-12.03 | 4 h | Alcance elegido por el usuario: textos de las vistas XAML y accesibilidad; los mensajes de los ViewModels quedan para una tarea futura. 489 textos de 23 archivos XAML pasan a `Resources/Strings.resx` (452 claves `Vista_Texto`, español como idioma neutro) con la extensión `{res:Text Clave}` (`TextExtension`, `UiText`). Nombre accesible (`AutomationProperties.Name`) en todos los campos, combos, fechas y listas. Colores de texto de ambos temas ajustados a contraste WCAG AA 4,5:1 (gris secundario, peligro, éxito, aviso y fila seleccionada en claro; gris, peligro y texto sobre peligro en oscuro). 12 pruebas nuevas (`AccessibilityAndResourcesTests`) impiden textos fijos, claves faltantes o sin uso, controles sin nombre y contraste bajo. Con aprobación del usuario, el ayudante de `TopBarPanelsSmokeTests` completa el ensamblado de `xmlns:res` al leer el XAML fuente (sin `x:Class` el lector no lo conoce). Las pruebas WPF dependían del orden: la primera que creaba la `Application` compartida podía apagarla al cerrar una ventana. Ahora `SharedWpfApplication` la crea al cargar el ensamblado de pruebas, en un hilo propio y con cierre explícito. Suite: 1.865 correctas (1.060 Domain, 805 Desktop), en `Release` con `-m:1`. |
| 2026-12-10 | T-12.04 | 3 h | Velopack 1.2.161 (MIT, aprobado por el usuario) con solo instalador y sin búsqueda de actualizaciones: el repositorio es privado y no se quiere guardar un token. Lo eligió el usuario; ver ADR-025. `Program.Main` corre `VelopackApp.Build().Run()` antes de la `App`. `tools/publish-release.ps1 -Version X.Y.Z` publica `win-x64` autocontenido y empaqueta con `vpk` 1.2.161 (herramienta local en `.config/dotnet-tools.json`) en `artifacts/release`. El id `HomeInventory` instala en `%LOCALAPPDATA%\HomeInventory`, separado de los datos. Configuración muestra la versión (`AppVersionInfo`). Probado generando la 0.9.0: `HomeInventory-win-Setup.exe` de unos 97 MB, sin firmar. 7 pruebas nuevas (`InstallerTests`). Suite: 1.872 correctas (1.060 Domain, 812 Desktop). |
| 2026-12-10 | T-12.05 (parcial) | 2 h | README reescrito: funciones, instalación y datos, publicación con `tools/publish-release.ps1`, validación vigente y sección «Capturas» con la lista de imágenes y el GIF que debe hacer el usuario en `docs/images/` (enlaces comentados hasta que existan). Revisión de `docs/`: 02 y 09 ya no mencionan `crash.log`; 11 y `AGENTS.md` registran la validación de 1.872 pruebas; 00 suma la decisión de distribución (ADR-025) y la versión 0.6. La casilla queda abierta hasta que el usuario agregue las capturas. |
| 2026-12-10 | Corrección: una sola copia de la app | 1 h | Pedido del usuario: `ejecutar_escritorio.bat` fallaba porque dos copias seguían abiertas y ocultas en la bandeja. La X oculta la ventana y Windows 11 esconde el ícono, así que se abrió otra copia sin notarlo. Las dos usaban el mismo bot de Telegram y bloqueaban `bin\Debug`. `SingleInstanceGuard` (mutex por usuario y evento con nombre): la segunda copia pide a la primera que muestre su ventana (`AllowSetForegroundWindow`) y termina. Con `--after-exit` (reinicio) espera hasta 30 s a la anterior. Un mutex abandonado no bloquea. 9 pruebas nuevas (`SingleInstanceGuardTests`). Probado con el ejecutable real: la segunda copia termina sola con código 0, y tras cerrar la primera a la fuerza una nueva arranca. |
| 2026-12-10 | T-12.08 | 5 h | Pedido del usuario. Barra superior ordenada por uso: «Artículos» y «Préstamos» con texto, después Actualizar y tema, el grupo de administración (Auditoría y Seguridad, solo administradores) y al final Configuración, Notificaciones y Cuenta; se quitan «+ Artículo» y «+ Espacio» (siguen `Ctrl+N`, `Ctrl+Mayús+N`, la paleta y el detalle). Panel «Artículos» (`ItemsPanel`, `ItemsBrowserViewModel`, caso de uso `ListItemsHandler`) con todos los artículos, filtro de texto y categoría y píldoras Todos, Por vencer, Stock bajo y Sin stock; un clic lo ubica en el plano. Auditoría en su propio panel (`AuditPanel`) y fuera de «Seguridad y respaldo» (por ese pedido se ajustó la prueba `AuditDesktopTests` que esperaba la sección allí). Resultados del buscador con el icono del artículo en lugar de la manija de mover; clic en cualquier parte lo abre y arrastrar desde el icono sigue funcionando. Recuadro de selección 2D: partía del centro porque `Canvas.Left` no tiene efecto dentro de la `Grid` del plano; ahora se ubica con márgenes desde el clic. 12 pruebas nuevas; suite: 1.896 correctas (1.063 Domain, 833 Desktop), en `Release` con `-m:1`. |
| 2026-12-11 | T-12.09 | 2 h | Pedido del usuario. `ThemedCalendar` para todos los `DatePicker`; la auditoría no borra nada y ahora carga de a 200 con «Cargar cambios más viejos» (`Offset` en `ListAuditEntriesQuery`); `DeleteLoanHandler` (borrado lógico, solo devueltos) con papelera en la tarjeta y «Borrar devueltos». Pruebas en `CalendarAuditLoansTests`. |
| 2026-12-11 | T-14.14 | 3 h | Pedido del usuario. `AssistantNotificationDigest` arma **un solo mensaje** con todos los avisos nuevos, agrupados por tipo (hasta 20 detalles y el resto contado); el host revisa cada 15 s dentro del bucle de polling, con `ListNotificationsHandler` y la cuenta vinculada al chat. `AssistantChatAccess.LastNotificationAtUtc` es el cursor persistido en `assistant.settings.json` (sin secretos): al arrancar manda una vez los pendientes y después solo lo nuevo; si un envío falla no avanza y se reintenta. Tras un aviso del día se omite el resumen diario de las 9:00 de ese chat para no repetir. 4 pruebas de `AssistantNotificationDigest`, 1 de `AssistantAccessService` y 1 del host; suite completa: 1.907 (1.068 Domain, 839 Desktop). |
| 2026-12-11 | T-11.07 | 3 h | Pedido del usuario. `UpdateUserProfileHandler` (CU-78) y `UserAccount.ChangeDisplayName`: un administrador corrige el nombre visible de otra cuenta o restablece su contraseña (misma política que el alta, quita el bloqueo) sin migración; la auditoría la anota como «(cambiada)» a su nombre. No restablece la propia contraseña ni cambia roles, así que el hogar no queda sin administradores. Bloque «Editar perfil» en «Cuentas y roles». El inicio de sesión muestra «Crear cuenta» solo con la base vacía y `RegisterWindow` rechaza crear otra si ya hay cuentas. 15 pruebas nuevas. |
| 2026-12-11 | Corrección T-14.14 | 1 h | Pedido del usuario. `AssistantHostServiceTests.Running_DailySummaryDue_SendsPendingAlertsOncePerDay` fallaba siempre desde T-14.14: al arrancar, el envío inmediato de avisos sale antes que el resumen y, a propósito, omite el resumen de ese día. La prueba ahora parte con el cursor `LastNotificationAtUtc` al día (avisos ya enviados) y sigue verificando el contenido del resumen; la prueba nueva `Running_PendingAlertsAtStart_SendsDigestAndSkipsTodaysSummary` fija el comportamiento de T-14.14. Sin cambios en el código de la app. |
| 2026-12-11 | T-14.15 | 4 h | Pedido del usuario. `AssistantTextLoadPlanner.ParseItems` separa listas («guardá leche, 2 arroces y fideos en la alacena», también por voz y `/nuevo`) y el orquestador las manda a `AssistantPhotoLoadHandler.StartFromTextItemsAsync`. Con dos o más artículos, el destino ofrece guardar todo junto o «🗂️ Elegir lugar de cada uno» (también en la vista previa): `AssistantPendingStep.ChooseItemDestination` pregunta uno por uno con lugares ya elegidos, recientes, búsqueda y «📦 Junto al existente». «Sumar al existente» va por defecto al lugar del existente (`AssistantDuplicateMatch.Location`); si todo son sumas se salta la pregunta. Se ajustó un paso de `PhotoLoadFlow_ConfirmAndCancel_PersistsItemsAndUpdatesFtsAndLots` por ese cambio. 10 pruebas nuevas; se corrieron solo las del asistente: 458 Domain y 34 Desktop, en `Release`. |
| 2026-12-11 | T-14.16 | 2 h | Pedido del usuario. Horario de los avisos del bot en Configuración › Asistente: «No enviar avisos», «Al instante (y resumen diario)» o cada 1, 2, 3, 4, 6, 8 o 12 horas o una vez al día, desde la hora elegida (`AssistantNotificationSchedule`, guardado por hogar con los ajustes del asistente). Con horario, el host manda en cada turno un solo mensaje «Avisos pendientes» y recuerda el último turno por chat (`LastScheduledSendAt`); la hora elegida también fija el resumen diario. Documento 07 §11.7.4. 24 pruebas nuevas; se corrieron solo las del asistente y los paneles: 408 Domain y 35 Desktop, en `Release`. |
| 2026-12-11 | T-12.10 | 1 h | Pedido del usuario: la pantalla quedaba congelada al cerrar. `ExitApplication` oculta las ventanas al instante y detiene asistente, alertas y respaldos a la vez y en segundo plano (`ServiceShutdown`, tope de 10 s); antes los esperaba uno tras otro con la ventana visible y el respaldo bloqueaba la interfaz. Al reiniciar, la copia nueva se lanza enseguida; abrir la app mientras la anterior se cierra lanza una copia nueva en lugar de revivir la ventana. 4 pruebas nuevas; se corrieron solo las involucradas: 49 Desktop y 408 Domain, en `Release`. |
| 2026-12-13 | T-12.11 | 4 h | Pedido del usuario. `AddItemAsync` ya no abre el artículo: el espacio sigue elegido y `ShowToastAsync` muestra «X creado en Y» 3,5 s. `MoveItemAsync` recarga el nivel visto en vez de saltar al destino. `MoveDestinationPicker` (pasos de habitación a caja, «Dejar en …») reemplaza la lista plana de «Mover a otro espacio» y, con «Todos los espacios», filtra el panel «Artículos» (`ItemListRowDto.ContainingSpaceIds`). `Scene3DWallPlanner.FindAdjacentOpenings` copia también las puertas como hueco en la pared vecina. `UpdateItemCommand.CategoryId` cambia la categoría; `ItemExtraDataBuilder.CarryOver` conserva los campos en común (clave o nombre) y descarta el resto. `ErrorLogWindow` con tarjetas por nivel; la barra de estado muestra la versión y ya no la ruta de datos. «Guardar y agregar otro» (`ItemEditorResult.AddAnother`), categoría y unidad recordadas (`ItemEditorContext.DefaultCategoryId`), sugerencias con `ItemNameSuggestions` y suma al existente con `AddStockAsync`; barra de carga rápida (`QuickAddCommand`) bajo la tabla de contenido. Pruebas en `QuickLoadDoorsCategoryTests` y `FasterItemEntryTests`. |
| 2026-12-13 | T-12.12 | 6 h | Pedido del usuario tras investigar RoomSketcher, Floorplanner, Sweet Home 3D, Nestmer y guías de dibujo: todo menos el minimapa, priorizando rendimiento. Sin efectos de desenfoque; sombras como figura o malla única; insignias con una consulta por recarga y ninguna con la capa apagada. Pruebas en `PlanVisualsTests`. |
| 2026-12-12 | T-14.17 | 2 h | Pedido del usuario. `/avisos`, `/notificaciones`, `/alertas`, `/resumen` o «mandame los avisos» (`AssistantIntent.Notifications`, `AssistantIntentParser.IsNotificationRequest`) responden al momento con los avisos pendientes (`AssistantQueryHandler.AnswerNotificationsAsync`, puerto `ListNotificationsAsync`), sin tocar el horario. `AssistantErrorMessages` da mensajes claros por error (sin conexión, demora, límite, clave o modelo, respuesta ilegible, Telegram) y para excepciones; los usan el orquestador y el host. 20 pruebas nuevas; se corrieron solo las del asistente: 499 Domain y 62 Desktop (asistente y modo nube), en `Release`. |

Al terminar cada fase se compara horas reales contra estimadas y se ajusta el calendario.

## 8. Documentos relacionados

01 Requisitos · 11 Calidad · 14 Reglas para agentes · 15 Registro de decisiones
