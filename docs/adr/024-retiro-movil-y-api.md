# ADR-024 · Retiro del cliente móvil y de la API HTTP; Telegram como acceso remoto

Estado: Aceptada
Fecha: 2026-12-09

## Contexto

El acceso desde el celular estaba previsto con una app MAUI Android (ADR-004, ADR-018 a ADR-021) que consumía una API HTTP hospedada en la app de escritorio (ADR-008), a través de Tailscale (ADR-009) y de un contrato OpenAPI compartido entre repositorios (ADR-011). El asistente de Telegram (ADR-022) ya cubre las consultas y las altas desde el celular, sin abrir puertos ni mantener una segunda interfaz. Mantener ambos caminos duplicaba el trabajo de interfaz, pruebas, autenticación y despliegue.

## Decisión

El usuario decidió que el bot de Telegram **reemplaza por completo** a la app móvil, porque es más fácil de operar. Se retiran:

- El repositorio local `home-inventory-mobile` y la skill `mobile-ux-ui`. El repositorio remoto en GitHub no se modifica.
- El proyecto `HomeInventory.Api`, sus pruebas (`HomeInventory.Api.Tests`, `HomeInventory.Api.TestHost`), `contract/openapi.json`, `scripts/export-openapi.ps1` y los pasos de CI que exportaban el contrato.
- `ApiHostService` y `JwtSigningKeyProvider` del escritorio, y los paquetes `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.OpenApi` y `Microsoft.AspNetCore.Mvc.Testing`.
- Lo que solo usaba la API: `AuthSessionService` e `IAccessTokenIssuer` (sesiones con token de refresco) y la consulta de códigos de barras (`LookupBarcodeHandler`, `IBarcodeLookup`, `OpenFoodFactsBarcodeLookup`, `CachedBarcodeLookup`).
- El documento 08 y los ADR 018 a 021.

La evaluación periódica de alertas, que corría en el host de la API, pasa a `AlertEvaluationService` en el escritorio, con el mismo comportamiento: una pasada al iniciar y luego cada hora.

## Alternativas

- **Conservar la API sin cliente:** deja un puerto abierto en la red y código sin uso que hay que mantener y probar.
- **Mantener la app móvil junto al bot:** duplica interfaz y esfuerzo para el mismo objetivo.

## Consecuencias

- La PC ya no escucha conexiones entrantes; la superficie de ataque se reduce a las conexiones salientes del asistente.
- Sin el bot configurado no hay acceso remoto; la app de escritorio funciona igual que antes.
- El campo «código de barras» del artículo se conserva; solo se pierde el autocompletado desde Open Food Facts.
- La entidad `RefreshToken` y su tabla se retiraron después, con aprobación del usuario, mediante la migración `RemoveRefreshTokens` (2026-12-09). Antes se respaldó la carpeta de datos; la migración solo borra `refresh_tokens` y sus índices, y una prueba con SQLCipher real verifica que las demás tablas conservan todas sus filas.
- Reemplaza a ADR-004, ADR-009, ADR-011 y ADR-018 a ADR-021, y modifica ADR-001, ADR-008 y ADR-012.
