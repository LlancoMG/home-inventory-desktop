# ADR-018 · Spike de MAUI en Android (T-6.01)

Estado: Aceptada
Fecha: 2026-11-01

## Contexto

ADR-004 eligió .NET MAUI solo para Android y dejó T-6.01 como spike para confirmarlo con un celular real. El riesgo principal es la estabilidad y la depuración en Android.

## Evidencia del spike

- `dotnet workload install maui-android` instaló la carga de trabajo sobre el SDK 10.0.400.
- Un proyecto `dotnet new maui` limitado a `net10.0-android` restauró y compiló en Debug sin advertencias ni errores.
- `InstallAndroidDependencies` descargó Android SDK y JDK 17; el build usó `-p:AndroidSdkDirectory` y `-p:JavaSdkDirectory`.
- Se generó `com.companyname.mauispike-Signed.apk` y se instaló en un **moto g32** (`ZY22HF53BR`, Android con depuración USB).
- El primer arranque falló con `No assemblies found in '.../.__override__/arm64-v8a'`: el APK de Debug usaba *Fast Deployment*. Se resolvió compilando con `-p:EmbedAssembliesIntoApk=true`.
- Con los ensamblados incrustados la app arranca, muestra la pantalla de bienvenida de MAUI y responde a los toques (botón con 20 pulsaciones); `logcat` no registra cierres.
- La captura de pantalla está en `%TEMP%\home-inventory-maui-spike\pantalla.png`.

## Decisión

Mantener .NET MAUI para Android y no activar el plan B (PWA o Avalonia). La decisión queda confirmada por la ejecución en un dispositivo real.

## Alternativas

- PWA instalable: menor fricción de despliegue, pero pierde acceso nativo a cámara y almacenamiento, y no reutiliza ViewModels de .NET.
- Avalonia para Android: menos maduro en Android y sin el ecosistema MAUI; no hay evidencia de que resuelva mejor el riesgo.

## Consecuencias

- Se requiere Android SDK y JDK 17 además del workload; el build debe recibir sus rutas.
- Para instalar un APK de Debug manualmente hay que compilar con `-p:EmbedAssembliesIntoApk=true`; el despliegue normal desde el IDE usa Fast Deployment.
- El APK firmado se puede generar localmente; la firma de release queda para T-6.12.
- El proyecto del spike vive en `%TEMP%`; la estructura definitiva se crea en T-6.02.
