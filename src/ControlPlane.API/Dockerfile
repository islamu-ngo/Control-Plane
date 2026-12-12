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

FROM mcr.microsoft.com/dotnet/sdk:10.0.301@sha256:ea8bde36c11b6e7eec2656d0e59101d4462f6bd630730f2c8201ed0572b295d5 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["src/ControlPlane.API/ControlPlane.API.csproj", "src/ControlPlane.API/"]
COPY ["src/ControlPlane.API/packages.lock.json", "src/ControlPlane.API/"]
COPY ["src/ControlPlane.Application/ControlPlane.Application.csproj", "src/ControlPlane.Application/"]
COPY ["src/ControlPlane.Application/packages.lock.json", "src/ControlPlane.Application/"]
COPY ["src/ControlPlane.Domain/ControlPlane.Domain.csproj", "src/ControlPlane.Domain/"]
COPY ["src/ControlPlane.Domain/packages.lock.json", "src/ControlPlane.Domain/"]
COPY ["src/ControlPlane.Infrastructure/ControlPlane.Infrastructure.csproj", "src/ControlPlane.Infrastructure/"]
COPY ["src/ControlPlane.Infrastructure/packages.lock.json", "src/ControlPlane.Infrastructure/"]
COPY ["src/ControlPlane.Persistence/ControlPlane.Persistence.csproj", "src/ControlPlane.Persistence/"]
COPY ["src/ControlPlane.Persistence/packages.lock.json", "src/ControlPlane.Persistence/"]
COPY ["src/ControlPlane.ServiceDefaults/ControlPlane.ServiceDefaults.csproj", "src/ControlPlane.ServiceDefaults/"]
COPY ["src/ControlPlane.ServiceDefaults/packages.lock.json", "src/ControlPlane.ServiceDefaults/"]
RUN dotnet restore "src/ControlPlane.API/ControlPlane.API.csproj" --locked-mode

COPY ["src/ControlPlane.API/", "src/ControlPlane.API/"]
COPY ["src/ControlPlane.Application/", "src/ControlPlane.Application/"]
COPY ["src/ControlPlane.Domain/", "src/ControlPlane.Domain/"]
COPY ["src/ControlPlane.Infrastructure/", "src/ControlPlane.Infrastructure/"]
COPY ["src/ControlPlane.Persistence/", "src/ControlPlane.Persistence/"]
COPY ["src/ControlPlane.ServiceDefaults/", "src/ControlPlane.ServiceDefaults/"]

WORKDIR /src/src/ControlPlane.API
RUN dotnet publish "ControlPlane.API.csproj" \
    --configuration "$BUILD_CONFIGURATION" \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ControlPlane.API.dll"]
