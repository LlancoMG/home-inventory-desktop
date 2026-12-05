# Instrucciones para GitHub Copilot

Este archivo va en `.github/copilot-instructions.md`.

Sigue estrictamente las reglas de `AGENTS.md` (raíz del repositorio) y de `docs/14-reglas-agentes.md`.
Lee también `memory.md` y comprueba el estado real de los repositorios antes de dar por presentes o compilables sus proyectos. En particular, el checkout móvil actual no incluye código fuente ni pruebas.

Resumen mínimo:
- Identificadores en inglés; documentación y comentarios en español.
- Variables locales y parámetros en `snake_case`; clases, propiedades y métodos en `PascalCase`.
- Una tarea a la vez, con pruebas, y documentación actualizada al terminar.
- Nunca commits a `main`; commits convencionales con descripción en español.
- No agregar paquetes ni borrar archivos, tests o migraciones sin autorización.
