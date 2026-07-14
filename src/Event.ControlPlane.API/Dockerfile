# ABOUTME: Builds the private Control Plane API and its API-hosted durable workers.
# ABOUTME: Runs non-root with only credential state and temporary files writable at runtime.

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:7644f992230d35cf230017189d4038c0ae0f7388b13f4f7ae1900a155bafb597 AS base
USER root
WORKDIR /app
RUN mkdir -p \
      /var/lib/event-control-plane/data-protection-keys \
      /var/lib/event-control-plane/credentials \
    && chown -R "$APP_UID:$APP_UID" /var/lib/event-control-plane
COPY --chmod=0555 docker/healthcheck.sh /usr/local/bin/control-plane-healthcheck
ENV ASPNETCORE_HTTP_PORTS=8080;9090 \
    DOTNET_EnableDiagnostics=0 \
    HEALTHCHECK_PORT=8080 \
    HEALTHCHECK_PATH=/alive
USER $APP_UID
EXPOSE 8080 9090
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
  CMD ["/bin/bash", "/usr/local/bin/control-plane-healthcheck"]

FROM mcr.microsoft.com/dotnet/sdk:10.0.300@sha256:c0790639332692a0d56cdd81ed581cfd24d040d9839764c138994866df89a3b6 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["src/Event.ControlPlane.API/Event.ControlPlane.API.csproj", "src/Event.ControlPlane.API/"]
COPY ["src/Event.ControlPlane.API/packages.lock.json", "src/Event.ControlPlane.API/"]
COPY ["src/Event.ControlPlane.Application/Event.ControlPlane.Application.csproj", "src/Event.ControlPlane.Application/"]
COPY ["src/Event.ControlPlane.Application/packages.lock.json", "src/Event.ControlPlane.Application/"]
COPY ["src/Event.ControlPlane.Domain/Event.ControlPlane.Domain.csproj", "src/Event.ControlPlane.Domain/"]
COPY ["src/Event.ControlPlane.Domain/packages.lock.json", "src/Event.ControlPlane.Domain/"]
COPY ["src/Event.ControlPlane.Infrastructure/Event.ControlPlane.Infrastructure.csproj", "src/Event.ControlPlane.Infrastructure/"]
COPY ["src/Event.ControlPlane.Infrastructure/packages.lock.json", "src/Event.ControlPlane.Infrastructure/"]
COPY ["src/Event.ControlPlane.Persistence/Event.ControlPlane.Persistence.csproj", "src/Event.ControlPlane.Persistence/"]
COPY ["src/Event.ControlPlane.Persistence/packages.lock.json", "src/Event.ControlPlane.Persistence/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/Event.ControlPlane.ServiceDefaults.csproj", "src/Event.ControlPlane.ServiceDefaults/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/packages.lock.json", "src/Event.ControlPlane.ServiceDefaults/"]
RUN dotnet restore "src/Event.ControlPlane.API/Event.ControlPlane.API.csproj" --locked-mode

COPY ["src/Event.ControlPlane.API/", "src/Event.ControlPlane.API/"]
COPY ["src/Event.ControlPlane.Application/", "src/Event.ControlPlane.Application/"]
COPY ["src/Event.ControlPlane.Domain/", "src/Event.ControlPlane.Domain/"]
COPY ["src/Event.ControlPlane.Infrastructure/", "src/Event.ControlPlane.Infrastructure/"]
COPY ["src/Event.ControlPlane.Persistence/", "src/Event.ControlPlane.Persistence/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/", "src/Event.ControlPlane.ServiceDefaults/"]

WORKDIR /src/src/Event.ControlPlane.API
RUN dotnet publish "Event.ControlPlane.API.csproj" \
    --configuration "$BUILD_CONFIGURATION" \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Event.ControlPlane.API.dll"]
