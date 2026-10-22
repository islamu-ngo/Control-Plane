// ABOUTME: Proves one bounded JSON Compose secret reaches the existing deployment manifest builder.
// ABOUTME: Rejects malformed configuration before provisioning without copying secret values into diagnostics.

using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Infrastructure.Provisioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Event.ControlPlane.Infrastructure.IntegrationTests;

public sealed class DeploymentSecretConfigurationTests
{
    [Test]
    [Arguments("runtimeUsername", " event_runtime ")]
    [Arguments("runtimePassword", " runtime-password ")]
    [Arguments("migratorUsername", "event_migrator ")]
    [Arguments("migratorPassword", " migrator-password")]
    [Arguments("database", "event ")]
    [Category("EventBootstrapConfiguration")]
    public async Task DatabaseValuesChangedByEventBinding_AreRefusedBeforeSubmission(string field, string value)
    {
        var database = new Dictionary<string, string>
        {
            ["runtimeUsername"] = "event_runtime",
            ["runtimePassword"] = "runtime-password",
            ["migratorUsername"] = "event_migrator",
            ["migratorPassword"] = "migrator-password",
            ["database"] = "event"
        };
        database[field] = value;
        string path = await WriteAsync(JsonSerializer.Serialize(new
        {
            DeploymentSecrets = new
            {
                database = new { primary = database },
                setup = new { token = new { value = "setup" } },
                keycloak = new { client = new { value = "keycloak" } }
            }
        }));
        try
        {
            var configuration = new ConfigurationManager();
            configuration["DeploymentSecrets:File"] = path;
            configuration.AddControlPlaneDeploymentSecrets(required: true);
            var builder = new EventStackManifestBuilder(new ConfigurationDeploymentSecretResolver(configuration),
                Options.Create(new EventStackOptions()));

            var result = await builder.BuildAsync(Specification(), "noncanonical-role-payload", CancellationToken.None);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.Error!.Code).IsEqualTo("deployment_database_roles_not_separated");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain(value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Category("EventBootstrapConfiguration")]
    public async Task LegacyOrSharedDatabaseRolePayload_IsRefusedWithoutDisclosingValues(bool sharedRole)
    {
        const string canary = "database-role-secret-canary";
        string rolePayload = sharedRole
            ? $$"""
              , "runtimeUsername":"event", "runtimePassword":"{{canary}}", "migratorUsername":"event", "migratorPassword":"different-{{canary}}"
              """
            : string.Empty;
        string path = await WriteAsync($$$"""
            {"DeploymentSecrets":{
              "database":{"primary":{"username":"event","password":"{{{canary}}}","database":"event"{{{rolePayload}}}}},
              "setup":{"token":{"value":"setup"}},
              "keycloak":{"client":{"value":"keycloak"}}
            }}
            """);
        try
        {
            var configuration = new ConfigurationManager();
            configuration["DeploymentSecrets:File"] = path;
            configuration.AddControlPlaneDeploymentSecrets(required: true);
            var builder = new EventStackManifestBuilder(new ConfigurationDeploymentSecretResolver(configuration),
                Options.Create(new EventStackOptions()));

            var result = await builder.BuildAsync(Specification(), "invalid-role-payload", CancellationToken.None);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.Error!.Code).IsEqualTo(sharedRole
                ? "deployment_database_roles_not_separated" : "deployment_secret_payload_incomplete");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain(canary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ComposeJsonFile_ResolvesThroughTheExistingManifestBuilder()
    {
        const string password = "deployment-database-password-canary";
        string path = await WriteAsync($$"""
            {
              "DeploymentSecrets": {
                "database": { "primary": {
                  "runtimeUsername": "event_runtime", "runtimePassword": "{{password}}",
                  "migratorUsername": "event_migrator", "migratorPassword": "migrator-password-canary",
                  "database": "event"
                } },
                "setup": { "token": { "value": "setup-token-canary" } },
                "keycloak": { "client": { "value": "keycloak-client-canary" } }
              }
            }
            """);
        try
        {
            var configuration = new ConfigurationManager();
            configuration["DeploymentSecrets:File"] = path;
            configuration.AddControlPlaneDeploymentSecrets(required: true);
            var resolver = new ConfigurationDeploymentSecretResolver(configuration);
            var builder = new EventStackManifestBuilder(
                resolver,
                Options.Create(new EventStackOptions()));

            var result = await builder.BuildAsync(
                Specification(),
                "task-3-stack",
                CancellationToken.None);

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.Value!.DockerCompose).DoesNotContain(password);
            await Assert.That(result.Value.EnvironmentVariables.Single(value =>
                value.Key == "DATABASE_RUNTIME_PASSWORD").Value).IsEqualTo(password);
            await Assert.That(result.Value.EnvironmentVariables.Where(value =>
                value.Key is "DATABASE_RUNTIME_PASSWORD" or "DATABASE_MIGRATOR_PASSWORD"
                    or "SETUP_SECRET" or "KEYCLOAK_BLAZOR_CLIENT_SECRET")
                .All(value => value.IsSecret)).IsTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Arguments("{\"DeploymentSecrets\":[]}")]
    [Arguments("{\"DeploymentSecrets\":{\"database\":{\"primary\":{\"password\":42}}}}")]
    [Arguments("{\"DeploymentSecrets\":{},\"unexpected\":{}}")]
    [Arguments("{\"DeploymentSecrets\":{\"duplicate\":{},\"duplicate\":{}}}")]
    [Test]
    public async Task InvalidComposeJsonFile_FailsWithoutDisclosingItsPayload(string payload)
    {
        string path = await WriteAsync(payload);
        try
        {
            var configuration = new ConfigurationManager();
            configuration["DeploymentSecrets:File"] = path;

            Exception? failure = null;
            try
            {
                configuration.AddControlPlaneDeploymentSecrets(required: true);
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.ToString()).DoesNotContain(payload);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task EnvironmentPayloadOverride_IsRejectedWithoutDisclosure()
    {
        const string canary = "environment-override-canary";
        string path = await WriteAsync(
            "{\"DeploymentSecrets\":{\"database\":{\"primary\":{\"password\":\"file-value\"}}}}");
        string prefix = $"CONTROL_PLANE_TEST_{Guid.NewGuid():N}_";
        string variable = $"{prefix}DeploymentSecrets__database__primary__password";
        Environment.SetEnvironmentVariable(variable, canary);
        try
        {
            var configuration = new ConfigurationManager();
            configuration.AddEnvironmentVariables(prefix);
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DeploymentSecrets:File"] = path
            });

            Exception? failure = null;
            try
            {
                configuration.AddControlPlaneDeploymentSecrets(required: true);
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.ToString()).DoesNotContain(canary);
            await Assert.That(failure.ToString()).DoesNotContain(path);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            File.Delete(path);
        }
    }

    [Test]
    public async Task ConfigurationPayloadSupplement_IsRejectedWithoutDisclosure()
    {
        const string canary = "configuration-supplement-canary";
        string path = await WriteAsync(
            "{\"DeploymentSecrets\":{\"database\":{\"primary\":{\"username\":\"file-user\"}}}}");
        try
        {
            var configuration = new ConfigurationManager();
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DeploymentSecrets:File"] = path,
                ["DeploymentSecrets:database:primary:password"] = canary
            });

            Exception? failure = null;
            try
            {
                configuration.AddControlPlaneDeploymentSecrets(required: true);
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.ToString()).DoesNotContain(canary);
            await Assert.That(failure.ToString()).DoesNotContain(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task MissingRelativeDirectoryAndOversizedFiles_FailWithoutPathDisclosure()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json");
        string oversized = await WriteAsync(new string('x', 262_145));
        string[] invalidPaths = ["relative.json", missing, Path.GetTempPath(), oversized];
        try
        {
            foreach (string path in invalidPaths)
            {
                var configuration = new ConfigurationManager();
                configuration["DeploymentSecrets:File"] = path;

                Exception? failure = null;
                try
                {
                    configuration.AddControlPlaneDeploymentSecrets(required: true);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }

                await Assert.That(failure).IsNotNull();
                await Assert.That(failure!.ToString()).DoesNotContain(path);
            }
        }
        finally
        {
            File.Delete(oversized);
        }
    }

    [Test]
    public async Task IncompleteReferencedObject_FailsAtManifestBoundaryWithoutValueDisclosure()
    {
        const string canary = "incomplete-password-canary";
        string path = await WriteAsync($$"""
            {
              "DeploymentSecrets": {
                "database": { "primary": { "password": "{{canary}}" } },
                "setup": { "token": { "value": "setup" } },
                "keycloak": { "client": { "value": "keycloak" } }
              }
            }
            """);
        try
        {
            var configuration = new ConfigurationManager();
            configuration["DeploymentSecrets:File"] = path;
            configuration.AddControlPlaneDeploymentSecrets(required: true);
            var builder = new EventStackManifestBuilder(
                new ConfigurationDeploymentSecretResolver(configuration),
                Options.Create(new EventStackOptions()));

            var result = await builder.BuildAsync(
                Specification(),
                "task-3-incomplete",
                CancellationToken.None);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.Error!.Code).IsEqualTo("deployment_secret_payload_incomplete");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain(canary);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static EventDeploymentSpecification Specification() =>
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
                null));

    private static async Task<string> WriteAsync(string payload)
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            $"control-plane-deployment-secrets-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, payload);
        return path;
    }
}
