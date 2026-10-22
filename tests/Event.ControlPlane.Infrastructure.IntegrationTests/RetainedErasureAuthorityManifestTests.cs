// ABOUTME: Proves the managed Event Compose graph models optional retained erasure authority without secret leakage.
// ABOUTME: Parses service, environment, dependency, and volume ownership instead of accepting string-only evidence.

using System.Data.Common;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Infrastructure.Provisioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class RetainedErasureAuthorityManifestTests
{
    [Test]
    [Category("EventBootstrapConfiguration")]
    public async Task PrimaryDatabaseConfiguration_IsRoleScopedAndNeverReachesTheUi()
    {
        EventStackManifest manifest = await BuildDefaultAsync();
        ComposeGraph graph = ComposeGraph.Parse(manifest.DockerCompose);

        await Assert.That(graph.Services["event-ui"].Environment.Keys.Any(key =>
            key.StartsWith("Database__", StringComparison.Ordinal)
            || key.StartsWith("POSTGRESQL_", StringComparison.Ordinal))).IsFalse();
        foreach (string service in new[] { "event-migration", "event-api", "event-ui" })
        {
            await Assert.That(graph.Services[service].Environment["SecretProvider__Provider"])
                .IsEqualTo("Environment");
        }

        await Assert.That(Owners(graph, "Database__Provider", "PostgreSql"))
            .IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(Owners(graph, "Database__Runtime__Username", "${DATABASE_RUNTIME_USERNAME}"))
            .IsEquivalentTo(["event-api"]);
        await Assert.That(Owners(graph, "Database__Runtime__Password", "${DATABASE_RUNTIME_PASSWORD}"))
            .IsEquivalentTo(["event-api"]);
        await Assert.That(Owners(graph, "Database__Migrator__Username", "${DATABASE_MIGRATOR_USERNAME}"))
            .IsEquivalentTo(["event-migration"]);
        await Assert.That(Owners(graph, "Database__Migrator__Password", "${DATABASE_MIGRATOR_PASSWORD}"))
            .IsEquivalentTo(["event-migration"]);
        foreach (string service in new[] { "event-api", "event-migration" })
        {
            await Assert.That(graph.Services[service].Environment["Database__Host"]).IsEqualTo("postgres");
            await Assert.That(graph.Services[service].Environment["Database__Database"])
                .IsEqualTo("${DATABASE_NAME}");
            await Assert.That(graph.Services[service].Environment["Database__Schema"]).IsEqualTo("islamu_event");
            await Assert.That(graph.Services[service].Environment["Database__TlsMode"]).IsEqualTo("Prefer");
        }

        await Assert.That(manifest.EnvironmentVariables.Single(value =>
            value.Key == "DATABASE_RUNTIME_PASSWORD").IsSecret).IsTrue();
        await Assert.That(manifest.EnvironmentVariables.Single(value =>
            value.Key == "DATABASE_MIGRATOR_PASSWORD").IsSecret).IsTrue();
        await Assert.That(manifest.DockerCompose).DoesNotContain("runtime-password-canary");
        await Assert.That(manifest.DockerCompose).DoesNotContain("application-password");
    }

    [Test]
    public async Task DefaultManifest_CharacterizesOneApplicationPostgresAndNoAuthorityResource()
    {
        EventStackManifest manifest = await BuildDefaultAsync();
        ComposeGraph graph = ComposeGraph.Parse(manifest.DockerCompose);

        await Assert.That(graph.Services.Keys)
            .IsEquivalentTo(["postgres", "redis", "event-migration", "event-api", "event-ui"]);
        await Assert.That(graph.Volumes)
            .IsEquivalentTo(["postgres-data", "redis-data", "data-protection", "event-storage"]);
        await Assert.That(graph.Services
                .Where(pair => pair.Value.Image.StartsWith("postgres:", StringComparison.Ordinal))
                .Select(pair => pair.Key))
            .IsEquivalentTo(["postgres"]);
        await Assert.That(graph.Services["postgres"].Volumes.Select(VolumeName))
            .IsEquivalentTo(["postgres-data"]);
        await Assert.That(graph.Services.Keys.Any(IsAuthorityName)).IsFalse();
        await Assert.That(graph.Volumes.Any(IsAuthorityName)).IsFalse();
        await Assert.That(graph.Services.Values
                .SelectMany(service => service.Environment.Keys)
                .Any(key => key == "ConnectionStrings__LocationPrivacyAuthority"))
            .IsFalse();
    }

    [Test]
    public async Task DefaultManifest_EmitsApplicationDatabaseModeOnlyToMigrationAndApi()
    {
        EventStackManifest manifest = await BuildDefaultAsync();
        ComposeGraph graph = ComposeGraph.Parse(manifest.DockerCompose);

        string[] owners = graph.Services
            .Where(pair => pair.Value.Environment.TryGetValue(
                "LocationPrivacy__ErasureDurability__Mode",
                out string? value) && value == "ApplicationDatabase")
            .Select(pair => pair.Key)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(owners).IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(KeyOwners(graph, "LocationPrivacy__ErasureDurability__Mode"))
            .IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(graph.Services["event-ui"].Environment.Keys.Any(IsAuthorityName)).IsFalse();
        await Assert.That(manifest.EnvironmentVariables.Any(variable =>
            IsAuthorityName(variable.Key) || IsAuthorityName(variable.Value))).IsFalse();
    }

    [Test]
    public async Task PostgreSql18_UsesVersionAwareParentVolumeRoot()
    {
        EventStackManifest manifest = await BuildDefaultAsync();
        ComposeGraph graph = ComposeGraph.Parse(manifest.DockerCompose);

        await Assert.That(graph.Services["postgres"].Volumes)
            .IsEquivalentTo(["postgres-data:/var/lib/postgresql"]);
        await Assert.That(graph.Services.Values.SelectMany(service => service.Volumes)
                .Any(volume => volume.EndsWith(":/var/lib/postgresql/data", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task RetainedManifest_AddsIndependentAuthorityOnlyToMigrationAndApi()
    {
        string marker = Guid.NewGuid().ToString("N");
        string username = $"authority-user;Password={marker}";
        string password = $"authority-password;Database={marker}\"quote";
        string database = $"authority-database;Host={marker}";
        var resolver = new RecordingSecretResolver(new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
            ["database"] = database
        });
        CommandResult<EventStackManifest> result = await BuildAsync(
            Specification(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                RecordingSecretResolver.AuthorityReference),
            resolver);

        await Assert.That(result.IsSuccess).IsTrue();
        EventStackManifest manifest = result.Value!;
        ComposeGraph graph = ComposeGraph.Parse(manifest.DockerCompose);
        await Assert.That(graph.Services.Keys).IsEquivalentTo([
            "postgres",
            "location-privacy-authority-postgres",
            "redis",
            "event-migration",
            "event-api",
            "event-ui"
        ]);
        await Assert.That(graph.Volumes).IsEquivalentTo([
            "postgres-data",
            "location-privacy-authority-postgres-data",
            "redis-data",
            "data-protection",
            "event-storage"
        ]);
        await Assert.That(graph.Services
                .Where(pair => pair.Value.Image.StartsWith("postgres:", StringComparison.Ordinal))
                .Select(pair => pair.Key))
            .IsEquivalentTo(["postgres", "location-privacy-authority-postgres"]);
        await Assert.That(graph.Services["postgres"].Volumes)
            .IsEquivalentTo(["postgres-data:/var/lib/postgresql"]);
        await Assert.That(graph.Services["location-privacy-authority-postgres"].Volumes)
            .IsEquivalentTo(["location-privacy-authority-postgres-data:/var/lib/postgresql"]);
        await Assert.That(graph.Services["location-privacy-authority-postgres"].Environment)
            .IsEquivalentTo(new Dictionary<string, string>
            {
                ["POSTGRES_USER"] = "${LOCATION_PRIVACY_AUTHORITY_USERNAME}",
                ["POSTGRES_PASSWORD"] = "${LOCATION_PRIVACY_AUTHORITY_PASSWORD}",
                ["POSTGRES_DB"] = "${LOCATION_PRIVACY_AUTHORITY_DATABASE}"
            });
        await Assert.That(graph.Services["event-migration"].Dependencies.Keys)
            .IsEquivalentTo(["postgres", "location-privacy-authority-postgres"]);
        await Assert.That(graph.Services["event-migration"].Dependencies["postgres"])
            .IsEqualTo("service_healthy");
        await Assert.That(graph.Services["event-migration"].Dependencies["location-privacy-authority-postgres"])
            .IsEqualTo("service_healthy");
        await Assert.That(graph.Services["location-privacy-authority-postgres"].Healthcheck["test"])
            .IsEqualTo("[\"CMD-SHELL\", \"pg_isready -U $$POSTGRES_USER -d $$POSTGRES_DB\"]");
        await Assert.That(graph.Services["event-api"].Dependencies.Keys)
            .IsEquivalentTo(["event-migration", "redis"]);
        await Assert.That(graph.Services["event-api"].Dependencies["event-migration"])
            .IsEqualTo("service_completed_successfully");

        string[] modeOwners = Owners(
            graph,
            "LocationPrivacy__ErasureDurability__Mode",
            "RetainedAuthority");
        string[] connectionOwners = Owners(
            graph,
            "ConnectionStrings__LocationPrivacyAuthority",
            "${LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING}");
        await Assert.That(modeOwners).IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(connectionOwners).IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(KeyOwners(graph, "LocationPrivacy__ErasureDurability__Mode"))
            .IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(KeyOwners(graph, "ConnectionStrings__LocationPrivacyAuthority"))
            .IsEquivalentTo(["event-api", "event-migration"]);
        await Assert.That(graph.Services["event-ui"].Environment.Keys.Any(IsAuthorityName)).IsFalse();

        CoolifyServiceEnvironmentVariable[] authorityVariables = manifest.EnvironmentVariables
            .Where(variable => variable.Key.StartsWith(
                "LOCATION_PRIVACY_AUTHORITY_",
                StringComparison.Ordinal))
            .ToArray();
        await Assert.That(authorityVariables.Select(variable => variable.Key)).IsEquivalentTo([
            "LOCATION_PRIVACY_AUTHORITY_USERNAME",
            "LOCATION_PRIVACY_AUTHORITY_PASSWORD",
            "LOCATION_PRIVACY_AUTHORITY_DATABASE",
            "LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING"
        ]);
        await Assert.That(authorityVariables.All(variable => variable.IsSecret)).IsTrue();
        string connectionString = authorityVariables.Single(variable =>
            variable.Key == "LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING").Value;
        var parsed = new DbConnectionStringBuilder { ConnectionString = connectionString };
        await Assert.That(parsed["Host"]).IsEqualTo("location-privacy-authority-postgres");
        await Assert.That(parsed["Port"].ToString()).IsEqualTo("5432");
        await Assert.That(parsed["Username"]).IsEqualTo(username);
        await Assert.That(parsed["Password"]).IsEqualTo(password);
        await Assert.That(parsed["Database"]).IsEqualTo(database);
        await Assert.That(resolver.ResolvedReferences.Count(reference =>
            reference == RecordingSecretResolver.AuthorityReference)).IsEqualTo(1);
        await Assert.That(manifest.DockerCompose).DoesNotContain(marker);
        await Assert.That(manifest.DockerCompose).DoesNotContain(connectionString);
    }

    [Test]
    public async Task RetainedManifest_InvalidAuthoritySecretFailsWithStableRedaction()
    {
        string marker = Guid.NewGuid().ToString("N");
        RecordingSecretResolver[] resolvers =
        [
            new(new Dictionary<string, string>
            {
                ["username"] = $"user-{marker}",
                ["password"] = $"password-{marker}"
            }),
            new(new Dictionary<string, string>
            {
                ["username"] = $"user-{marker}",
                ["password"] = " ",
                ["database"] = $"database-{marker}"
            }),
            new(new Dictionary<string, string>
            {
                ["username"] = $"user-{marker}",
                ["password"] = $"password-{marker}\0",
                ["database"] = $"database-{marker}"
            }),
            new(new ApplicationError(
                "hostile_provider_failure",
                ApplicationErrorCategory.Dependency,
                $"provider response contained {marker}"))
        ];

        foreach (RecordingSecretResolver resolver in resolvers)
        {
            CommandResult<EventStackManifest> result = await BuildAsync(
                Specification(
                    LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                    RecordingSecretResolver.AuthorityReference),
                resolver);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.Error!.Code)
                .IsEqualTo("location_privacy_authority_secret_invalid");
            await Assert.That(result.Error.ToString()).DoesNotContain(marker);
            await Assert.That(resolver.ResolvedReferences.Count(reference =>
                reference == RecordingSecretResolver.AuthorityReference)).IsEqualTo(1);
        }
    }

    [Test]
    public async Task RetainedManifest_RealConfigurationResolverPreservesDelimiterValues()
    {
        string marker = Guid.NewGuid().ToString("N");
        string username = $"authority-user;Password={marker}";
        string password = $"authority-password;Database={marker}\"quote";
        string database = $"authority-database;Host={marker}";
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DeploymentSecrets:database:primary:runtimeUsername"] = "event_runtime",
            ["DeploymentSecrets:database:primary:runtimePassword"] = "runtime-password",
            ["DeploymentSecrets:database:primary:migratorUsername"] = "event_migrator",
            ["DeploymentSecrets:database:primary:migratorPassword"] = "application-password",
            ["DeploymentSecrets:database:primary:database"] = "event",
            ["DeploymentSecrets:setup:token:value"] = "setup",
            ["DeploymentSecrets:keycloak:client:value"] = "keycloak",
            ["DeploymentSecrets:location-privacy:authority:username"] = username,
            ["DeploymentSecrets:location-privacy:authority:password"] = password,
            ["DeploymentSecrets:location-privacy:authority:database"] = database
        });

        CommandResult<EventStackManifest> result = await BuildAsync(
            Specification(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                RecordingSecretResolver.AuthorityReference),
            new ConfigurationDeploymentSecretResolver(configuration));

        await Assert.That(result.IsSuccess).IsTrue();
        CoolifyServiceEnvironmentVariable connection = result.Value!.EnvironmentVariables.Single(variable =>
            variable.Key == "LOCATION_PRIVACY_AUTHORITY_CONNECTION_STRING");
        var parsed = new DbConnectionStringBuilder { ConnectionString = connection.Value };
        await Assert.That(connection.IsSecret).IsTrue();
        await Assert.That(parsed["Username"]).IsEqualTo(username);
        await Assert.That(parsed["Password"]).IsEqualTo(password);
        await Assert.That(parsed["Database"]).IsEqualTo(database);
        await Assert.That(result.Value.DockerCompose).DoesNotContain(marker);
        await Assert.That(result.Value.DockerCompose).DoesNotContain(connection.Value);
    }

    [Test]
    public async Task RetainedManifest_IsDeterministic()
    {
        IReadOnlyDictionary<string, string> payload = new Dictionary<string, string>
        {
            ["username"] = "authority-user",
            ["password"] = "authority-password",
            ["database"] = "authority-database"
        };
        EventDeploymentSpecification specification = Specification(
            LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            RecordingSecretResolver.AuthorityReference);
        CommandResult<EventStackManifest> first = await BuildAsync(
            specification,
            new RecordingSecretResolver(payload));
        CommandResult<EventStackManifest> second = await BuildAsync(
            specification,
            new RecordingSecretResolver(payload));

        await Assert.That(first.IsSuccess).IsTrue();
        await Assert.That(second.IsSuccess).IsTrue();
        await Assert.That(first.Value!.DockerCompose).IsEqualTo(second.Value!.DockerCompose);
        await Assert.That(first.Value.EnvironmentVariables.SequenceEqual(second.Value.EnvironmentVariables))
            .IsTrue();
    }

    [Test]
    public async Task DefaultManifest_DoesNotResolveOrRetainAuthoritySecret()
    {
        var resolver = new RecordingSecretResolver(new InvalidOperationException(
            "The default graph contacted the retained authority secret."));
        CommandResult<EventStackManifest> result = await BuildAsync(Specification(), resolver);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(resolver.ResolvedReferences)
            .IsEquivalentTo(RecordingSecretResolver.RequiredDefaultReferences);
        await Assert.That(result.Value!.EnvironmentVariables.Any(variable =>
            variable.Key.StartsWith("LOCATION_PRIVACY_AUTHORITY_", StringComparison.Ordinal)))
            .IsFalse();
    }

    private static async Task<EventStackManifest> BuildDefaultAsync()
    {
        CommandResult<EventStackManifest> result = await BuildAsync(
            Specification(),
            new RecordingSecretResolver(new InvalidOperationException(
                "The default graph contacted the retained authority secret.")));

        await Assert.That(result.IsSuccess).IsTrue();
        return result.Value!;
    }

    private static Task<CommandResult<EventStackManifest>> BuildAsync(
        EventDeploymentSpecification specification,
        IDeploymentSecretResolver resolver) =>
        new EventStackManifestBuilder(resolver, Options.Create(new EventStackOptions()))
            .BuildAsync(specification, "retained-authority-test", CancellationToken.None);

    private static EventDeploymentSpecification Specification(
        LocationPrivacyErasureDurabilityMode mode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
        string? authorityReference = null) =>
        EventDeploymentSpecification.Create(
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.ExistingManagedResources,
            EventReleaseChannel.Stable,
            "1.2.3",
            EventDomainSettings.Create(
                new Uri("https://events.example.test"),
                "*.events.example.test",
                "admin.events.example.test"),
            "server-uuid",
            "shared-project",
            EventResourceProfile.Standard,
            EventIdentitySettings.Create(
                EventKeycloakMode.External,
                new Uri("https://identity.example.test"),
                "ISLAMU"),
            EventStorageSettings.Create(EventStorageMode.LocalPersistent, null),
            EventEmailSettings.Create(EventEmailMode.Disabled, null, null),
            EventBackupProfile.Standard7Days,
            EventSecretReferences.Create(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null,
                authorityReference),
            mode);

    private static string[] Owners(ComposeGraph graph, string key, string value) =>
        graph.Services
            .Where(pair => pair.Value.Environment.TryGetValue(key, out string? actual)
                && actual == value)
            .Select(pair => pair.Key)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] KeyOwners(ComposeGraph graph, string key) =>
        graph.Services
            .Where(pair => pair.Value.Environment.ContainsKey(key))
            .Select(pair => pair.Key)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string VolumeName(string mount) =>
        mount.Split(':', 2)[0];

    private static bool IsAuthorityName(string value) =>
        value.Contains("erasure", StringComparison.OrdinalIgnoreCase)
        || (value.Contains("location", StringComparison.OrdinalIgnoreCase)
            && value.Contains("privacy", StringComparison.OrdinalIgnoreCase)
            && value.Contains("authority", StringComparison.OrdinalIgnoreCase));

    private sealed class RecordingSecretResolver : IDeploymentSecretResolver
    {
        public const string AuthorityReference = "secret://location-privacy/authority";

        public static readonly string[] RequiredDefaultReferences =
        [
            "secret://database/primary",
            "secret://setup/token",
            "secret://keycloak/client"
        ];

        private readonly IReadOnlyDictionary<string, string>? authorityPayload;
        private readonly ApplicationError? authorityError;
        private readonly Exception? authorityException;

        public RecordingSecretResolver(IReadOnlyDictionary<string, string> authorityPayload)
        {
            this.authorityPayload = authorityPayload;
        }

        public RecordingSecretResolver(ApplicationError authorityError)
        {
            this.authorityError = authorityError;
        }

        public RecordingSecretResolver(Exception authorityException)
        {
            this.authorityException = authorityException;
        }

        public List<string> ResolvedReferences { get; } = [];

        public Task<CommandResult<IReadOnlyDictionary<string, string>>> ResolveAsync(
            string reference,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ResolvedReferences.Add(reference);
            if (reference == AuthorityReference)
            {
                if (authorityException is not null)
                {
                    throw authorityException;
                }

                return Task.FromResult(authorityError is null
                    ? CommandResult<IReadOnlyDictionary<string, string>>.Succeeded(authorityPayload!)
                    : CommandResult<IReadOnlyDictionary<string, string>>.Failed(authorityError));
            }

            IReadOnlyDictionary<string, string> payload = reference switch
            {
                "secret://database/primary" => new Dictionary<string, string>
                {
                    ["runtimeUsername"] = "event_runtime",
                    ["runtimePassword"] = "runtime-password-canary",
                    ["migratorUsername"] = "event_migrator",
                    ["migratorPassword"] = "application-password",
                    ["database"] = "event"
                },
                "secret://setup/token" => new Dictionary<string, string> { ["value"] = "setup" },
                "secret://keycloak/client" => new Dictionary<string, string> { ["value"] = "keycloak" },
                _ => throw new InvalidOperationException("An unexpected secret reference was resolved.")
            };
            return Task.FromResult(CommandResult<IReadOnlyDictionary<string, string>>.Succeeded(payload));
        }
    }

    private sealed record ComposeService(
        string Image,
        IReadOnlyDictionary<string, string> Environment,
        IReadOnlyDictionary<string, string> Dependencies,
        IReadOnlyDictionary<string, string> Healthcheck,
        IReadOnlyList<string> Volumes);

    private sealed record ComposeGraph(
        IReadOnlyDictionary<string, ComposeService> Services,
        IReadOnlySet<string> Volumes)
    {
        public static ComposeGraph Parse(string compose)
        {
            string[] lines = compose.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            int servicesStart = Array.IndexOf(lines, "services:");
            int volumesStart = Array.IndexOf(lines, "volumes:");
            if (servicesStart < 0 || volumesStart <= servicesStart)
            {
                throw new InvalidOperationException("The materialized Compose graph is malformed.");
            }

            var services = new Dictionary<string, ComposeService>(StringComparer.Ordinal);
            for (int index = servicesStart + 1; index < volumesStart;)
            {
                if (!TryKey(lines[index], 2, out string serviceName))
                {
                    index++;
                    continue;
                }

                int end = index + 1;
                while (end < volumesStart && !TryKey(lines[end], 2, out _))
                {
                    end++;
                }

                services.Add(serviceName, ParseService(lines[index..end]));
                index = end;
            }

            var volumes = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in lines[(volumesStart + 1)..])
            {
                if (TryKey(line, 2, out string volume) && !volumes.Add(volume))
                {
                    throw new InvalidOperationException("The materialized Compose graph contains a duplicate volume.");
                }
            }

            return new ComposeGraph(services, volumes);
        }

        private static ComposeService ParseService(string[] lines)
        {
            string image = Value(lines, "image") ?? string.Empty;
            Dictionary<string, string> environment = ChildMap(lines, "environment");
            Dictionary<string, string> dependencies = DependencyConditions(lines);
            Dictionary<string, string> healthcheck = ChildMap(lines, "healthcheck");
            IReadOnlyList<string> volumes = ChildList(lines, "volumes");
            return new ComposeService(image, environment, dependencies, healthcheck, volumes);
        }

        private static Dictionary<string, string> DependencyConditions(string[] lines)
        {
            int start = Array.IndexOf(lines, "    depends_on:");
            var dependencies = new Dictionary<string, string>(StringComparer.Ordinal);
            if (start < 0)
            {
                return dependencies;
            }

            for (int index = start + 1; index < lines.Length && lines[index].StartsWith("      ", StringComparison.Ordinal); index++)
            {
                if (!TryKey(lines[index], 6, out string dependency))
                {
                    continue;
                }

                string prefix = "        condition:";
                string condition = index + 1 < lines.Length
                    && lines[index + 1].StartsWith(prefix, StringComparison.Ordinal)
                    ? lines[index + 1][prefix.Length..].Trim()
                    : string.Empty;
                dependencies.Add(dependency, condition);
            }

            return dependencies;
        }

        private static string? Value(IEnumerable<string> lines, string key)
        {
            string prefix = $"    {key}:";
            string? line = lines.FirstOrDefault(candidate =>
                candidate.StartsWith(prefix, StringComparison.Ordinal));
            return line is null ? null : line[prefix.Length..].Trim();
        }

        private static Dictionary<string, string> ChildMap(string[] lines, string parent)
        {
            int start = Array.IndexOf(lines, $"    {parent}:");
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (start < 0)
            {
                return values;
            }

            for (int index = start + 1; index < lines.Length && lines[index].StartsWith("      ", StringComparison.Ordinal); index++)
            {
                if (lines[index].StartsWith("        ", StringComparison.Ordinal))
                {
                    continue;
                }

                int separator = lines[index].IndexOf(':', 6);
                if (separator > 6)
                {
                    values.Add(
                        lines[index][6..separator],
                        lines[index][(separator + 1)..].Trim());
                }
            }

            return values;
        }

        private static IReadOnlyList<string> ChildList(string[] lines, string parent)
        {
            int start = Array.IndexOf(lines, $"    {parent}:");
            if (start < 0)
            {
                return [];
            }

            return lines[(start + 1)..]
                .TakeWhile(line => line.StartsWith("      ", StringComparison.Ordinal))
                .Where(line => line.StartsWith("      - ", StringComparison.Ordinal))
                .Select(line => line[8..])
                .ToArray();
        }

        private static bool TryKey(string line, int indent, out string key)
        {
            string prefix = new(' ', indent);
            if (line.StartsWith(prefix, StringComparison.Ordinal)
                && !line.StartsWith(prefix + " ", StringComparison.Ordinal)
                && line.EndsWith(':')
                && line.Length > indent + 1)
            {
                key = line[indent..^1];
                return true;
            }

            key = string.Empty;
            return false;
        }
    }
}
