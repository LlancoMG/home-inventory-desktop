# ADR-019 · Cliente de la API generado con Kiota (T-6.03)

Estado: Aceptada
Fecha: 2026-11-01

## Contexto

ADR-011 fijó que el móvil consume la API del escritorio mediante `contract/openapi.json` y genera su cliente con una herramienta gratuita, sin referenciar código del escritorio. La tarea T-6.03 debía elegir esa herramienta y resolver el manejo de «PC no disponible».

## Decisión

Generar el cliente con **Kiota** (`Microsoft.OpenApi.Kiota` 1.37.0, herramienta local del repositorio) y **`Microsoft.Kiota.Bundle`** 2.1.2 (MIT) para las dependencias de ejecución. El código generado se versiona en `src/HomeInventory.Mobile/ApiClient/Generated/` y no se edita a mano; se regenera desde el contrato con `dotnet kiota generate`.

Los reintentos con espera creciente y los tiempos máximos usan **`Microsoft.Extensions.Http.Resilience`** 10.11.0 (MIT) sobre un `HttpClient` con nombre, tal como pide el documento 06.

## Alternativas

- **NSwag**: genera un único archivo y es más fácil de excluir de la cobertura, pero es una herramienta de la comunidad y su salida no separa tan bien los constructores de peticiones.
- **Cliente escrito a mano**: menos dependencias, pero incumple la tarea y obliga a mantener a mano cada endpoint del contrato.
- **Generar en tiempo de compilación**: evita versionar el código, pero exige la herramienta en cada build y en CI; se prefiere generarlo a demanda y revisar el resultado.

## Consecuencias

- La herramienta se restaura con `dotnet tool restore` (manifiesto en `.config/dotnet-tools.json`).
- El código generado se excluye de la cobertura; el código propio que lo usa se mide y queda por encima del 80 %.
- Cambiar el contrato implica volver a copiar `openapi.json` y regenerar; el cliente generado se versiona para que el build no dependa de la herramienta.
- La autenticación por JWT se conecta en T-6.04 mediante un proveedor de autenticación sobre el mismo adaptador.
