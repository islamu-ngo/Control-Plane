# ABOUTME: Builds the private Control Plane Interactive Server host from the repository root context.
# ABOUTME: Restores and publishes only the Client RCL, ServiceDefaults, and Blazor host projects.

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:7644f992230d35cf230017189d4038c0ae0f7388b13f4f7ae1900a155bafb597 AS base
USER root
WORKDIR /app
RUN mkdir -p \
      /var/lib/event-control-plane/bff-data-protection-keys \
      /var/lib/event-control-plane/bff-sessions \
    && chown -R "$APP_UID:$APP_UID" /var/lib/event-control-plane
COPY --chmod=0555 docker/healthcheck.sh /usr/local/bin/control-plane-healthcheck
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    HEALTHCHECK_PORT=8080 \
    HEALTHCHECK_PATH=/alive
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
  CMD ["/bin/bash", "/usr/local/bin/control-plane-healthcheck"]

FROM mcr.microsoft.com/dotnet/sdk:10.0.300@sha256:c0790639332692a0d56cdd81ed581cfd24d040d9839764c138994866df89a3b6 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj", "src/Event.ControlPlane.Blazor/"]
COPY ["src/Event.ControlPlane.Blazor/packages.lock.json", "src/Event.ControlPlane.Blazor/"]
COPY ["src/Event.ControlPlane.Client/Event.ControlPlane.Client.csproj", "src/Event.ControlPlane.Client/"]
COPY ["src/Event.ControlPlane.Client/packages.lock.json", "src/Event.ControlPlane.Client/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/Event.ControlPlane.ServiceDefaults.csproj", "src/Event.ControlPlane.ServiceDefaults/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/packages.lock.json", "src/Event.ControlPlane.ServiceDefaults/"]
RUN dotnet restore "src/Event.ControlPlane.Blazor/Event.ControlPlane.Blazor.csproj" --locked-mode

COPY ["src/Event.ControlPlane.Blazor/", "src/Event.ControlPlane.Blazor/"]
COPY ["src/Event.ControlPlane.Client/", "src/Event.ControlPlane.Client/"]
COPY ["src/Event.ControlPlane.ServiceDefaults/", "src/Event.ControlPlane.ServiceDefaults/"]

WORKDIR "/src/src/Event.ControlPlane.Blazor"
RUN dotnet publish "Event.ControlPlane.Blazor.csproj" \
    --configuration $BUILD_CONFIGURATION \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Event.ControlPlane.Blazor.dll"]
