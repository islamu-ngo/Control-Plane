// ABOUTME: Verifies the customer profile HTTP contract rejects undeclared infrastructure-shaped input.
// ABOUTME: Confirms revision mutation affordances are emitted only from immutable profile state.

using System.Text.Json;
using System.Text.Json.Serialization;
using Event.ControlPlane.API.Customers;
using Event.ControlPlane.Application.Features.Customers;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class CustomerProvisioningProfileContractTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly DateTimeOffset Now =
        new(2026, 7, 12, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task ProfileBody_RejectsUnknownInfrastructureFields()
    {
        const string json =
            """
            {
              "profile": {
                "schemaVersion": 2,
                "fulfillmentMode": "tenantInExistingInstance",
                "eventDeploymentMode": "multiTenant",
                "allowedModuleKeys": [],
                "providerTenantCountCeiling": 10,
                "tenantDefaults": {
                  "planKey": "community",
                  "planVersionId": "01980f0c-4300-7000-8000-000000000003",
                  "quotaPolicies": [],
                  "initialSettings": []
                },
                "containerImage": "registry.example/arbitrary:latest"
              }
            }
            """;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(
            JsonNamingPolicy.CamelCase,
            allowIntegerValues: false));

        await Assert.That(() => JsonSerializer.Deserialize<CreateCustomerProvisioningProfileRequest>(
                json,
                options))
            .Throws<JsonException>();
        var requestProperties = typeof(CustomerProvisioningProfileRequest)
            .GetProperties()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);
        await Assert.That(requestProperties.Contains("ContainerImage")).IsFalse();
        await Assert.That(requestProperties.Contains("Compose")).IsFalse();
        await Assert.That(requestProperties.Contains("Command")).IsFalse();
        await Assert.That(requestProperties.Contains("EnvironmentVariables")).IsFalse();
        await Assert.That(requestProperties.Contains("ProviderResources")).IsFalse();
    }

    [Test]
    public async Task RevisionHal_AdvertisesApproveOnlyWhileCurrentDraft()
    {
        var revision = CustomerProvisioningProfileRevision.CreateDraft(
            Guid.Parse("01980f0c-4300-7000-8000-000000000010"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000011"),
            Guid.Parse("01980f0c-4300-7000-8000-000000000012"),
            1,
            CustomerProvisioningProfile.ForTenantInExistingInstance(
                10,
                EventTenantProvisioningDefaults.Create(
                    "community",
                    Guid.Parse("01980f0c-4300-7000-8000-000000000013"),
                    [],
                    "customer",
                    null,
                    "Customer",
                    null,
                    null,
                    null,
                    []),
                []),
            "operator-123",
            Now);
        var draft = CustomerProvisioningProfileRevisionResource.From(View(revision));
        var emptyCollection = CustomerProvisioningProfileRevisionCollectionResource.From(
            revision.CustomerAccountId,
            []);
        var populatedCollection = CustomerProvisioningProfileRevisionCollectionResource.From(
            revision.CustomerAccountId,
            [View(revision)]);
        revision.Approve(revision.ProfileHash, "approver-123", Now.AddMinutes(1));
        var approved = CustomerProvisioningProfileRevisionResource.From(View(revision));

        await Assert.That(draft.Links.ContainsKey("approve")).IsTrue();
        await Assert.That(approved.Links.ContainsKey("approve")).IsFalse();
        await Assert.That(approved.Links.ContainsKey("clone")).IsTrue();
        await Assert.That(emptyCollection.Links.ContainsKey("create")).IsTrue();
        await Assert.That(populatedCollection.Links.ContainsKey("create")).IsFalse();
    }

    [Test]
    public async Task NestedNullMembers_ArePreservedForApplicationValidation()
    {
        const string json =
            """
            {
              "planKey": "community",
              "planVersionId": "01980f0c-4300-7000-8000-000000000003",
              "quotaPolicies": [null],
              "initialSettings": [null]
            }
            """;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(
            JsonNamingPolicy.CamelCase,
            allowIntegerValues: false));
        var request = JsonSerializer.Deserialize<CustomerTenantProvisioningDefaultsRequest>(
            json,
            options)!;
        var input = request.ToInput();

        await Assert.That(input.QuotaPolicies!.Single()).IsNull();
        await Assert.That(input.InitialSettings!.Single()).IsNull();
    }

    [Test]
    public async Task OpenApi_KeepsAuthorizationReferenceProfileSpecific()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/schemas/openapi.json")));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var deploymentSecrets = schemas.GetProperty("EventSecretReferences").GetProperty("properties");
        var profileSecrets = schemas.GetProperty("CustomerProvisioningSecretReferencesResource")
            .GetProperty("properties");

        await Assert.That(deploymentSecrets.TryGetProperty("authorization", out _)).IsFalse();
        await Assert.That(profileSecrets.TryGetProperty("authorization", out _)).IsTrue();
    }

    private static CustomerProvisioningProfileRevisionView View(
        CustomerProvisioningProfileRevision revision) =>
        new(
            revision.Id,
            revision.PartnerAccountId,
            revision.CustomerAccountId,
            revision.Revision,
            revision.BasedOnRevisionId,
            revision.Profile,
            revision.ProfileHash,
            revision.Status,
            revision.CreatedByActorId,
            revision.CreatedAt,
            revision.ApprovedByActorId,
            revision.ApprovedAt);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }
}
