# ABOUTME: Builds the one-shot Control Plane PostgreSQL migration service.
# ABOUTME: Runs non-root on a read-only-compatible filesystem and exits after migration completion.

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:7644f992230d35cf230017189d4038c0ae0f7388b13f4f7ae1900a155bafb597 AS base
USER root
WORKDIR /app
RUN mkdir -p \
      /var/lib/event-control-plane/data-protection-keys \
      /var/lib/event-control-plane/credentials \
    && chown -R "$APP_UID:$APP_UID" /var/lib/event-control-plane
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
USER $APP_UID
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0.301@sha256:ea8bde36c11b6e7eec2656d0e59101d4462f6bd630730f2c8201ed0572b295d5 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["src/Event.ControlPlane.MigrationService/Event.ControlPlane.MigrationService.csproj", "src/Event.ControlPlane.MigrationService/"]
COPY ["src/Event.ControlPlane.MigrationService/packages.lock.json", "src/Event.ControlPlane.MigrationService/"]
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
RUN dotnet restore "src/Event.ControlPlane.MigrationService/Event.ControlPlane.MigrationService.csproj" --locked-mode

COPY ["src/Event.ControlPlane.MigrationService/", "src/Event.ControlPlane.MigrationService/"]
COPY ["src/Event.ControlPlane.Application/", "src/Event.ControlPlane.Application/"]
COPY ["src/Event.ControlPlane.Domain/", "src/Event.ControlPlane.Domain/"]
COPY ["src/Event.ControlPlane.Infrastructure/", "src/Event.ControlPlane.Infrastructure/"]
COPY ["src/Event.ControlPlane.Persistence/", "src/Event.ControlPlane.Persistence/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/", "src/Event.ControlPlane.ServiceDefaults/"]

WORKDIR /src/src/Event.ControlPlane.MigrationService
RUN dotnet publish "Event.ControlPlane.MigrationService.csproj" \
    --configuration "$BUILD_CONFIGURATION" \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Event.ControlPlane.MigrationService.dll"]
