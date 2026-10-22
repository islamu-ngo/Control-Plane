// ABOUTME: Builds the closed Event Compose graph and transient Coolify environment from typed intent.
// ABOUTME: Resolves secret references server-side and never embeds plaintext values in persisted Compose or audit data.

using System.Data.Common;
using System.Globalization;
using System.Text;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.Provisioning;

internal sealed class EventStackManifestBuilder(
    IDeploymentSecretResolver secretResolver,
    IOptions<EventStackOptions> options)
    : IEventStackManifestBuilder
{
    public async Task<CommandResult<EventStackManifest>> BuildAsync(
        EventDeploymentSpecification specification,
        string resourcePrefix,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.Identity.Mode == EventKeycloakMode.Managed)
        {
            return Failed(
                "managed_keycloak_endpoint_not_specified",
                "Managed Keycloak provisioning requires an approved public identity endpoint.");
        }

        var database = await ResolveAsync(
            specification.Secrets.DatabaseCredentials,
            ["runtimeUsername", "runtimePassword", "migratorUsername", "migratorPassword", "database"],
            cancellationToken);
        if (!database.IsSuccess)
        {
            return Failed(database.Error!);
        }

        if (string.Equals(database.Value!["runtimeUsername"], database.Value["migratorUsername"],
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(database.Value["runtimePassword"], database.Value["migratorPassword"],
                StringComparison.Ordinal)
            // Event trims these values, but PostgreSQL initializes them literally.
            || database.Value.Values.Any(value => value.Contains('\0') || value != value.Trim()))
        {
            return Failed("deployment_database_roles_not_separated",
                "Database runtime and migrator credentials must be valid and independently scoped.");
        }

        IReadOnlyDictionary<string, string>? authority = null;
        if (specification.LocationPrivacyErasureDurabilityMode
            == LocationPrivacyErasureDurabilityMode.RetainedAuthority)
        {
            var authorityResult = await ResolveAsync(
                specification.Secrets.LocationPrivacyAuthority!,
                ["username", "password", "database"],
                cancellationToken);
            if (!authorityResult.IsSuccess)
            {
                return Failed(AuthoritySecretError());
            }

            authority = authorityResult.Value!;
        }

        var setup = await ResolveAsync(
            specification.Secrets.SetupToken,
            ["value"],
            cancellationToken);
        if (!setup.IsSuccess)
        {
            return Failed(setup.Error!);
        }

        var keycloakClient = await ResolveAsync(
            specification.Secrets.KeycloakClientSecret,
            ["value"],
            cancellationToken);
        if (!keycloakClient.IsSuccess)
        {
            return Failed(keycloakClient.Error!);
        }

        var environment = new List<CoolifyServiceEnvironmentVariable>
        {
            Secret("DATABASE_RUNTIME_USERNAME", database.Value["runtimeUsername"]),
            Secret("DATABASE_RUNTIME_PASSWORD", database.Value["runtimePassword"]),
            Secret("DATABASE_MIGRATOR_USERNAME", database.Value["migratorUsername"]),
            Secret("DATABASE_MIGRATOR_PASSWORD", database.Value["migratorPassword"]),
            Secret("DATABASE_NAME", database.Value["database"]),
            Secret("SETUP_SECRET", setup.Value!["value"]),
            Secret("KEYCLOAK_BLAZOR_CLIENT_SECRET", keycloakClient.Value!["value"]),
            Plain("EVENT_VERSION", specification.EventVersion),
            Plain("PUBLIC_BASE_URL", specification.Domains.PublicBaseUri.AbsoluteUri.TrimEnd('/')),
            Plain(
                "CONTROL_PLANE_PUBLIC_ORIGIN",
                specification.Domains.AdminHostname is null
                    ? specification.Domains.PublicBaseUri.AbsoluteUri.TrimEnd('/')
                    : $"https://{specification.Domains.AdminHostname}"),
            Plain("TENANT_HOSTNAME", specification.Domains.TenantHostname),
            Plain("KEYCLOAK_ENDPOINT", specification.Identity.ExternalEndpoint!.AbsoluteUri.TrimEnd('/')),
            Plain("KEYCLOAK_REALM", specification.Identity.ExternalRealm!),
            Plain("REDIS_CONNECTION_STRING", "redis:6379"),
            Plain("API_ENDPOINT", "http://event-api:8080/"),
            Plain("SETUP_SECRET_REQUIRED", "true"),
            Plain("DEPLOYMENT_MODE", specification.EventDeploymentMode.ToString())
        };
        if (authority is not null)
        {
            CommandResult<string> connectionString = AuthorityConnectionString(authority);
            if (!connectionString.IsSuccess)
            {
                return Failed(connectionString.Error!);
            }

            environment.Add(Secret("LOCATION_PRIVACY_AUTHORITY_USERNAME", authority["username"]));
            environment.Add(Secret("LOCATION_PRIVACY_AUTHORITY_PASSWORD", authority["password"]));
            environment.Add(Secret("LOCATION_PRIVACY_AUTHORITY_DATABASE", authority["database"]));
            environment.Add(Secret(
                "LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING",
                connectionString.Value!));
        }

        var optionalResult = await AddOptionalEnvironmentAsync(
            specification,
            environment,
            cancellationToken);
        if (!optionalResult.IsSuccess)
        {
            return Failed(optionalResult.Error!);
        }

        var allocation = Allocation(specification.ResourceProfile);
        var compose = BuildCompose(
            resourcePrefix,
            specification,
            allocation,
            options.Value);
        var domains = new[]
        {
            new CoolifyServiceDomain("event-ui", string.Join(',', Domains(specification)))
        };
        return CommandResult<EventStackManifest>.Succeeded(new EventStackManifest(
            compose,
            environment.OrderBy(value => value.Key, StringComparer.Ordinal).ToArray(),
            domains));
    }

    private async Task<CommandResult<bool>> AddOptionalEnvironmentAsync(
        EventDeploymentSpecification specification,
        ICollection<CoolifyServiceEnvironmentVariable> environment,
        CancellationToken cancellationToken)
    {
        if (specification.Secrets.Redis is not null)
        {
            var redis = await ResolveAsync(specification.Secrets.Redis, ["password"], cancellationToken);
            if (!redis.IsSuccess)
            {
                return CommandResult<bool>.Failed(redis.Error!);
            }

            environment.Add(Secret("REDIS_PASSWORD", redis.Value!["password"]));
            environment.Add(Secret(
                "REDIS_CONNECTION_STRING",
                $"redis:6379,password={redis.Value["password"]}"));
        }

        if (specification.Storage.Mode == EventStorageMode.S3Compatible)
        {
            var storage = await ResolveAsync(
                specification.Secrets.ObjectStorage!,
                ["accessKeyId", "secretAccessKey", "region", "bucketName"],
                cancellationToken);
            if (!storage.IsSuccess)
            {
                return CommandResult<bool>.Failed(storage.Error!);
            }

            environment.Add(Plain("STORAGE_S3_ENDPOINT", specification.Storage.ExternalEndpoint!.AbsoluteUri));
            environment.Add(Plain("STORAGE_S3_PUBLIC_ENDPOINT", specification.Storage.ExternalEndpoint.AbsoluteUri));
            environment.Add(Plain("STORAGE_S3_REGION", storage.Value!["region"]));
            environment.Add(Plain("STORAGE_S3_BUCKET_NAME", storage.Value["bucketName"]));
            environment.Add(Secret("STORAGE_S3_ACCESS_KEY_ID", storage.Value["accessKeyId"]));
            environment.Add(Secret("STORAGE_S3_SECRET_ACCESS_KEY", storage.Value["secretAccessKey"]));
        }

        if (specification.Email.Mode == EventEmailMode.ExternalSmtp)
        {
            var smtp = await ResolveAsync(
                specification.Secrets.Smtp!,
                ["username", "password", "fromAddress", "fromName", "encryption"],
                cancellationToken);
            if (!smtp.IsSuccess)
            {
                return CommandResult<bool>.Failed(smtp.Error!);
            }

            environment.Add(Plain("MAIL_SMTP_HOST", specification.Email.Host!));
            environment.Add(Plain(
                "MAIL_SMTP_PORT",
                specification.Email.Port!.Value.ToString(CultureInfo.InvariantCulture)));
            environment.Add(Secret("MAIL_SMTP_USERNAME", smtp.Value!["username"]));
            environment.Add(Secret("MAIL_SMTP_PASSWORD", smtp.Value["password"]));
            environment.Add(Plain("MAIL_SMTP_FROM_ADDRESS", smtp.Value["fromAddress"]));
            environment.Add(Plain("MAIL_SMTP_FROM_NAME", smtp.Value["fromName"]));
            environment.Add(Plain("MAIL_SMTP_ENCRYPTION", smtp.Value["encryption"]));
        }

        return CommandResult<bool>.Succeeded(true);
    }

    private async Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
        string reference,
        IReadOnlyCollection<string> requiredKeys,
        CancellationToken cancellationToken)
    {
        var result = await secretResolver.ResolveAsync(reference, cancellationToken);
        if (!result.IsSuccess)
        {
            return result;
        }

        return requiredKeys.All(key =>
                result.Value!.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
            ? result
            : CommandResult<IReadOnlyDictionary<string, string>>.Failed(new ApplicationError(
                "deployment_secret_payload_incomplete",
                ApplicationErrorCategory.Dependency,
                "A required deployment secret payload is incomplete."));
    }

    private static string BuildCompose(
        string resourcePrefix,
        EventDeploymentSpecification specification,
        ResourceAllocation allocation,
        EventStackOptions settings)
    {
        var version = specification.EventVersion;
        var builder = new StringBuilder(10_240);
        builder.Append("name: ").AppendLine(resourcePrefix);
        builder.AppendLine("services:");
        builder.AppendLine("  postgres:");
        builder.AppendLine("    image: postgres:18-alpine");
        builder.AppendLine("    restart: unless-stopped");
        builder.AppendLine("    environment:");
        builder.AppendLine("      POSTGRES_USER: ${DATABASE_MIGRATOR_USERNAME}");
        builder.AppendLine("      POSTGRES_PASSWORD: ${DATABASE_MIGRATOR_PASSWORD}");
        builder.AppendLine("      POSTGRES_DB: ${DATABASE_NAME}");
        builder.AppendLine("    volumes:");
        builder.AppendLine("      - postgres-data:/var/lib/postgresql");
        builder.AppendLine("    healthcheck:");
        builder.AppendLine("      test: [\"CMD-SHELL\", \"pg_isready -U $$POSTGRES_USER -d $$POSTGRES_DB\"]");
        builder.AppendLine("      interval: 5s");
        builder.AppendLine("      timeout: 5s");
        builder.AppendLine("      retries: 10");
        builder.AppendLine("    deploy:");
        builder.AppendLine("      resources:");
        builder.AppendLine("        limits:");
        builder.Append("          cpus: \"").Append(Cpu(allocation.DatabaseCpuMillicores)).AppendLine("\"");
        builder.Append("          memory: ").Append(allocation.DatabaseMemoryMiB).AppendLine("M");
        if (specification.LocationPrivacyErasureDurabilityMode
            == LocationPrivacyErasureDurabilityMode.RetainedAuthority)
        {
            builder.AppendLine("  location-privacy-authority-postgres:");
            builder.AppendLine("    image: postgres:18-alpine");
            builder.AppendLine("    restart: unless-stopped");
            builder.AppendLine("    environment:");
            builder.AppendLine("      POSTGRES_USER: ${LOCATION_PRIVACY_AUTHORITY_USERNAME}");
            builder.AppendLine("      POSTGRES_PASSWORD: ${LOCATION_PRIVACY_AUTHORITY_PASSWORD}");
            builder.AppendLine("      POSTGRES_DB: ${LOCATION_PRIVACY_AUTHORITY_DATABASE}");
            builder.AppendLine("    volumes:");
            builder.AppendLine("      - location-privacy-authority-postgres-data:/var/lib/postgresql");
            builder.AppendLine("    healthcheck:");
            builder.AppendLine("      test: [\"CMD-SHELL\", \"pg_isready -U $$POSTGRES_USER -d $$POSTGRES_DB\"]");
            builder.AppendLine("      interval: 5s");
            builder.AppendLine("      timeout: 5s");
            builder.AppendLine("      retries: 10");
            builder.AppendLine("    deploy:");
            builder.AppendLine("      resources:");
            builder.AppendLine("        limits:");
            builder.Append("          cpus: \"").Append(Cpu(allocation.DatabaseCpuMillicores)).AppendLine("\"");
            builder.Append("          memory: ").Append(allocation.DatabaseMemoryMiB).AppendLine("M");
        }

        builder.AppendLine("  redis:");
        builder.AppendLine("    image: redis:7-alpine");
        builder.AppendLine("    restart: unless-stopped");
        builder.AppendLine("    environment:");
        builder.AppendLine("      REDIS_PASSWORD: ${REDIS_PASSWORD:-}");
        builder.AppendLine("    command: [\"/bin/sh\", \"-c\", \"exec redis-server --appendonly yes $${REDIS_PASSWORD:+--requirepass \\\"$$REDIS_PASSWORD\\\"}\"]");
        builder.AppendLine("    volumes:");
        builder.AppendLine("      - redis-data:/data");
        builder.AppendLine("    healthcheck:");
        builder.AppendLine("      test: [\"CMD-SHELL\", \"redis-cli $${REDIS_PASSWORD:+-a \\\"$$REDIS_PASSWORD\\\"} ping\"]");
        builder.AppendLine("      interval: 5s");
        builder.AppendLine("      timeout: 3s");
        builder.AppendLine("      retries: 10");
        builder.AppendLine("    deploy:");
        builder.AppendLine("      resources:");
        builder.AppendLine("        limits:");
        builder.Append("          memory: ").Append(allocation.RedisMemoryMiB).AppendLine("M");
        builder.AppendLine("  event-migration:");
        builder.Append("    image: ").Append(settings.MigrationImageRepository).Append(':').AppendLine(version);
        builder.AppendLine("    restart: \"no\"");
        AppendDatabaseEnvironment(builder, "Migrator", "MIGRATOR");
        AppendErasureDurabilityEnvironment(builder, specification);
        builder.AppendLine("    depends_on:");
        builder.AppendLine("      postgres:");
        builder.AppendLine("        condition: service_healthy");
        if (specification.LocationPrivacyErasureDurabilityMode
            == LocationPrivacyErasureDurabilityMode.RetainedAuthority)
        {
            builder.AppendLine("      location-privacy-authority-postgres:");
            builder.AppendLine("        condition: service_healthy");
        }

        builder.AppendLine("  event-api:");
        builder.Append("    image: ").Append(settings.ApiImageRepository).Append(':').AppendLine(version);
        builder.AppendLine("    restart: unless-stopped");
        AppendDatabaseEnvironment(builder, "Runtime", "RUNTIME");
        AppendErasureDurabilityEnvironment(builder, specification);
        builder.AppendLine("      ASPNETCORE_URLS: http://+:8080");
        builder.AppendLine("      ASPNETCORE_ENVIRONMENT: Production");
        builder.AppendLine("      ConnectionStrings__cache: ${REDIS_CONNECTION_STRING}");
        builder.AppendLine("      SETUP_SECRET: ${SETUP_SECRET}");
        builder.AppendLine("      SETUP_SECRET_REQUIRED: ${SETUP_SECRET_REQUIRED}");
        builder.AppendLine("      DEPLOYMENT_MODE: ${DEPLOYMENT_MODE}");
        builder.AppendLine("      PublicBaseUrl: ${PUBLIC_BASE_URL}");
        builder.AppendLine("      CONTROL_PLANE_PUBLIC_ORIGIN: ${CONTROL_PLANE_PUBLIC_ORIGIN}");
        builder.AppendLine("      CONTROL_PLANE_MANAGED_MODE: ${CONTROL_PLANE_MANAGED_MODE:-false}");
        builder.AppendLine("      CONTROL_PLANE_URL: ${CONTROL_PLANE_URL:-}");
        builder.AppendLine("      CONTROL_PLANE_INSTANCE_ID: ${CONTROL_PLANE_INSTANCE_ID:-}");
        builder.AppendLine("      CONTROL_PLANE_REGISTRATION_TOKEN: ${CONTROL_PLANE_REGISTRATION_TOKEN:-}");
        builder.AppendLine("      Keycloak__Authority: ${KEYCLOAK_ENDPOINT}/realms/${KEYCLOAK_REALM}");
        builder.AppendLine("      Keycloak__MetadataAddress: ${KEYCLOAK_ENDPOINT}/realms/${KEYCLOAK_REALM}/.well-known/openid-configuration");
        AppendOptionalApiEnvironment(builder, specification);
        builder.AppendLine("    volumes:");
        if (specification.Storage.Mode == EventStorageMode.LocalPersistent)
        {
            builder.AppendLine("      - event-storage:/app/storage-data/local");
        }

        builder.AppendLine("    depends_on:");
        builder.AppendLine("      event-migration:");
        builder.AppendLine("        condition: service_completed_successfully");
        builder.AppendLine("      redis:");
        builder.AppendLine("        condition: service_healthy");
        builder.AppendLine("    deploy:");
        builder.AppendLine("      resources:");
        builder.AppendLine("        limits:");
        builder.Append("          cpus: \"").Append(Cpu(allocation.ApiCpuMillicores)).AppendLine("\"");
        builder.Append("          memory: ").Append(allocation.ApiMemoryMiB).AppendLine("M");
        builder.AppendLine("  event-ui:");
        builder.Append("    image: ").Append(settings.BlazorImageRepository).Append(':').AppendLine(version);
        builder.AppendLine("    restart: unless-stopped");
        builder.AppendLine("    environment:");
        builder.AppendLine("      SecretProvider__Provider: Environment");
        builder.AppendLine("      ASPNETCORE_URLS: http://+:8080");
        builder.AppendLine("      ASPNETCORE_ENVIRONMENT: Production");
        builder.AppendLine("      API_ENDPOINT: ${API_ENDPOINT}");
        builder.AppendLine("      Keycloak__Authority: ${KEYCLOAK_ENDPOINT}/realms/${KEYCLOAK_REALM}");
        builder.AppendLine("      Keycloak__MetadataAddress: ${KEYCLOAK_ENDPOINT}/realms/${KEYCLOAK_REALM}/.well-known/openid-configuration");
        builder.AppendLine("      Keycloak__Realm: ${KEYCLOAK_REALM}");
        builder.AppendLine("      Keycloak__ClientId: islamu-event-blazor");
        builder.AppendLine("      Keycloak__ClientSecret: ${KEYCLOAK_BLAZOR_CLIENT_SECRET}");
        builder.AppendLine("      ConnectionStrings__cache: ${REDIS_CONNECTION_STRING}");
        builder.AppendLine("      PublicBaseUrl: ${PUBLIC_BASE_URL}");
        builder.AppendLine("      Bff__AdminHosts__0: ${CONTROL_PLANE_PUBLIC_ORIGIN}");
        builder.AppendLine("    volumes:");
        builder.AppendLine("      - data-protection:/app/data-protection");
        if (specification.Storage.Mode == EventStorageMode.LocalPersistent)
        {
            builder.AppendLine("      - event-storage:/app/storage-data/local");
        }

        builder.AppendLine("    depends_on:");
        builder.AppendLine("      event-api:");
        builder.AppendLine("        condition: service_started");
        builder.AppendLine("    deploy:");
        builder.AppendLine("      resources:");
        builder.AppendLine("        limits:");
        builder.Append("          cpus: \"").Append(Cpu(allocation.UiCpuMillicores)).AppendLine("\"");
        builder.Append("          memory: ").Append(allocation.UiMemoryMiB).AppendLine("M");
        builder.AppendLine("volumes:");
        builder.AppendLine("  postgres-data:");
        if (specification.LocationPrivacyErasureDurabilityMode
            == LocationPrivacyErasureDurabilityMode.RetainedAuthority)
        {
            builder.AppendLine("  location-privacy-authority-postgres-data:");
        }

        builder.AppendLine("  redis-data:");
        builder.AppendLine("  data-protection:");
        if (specification.Storage.Mode == EventStorageMode.LocalPersistent)
        {
            builder.AppendLine("  event-storage:");
        }

        return builder.ToString();
    }

    private static void AppendDatabaseEnvironment(StringBuilder builder, string role, string variablePrefix)
    {
        builder.AppendLine("    environment:");
        builder.AppendLine("      SecretProvider__Provider: Environment");
        builder.AppendLine("      Database__Provider: PostgreSql");
        builder.AppendLine("      Database__Host: postgres");
        builder.AppendLine("      Database__Port: 5432");
        builder.AppendLine("      Database__Database: ${DATABASE_NAME}");
        builder.AppendLine("      Database__Schema: islamu_event");
        builder.AppendLine("      Database__TlsMode: Prefer");
        builder.AppendLine("      Database__TrustServerCertificate: \"false\"");
        builder.Append("      Database__").Append(role).Append("__Username: ${DATABASE_")
            .Append(variablePrefix).AppendLine("_USERNAME}");
        builder.Append("      Database__").Append(role).Append("__Password: ${DATABASE_")
            .Append(variablePrefix).AppendLine("_PASSWORD}");
    }

    private static void AppendErasureDurabilityEnvironment(
        StringBuilder builder,
        EventDeploymentSpecification specification)
    {
        builder.Append("      LocationPrivacy__ErasureDurability__Mode: ")
            .AppendLine(specification.LocationPrivacyErasureDurabilityMode.ToString());
        if (specification.LocationPrivacyErasureDurabilityMode
            == LocationPrivacyErasureDurabilityMode.RetainedAuthority)
        {
            builder.AppendLine("      ConnectionStrings__LocationPrivacyAuthority: ${LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING}");
        }
    }

    private static void AppendOptionalApiEnvironment(
        StringBuilder builder,
        EventDeploymentSpecification specification)
    {
        if (specification.Storage.Mode == EventStorageMode.LocalPersistent)
        {
            builder.AppendLine("      Storage__Local__RootPath: /app/storage-data/local");
            builder.AppendLine("      Storage__Local__CreateRootIfMissing: \"true\"");
        }
        else
        {
            builder.AppendLine("      S3Settings__Endpoint: ${STORAGE_S3_ENDPOINT}");
            builder.AppendLine("      S3Settings__PublicEndpoint: ${STORAGE_S3_PUBLIC_ENDPOINT}");
            builder.AppendLine("      S3Settings__Region: ${STORAGE_S3_REGION}");
            builder.AppendLine("      S3Settings__BucketName: ${STORAGE_S3_BUCKET_NAME}");
            builder.AppendLine("      S3Settings__AccessKeyId: ${STORAGE_S3_ACCESS_KEY_ID}");
            builder.AppendLine("      S3Settings__SecretAccessKey: ${STORAGE_S3_SECRET_ACCESS_KEY}");
        }

        if (specification.Email.Mode == EventEmailMode.ExternalSmtp)
        {
            builder.AppendLine("      MAIL_SMTP_HOST: ${MAIL_SMTP_HOST}");
            builder.AppendLine("      MAIL_SMTP_PORT: ${MAIL_SMTP_PORT}");
            builder.AppendLine("      MAIL_SMTP_USERNAME: ${MAIL_SMTP_USERNAME}");
            builder.AppendLine("      MAIL_SMTP_PASSWORD: ${MAIL_SMTP_PASSWORD}");
            builder.AppendLine("      MAIL_SMTP_ENCRYPTION: ${MAIL_SMTP_ENCRYPTION}");
            builder.AppendLine("      MAIL_SMTP_FROM_ADDRESS: ${MAIL_SMTP_FROM_ADDRESS}");
            builder.AppendLine("      MAIL_SMTP_FROM_NAME: ${MAIL_SMTP_FROM_NAME}");
        }
    }

    private static IEnumerable<string> Domains(EventDeploymentSpecification specification)
    {
        yield return specification.Domains.PublicBaseUri.AbsoluteUri.TrimEnd('/');
        yield return $"https://{specification.Domains.TenantHostname}";
        if (specification.Domains.AdminHostname is not null)
        {
            yield return $"https://{specification.Domains.AdminHostname}";
        }
    }

    private static ResourceAllocation Allocation(EventResourceProfile profile) =>
        profile switch
        {
            EventResourceProfile.Small => new(500, 512, 250, 256, 500, 1_024, 128),
            EventResourceProfile.Standard => new(1_000, 1_024, 500, 512, 1_000, 2_048, 256),
            EventResourceProfile.Large => new(2_000, 2_048, 1_000, 1_024, 2_000, 4_096, 512),
            _ => throw new InvalidOperationException("The Event resource profile is unsupported.")
        };

    private static string Cpu(int millicores) =>
        (millicores / 1_000m).ToString("0.###", CultureInfo.InvariantCulture);

    private static CoolifyServiceEnvironmentVariable Plain(string key, string value) =>
        new(key, value, false);

    private static CoolifyServiceEnvironmentVariable Secret(string key, string value) =>
        new(key, value, true);

    private static CommandResult<string> AuthorityConnectionString(
        IReadOnlyDictionary<string, string> authority)
    {
        try
        {
            var builder = new DbConnectionStringBuilder
            {
                ["Host"] = "location-privacy-authority-postgres",
                ["Port"] = 5432,
                ["Database"] = authority["database"],
                ["Username"] = authority["username"],
                ["Password"] = authority["password"]
            };
            return CommandResult<string>.Succeeded(builder.ConnectionString);
        }
        catch (ArgumentException)
        {
            return CommandResult<string>.Failed(AuthoritySecretError());
        }
    }

    private static ApplicationError AuthoritySecretError() =>
        new(
            "location_privacy_authority_secret_invalid",
            ApplicationErrorCategory.Dependency,
            "The retained authority database credential is unavailable.");

    private static CommandResult<EventStackManifest> Failed(ApplicationError error) =>
        CommandResult<EventStackManifest>.Failed(error);

    private static CommandResult<EventStackManifest> Failed(string code, string message) =>
        Failed(new ApplicationError(code, ApplicationErrorCategory.Validation, message));

    private sealed record ResourceAllocation(
        int ApiCpuMillicores,
        int ApiMemoryMiB,
        int UiCpuMillicores,
        int UiMemoryMiB,
        int DatabaseCpuMillicores,
        int DatabaseMemoryMiB,
        int RedisMemoryMiB);
}
