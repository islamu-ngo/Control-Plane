# ABOUTME: Builds the test-only graph-local Svix receiver with repository-pinned .NET images.
# ABOUTME: Runs non-root and exposes only the bounded receiver/control HTTP surface.

FROM mcr.microsoft.com/dotnet/sdk:10.0.301@sha256:ea8bde36c11b6e7eec2656d0e59101d4462f6bd630730f2c8201ed0572b295d5 AS build
WORKDIR /src
COPY ["global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/Event.ControlPlane.SvixReceiver.csproj", "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/"]
COPY ["tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/packages.lock.json", "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/"]
RUN dotnet restore "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/Event.ControlPlane.SvixReceiver.csproj" --locked-mode
COPY ["tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/", "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/"]
RUN dotnet publish "tests/Event.ControlPlane.PlatformDependencies.IntegrationTests/SvixReceiver/Event.ControlPlane.SvixReceiver.csproj" --configuration Release --output /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:7644f992230d35cf230017189d4038c0ae0f7388b13f4f7ae1900a155bafb597 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
USER $APP_UID
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Event.ControlPlane.SvixReceiver.dll"]
