# Servidor de Inventario del Hogar (T-15.03): asistente de Telegram, avisos y
# sincronización con la app de escritorio sobre PostgreSQL. Sin puertos abiertos.
# Se construye desde la raíz del repositorio:
#   docker build -f deploy/server/Dockerfile -t home-inventory-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/HomeInventory.Domain/ src/HomeInventory.Domain/
COPY src/HomeInventory.Application/ src/HomeInventory.Application/
COPY src/HomeInventory.Infrastructure/ src/HomeInventory.Infrastructure/
COPY src/HomeInventory.Server/ src/HomeInventory.Server/
RUN dotnet publish src/HomeInventory.Server/HomeInventory.Server.csproj \
    -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app ./
# Usuario sin privilegios; /data guarda el registro de auditoría del bot y el
# control de mensajes ya procesados de Telegram.
RUN mkdir -p /data && chown app:app /data
USER app
ENV HI_DATA_DIR=/data
VOLUME ["/data"]
HEALTHCHECK --interval=1m --timeout=10s --start-period=2m \
  CMD test -n "$(find /data/heartbeat -mmin -2 2>/dev/null)" || exit 1
ENTRYPOINT ["dotnet", "HomeInventory.Server.dll"]
