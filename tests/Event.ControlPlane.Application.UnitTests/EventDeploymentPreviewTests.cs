// ABOUTME: Verifies the closed Event specification, deterministic preview hash, blockers, and approval binding.
// ABOUTME: Proves provider observation order and secret reference values cannot destabilize or leak through preview JSON.

using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Onboarding;
using System.Reflection;
using System.Text.Json;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class EventDeploymentPreviewTests
{
    private static readonly Guid DeploymentId =
        Guid.Parse("01980b1f-cc00-7000-8000-000000000001");
    private static readonly DateTimeOffset Now =
        new(2026, 7, 11, 20, 30, 0, TimeSpan.Zero);

    [Test]
    public async Task SameSpecificationAndObservation_ProduceSameCanonicalHashes()
    {
        var specification = CreateSpecification();
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var builder = new EventDeploymentPreviewBuilder();
        var (specificationJson, specificationHash) =
            canonicalizer.CanonicalizeSpecification(specification);
        var first = builder.Build(
            DeploymentId,
            specification,
            specificationHash,
            Observation(reverse: false));
        var second = builder.Build(
            DeploymentId,
            specification,
            specificationHash,
            Observation(reverse: true));
        var firstCanonical = canonicalizer.CanonicalizePreview(first);
        var secondCanonical = canonicalizer.CanonicalizePreview(second);

        await Assert.That(firstCanonical.Hash).IsEqualTo(secondCanonical.Hash);
        await Assert.That(firstCanonical.Json).IsEqualTo(secondCanonical.Json);
        await Assert.That(specificationJson).Contains("secret://database/primary");
        await Assert.That(firstCanonical.Json).DoesNotContain("secret://database/primary");
        await Assert.That(first.Steps.Select(step => step.Action))
            .Contains(DeploymentPreviewAction.Update);
        await Assert.That(first.Steps.Select(step => step.Action))
            .Contains(DeploymentPreviewAction.NoOp);
    }

    [Test]
    public async Task ExistingSpecification_UsesOneApplicationDatabaseAndNoAuthoritySecret()
    {
        var specification = CreateSpecification();
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var (specificationJson, specificationHash) =
            canonicalizer.CanonicalizeSpecification(specification);
        var preview = new EventDeploymentPreviewBuilder().Build(
            DeploymentId,
            specification,
            specificationHash,
            Observation(reverse: false));

        await Assert.That(preview.Steps.Count(step => step.ResourceKind == "database"))
            .IsEqualTo(1);
        await Assert.That(preview.Steps
                .SelectMany(step => step.SecretReferencePurposes))
            .DoesNotContain("locationPrivacyAuthority");
        await Assert.That(specificationJson)
            .Contains("\"locationPrivacyAuthority\":null");
    }

    [Test]
    public async Task DeploymentSpecification_ExposesExplicitDefaultErasureDurabilityIntent()
    {
        var specification = CreateSpecification();

        await Assert.That(specification.SchemaVersion)
            .IsEqualTo(EventDeploymentSpecification.CurrentSchemaVersion);
        await Assert.That(specification.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        await Assert.That(Enum.GetValues<LocationPrivacyErasureDurabilityMode>())
            .IsEquivalentTo(new[]
            {
                LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                LocationPrivacyErasureDurabilityMode.RetainedAuthority
            });
    }

    [Test]
    public async Task CanonicalSpecification_RecordsDefaultErasureDurabilityIntent()
    {
        var (json, _) = new DeploymentSpecificationCanonicalizer()
            .CanonicalizeSpecification(CreateSpecification());

        await Assert.That(json)
            .Contains("\"locationPrivacyErasureDurabilityMode\":\"ApplicationDatabase\"");
    }

    [Test]
    public async Task SecretReferences_ExposeOptionalLocationPrivacyAuthorityReference()
    {
        var references = CreateSecretReferences();

        await Assert.That(references.LocationPrivacyAuthority).IsNull();
    }

    [Test]
    public async Task ErasureDurabilityModeAndAuthorityReference_MustMatchExactly()
    {
        var retained = CreateSpecification(
            LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            "secret://location-privacy/authority");

        await Assert.That(retained.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.RetainedAuthority);
        await Assert.That(retained.Secrets.LocationPrivacyAuthority)
            .IsEqualTo("secret://location-privacy/authority");
        await Assert.That(() => CreateSpecification(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                null))
            .Throws<ArgumentException>();
        await Assert.That(() => CreateSpecification(
                LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                "secret://location-privacy/authority"))
            .Throws<ArgumentException>();
        await Assert.That(() => CreateSpecification(
                (LocationPrivacyErasureDurabilityMode)int.MaxValue,
                "secret://location-privacy/authority"))
            .Throws<ArgumentException>();
        await Assert.That(() => CreateSpecification(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                "secret://"))
            .Throws<ArgumentException>();
        await Assert.That(() => CreateSpecification(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                "Host=authority;Password=resolved-authority-password"))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task CanonicalHash_ChangesWithDurabilityIntentAndOpaqueReferenceOnly()
    {
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var applicationDatabase = canonicalizer.CanonicalizeSpecification(CreateSpecification());
        var retainedOne = canonicalizer.CanonicalizeSpecification(CreateSpecification(
            LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            "secret://location-privacy/authority-one"));
        var retainedTwo = canonicalizer.CanonicalizeSpecification(CreateSpecification(
            LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            "secret://location-privacy/authority-two"));

        await Assert.That(applicationDatabase.Hash).IsNotEqualTo(retainedOne.Hash);
        await Assert.That(retainedOne.Hash).IsNotEqualTo(retainedTwo.Hash);
        await Assert.That(retainedOne.Json)
            .Contains("\"locationPrivacyErasureDurabilityMode\":\"RetainedAuthority\"");
        await Assert.That(retainedOne.Json)
            .Contains("\"locationPrivacyAuthority\":\"secret://location-privacy/authority-one\"");
        await Assert.That(retainedOne.Json).DoesNotContain("resolved-authority-password");
    }

    [Test]
    public async Task Preview_ExplainsDefaultLimitationAndRetainedRestoreRequirementsWithoutReferenceValue()
    {
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var builder = new EventDeploymentPreviewBuilder();
        var applicationDatabase = CreateSpecification();
        var retained = CreateSpecification(
            LocationPrivacyErasureDurabilityMode.RetainedAuthority,
            "secret://location-privacy/authority");
        var applicationHash = canonicalizer.CanonicalizeSpecification(applicationDatabase).Hash;
        var retainedHash = canonicalizer.CanonicalizeSpecification(retained).Hash;
        var applicationPreview = builder.Build(
            DeploymentId,
            applicationDatabase,
            applicationHash,
            Observation(reverse: false));
        var retainedPreview = builder.Build(
            DeploymentId,
            retained,
            retainedHash,
            Observation(reverse: false));
        var (retainedPreviewJson, _) = canonicalizer.CanonicalizePreview(retainedPreview);

        await Assert.That(applicationPreview.Compatibility.Select(item => item.Code))
            .Contains("application_database_has_no_independent_restore_replay");
        await Assert.That(applicationPreview.Warnings)
            .Contains("pre_erasure_application_backup_can_restore_erased_location_pii");
        await Assert.That(retainedPreview.Compatibility.Select(item => item.Code))
            .Contains("retained_authority_requires_independent_restore_set_and_pretraffic_replay");
        await Assert.That(retainedPreview.Warnings)
            .Contains("retain_authority_evidence_after_durability_downgrade");
        await Assert.That(retainedPreview.Steps.SelectMany(step => step.SecretReferencePurposes))
            .Contains("locationPrivacyAuthority");
        await Assert.That(retainedPreviewJson)
            .DoesNotContain("secret://location-privacy/authority");
    }

    [Test]
    public async Task PersistedSchemaVersionTwo_RoundTripsAsApplicationDatabaseWithoutHashDrift()
    {
        const string legacyJson =
            "{\"schemaVersion\":2,\"eventDeploymentMode\":\"SingleTenant\",\"infrastructurePlacement\":\"ExistingManagedResources\",\"releaseChannel\":\"Stable\",\"eventVersion\":\"1.2.3\",\"domains\":{\"publicBaseUri\":\"https://events.example.test/\",\"tenantHostname\":\"*.events.example.test\",\"adminHostname\":\"admin.events.example.test\"},\"targetServerUuid\":\"server-uuid\",\"existingProjectUuid\":\"shared-project\",\"resourceProfile\":\"Standard\",\"identity\":{\"mode\":\"External\",\"externalEndpoint\":\"https://identity.example.test/\",\"externalRealm\":\"ISLAMU\"},\"storage\":{\"mode\":\"LocalPersistent\",\"externalEndpoint\":null},\"email\":{\"mode\":\"Disabled\",\"host\":null,\"port\":null},\"backupProfile\":\"Standard7Days\",\"secrets\":{\"databaseCredentials\":\"secret://database/primary\",\"setupToken\":\"secret://setup/token\",\"keycloakClientSecret\":\"secret://keycloak/client\",\"keycloakAdmin\":null,\"keycloakDatabase\":null,\"objectStorage\":null,\"smtp\":null,\"redis\":null}}";
        var canonicalizer = new DeploymentSpecificationCanonicalizer();

        var restored = canonicalizer.ReadSpecification(legacyJson);
        var canonical = canonicalizer.CanonicalizeSpecification(restored);

        await Assert.That(restored.SchemaVersion).IsEqualTo(2);
        await Assert.That(restored.LocationPrivacyErasureDurabilityMode)
            .IsEqualTo(LocationPrivacyErasureDurabilityMode.ApplicationDatabase);
        await Assert.That(restored.Secrets.LocationPrivacyAuthority).IsNull();
        await Assert.That(canonical.Json).IsEqualTo(legacyJson);
        await Assert.That(() => canonicalizer.ReadSpecification(
                legacyJson.Replace(
                    "\"schemaVersion\":2",
                    "\"schemaVersion\":2,\"locationPrivacyErasureDurabilityMode\":\"RetainedAuthority\"",
                    StringComparison.Ordinal)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task PersistedSchemaVersionThree_RejectsNumericAndUnknownDurabilityModes()
    {
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var (validJson, _) = canonicalizer.CanonicalizeSpecification(CreateSpecification());

        await Assert.That(() => canonicalizer.ReadSpecification(validJson.Replace(
                "\"ApplicationDatabase\"",
                "1",
                StringComparison.Ordinal)))
            .Throws<JsonException>();
        await Assert.That(() => canonicalizer.ReadSpecification(validJson.Replace(
                "\"ApplicationDatabase\"",
                "\"Unknown\"",
                StringComparison.Ordinal)))
            .Throws<JsonException>();
    }

    [Test]
    public async Task PreviewInputMapping_ReturnsOneStableSecretSafeValidationError()
    {
        MethodInfo createSpecification = typeof(EventDeploymentPreviewCommandHandler).GetMethod(
            "CreateSpecification",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        var invalidInputs = new[]
        {
            CreateSpecificationInput(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                null),
            CreateSpecificationInput(
                LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
                "secret://location-privacy/stray"),
            CreateSpecificationInput(
                (LocationPrivacyErasureDurabilityMode)int.MaxValue,
                "secret://location-privacy/authority"),
            CreateSpecificationInput(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                "secret://"),
            CreateSpecificationInput(
                LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                "Host=authority;Password=resolved-authority-password")
        };

        foreach (var input in invalidInputs)
        {
            var result = (Application.Common.CommandResult<EventDeploymentSpecification>)
                createSpecification.Invoke(null, [input])!;

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.Error!.Code)
                .IsEqualTo("event_deployment_specification_invalid");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain("secret://");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain("authority");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain("Password");
            await Assert.That(result.Error.RedactedMessage).DoesNotContain("resolved");
        }

        var valid = (Application.Common.CommandResult<EventDeploymentSpecification>)
            createSpecification.Invoke(null,
            [
                CreateSpecificationInput(
                    LocationPrivacyErasureDurabilityMode.RetainedAuthority,
                    "secret://location-privacy/authority")
            ])!;
        await Assert.That(valid.IsSuccess).IsTrue();
    }

    [Test]
    public async Task MissingTargetServer_ProducesBlockedHighRiskPreview()
    {
        var specification = CreateSpecification();
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var (_, specificationHash) = canonicalizer.CanonicalizeSpecification(specification);
        var preview = new EventDeploymentPreviewBuilder().Build(
            DeploymentId,
            specification,
            specificationHash,
            new CoolifyDeploymentObservation([], [], [], []));

        await Assert.That(preview.HasBlockedSteps).IsTrue();
        await Assert.That(preview.OverallRisk).IsEqualTo(DeploymentPreviewRisk.High);
        await Assert.That(preview.Steps.Any(step =>
            step.ResourceKind == "server"
            && step.Action == DeploymentPreviewAction.Blocked)).IsTrue();
        await Assert.That(preview.Steps.Select(step => step.Action))
            .Contains(DeploymentPreviewAction.Create);
    }

    [Test]
    [Category("EventCompatibilityRefusal")]
    public async Task ExistingEnvironmentWithoutOwnedStack_PlansServiceButCannotApproveUnprovenRelease()
    {
        var specification = CreateSpecification();
        var canonicalizer = new DeploymentSpecificationCanonicalizer();
        var (_, specificationHash) = canonicalizer.CanonicalizeSpecification(specification);
        var preview = new EventDeploymentPreviewBuilder().Build(
            DeploymentId,
            specification,
            specificationHash,
            new CoolifyDeploymentObservation(
                [new CoolifyServerSummary(1, "server-uuid", null, true, true)],
                [new CoolifyProjectSummary(10, "shared-project", null)],
                [new CoolifyEnvironmentSummary(20, "environment-uuid", "shared-project", "production")],
                []));

        await Assert.That(preview.Steps.Any(step =>
            step.ResourceKind == "coolify-service"
            && step.Action == DeploymentPreviewAction.Create)).IsTrue();
        await Assert.That(preview.HasBlockedSteps).IsTrue();
        await Assert.That(preview.Compatibility.Any(item =>
            item.Component == "event-release"
            && item.State == DeploymentCompatibilityState.Blocked
            && item.Code == "event_compatibility_unproven")).IsTrue();
        var (previewJson, previewHash) = canonicalizer.CanonicalizePreview(preview);
        var revision = EventDeploymentRevision.CreateDraft(
            Guid.CreateVersion7(), DeploymentId, 1,
            canonicalizer.CanonicalizeSpecification(specification).Json,
            specificationHash, previewJson, previewHash, preview.HasBlockedSteps, Now);
        await Assert.That(() => revision.Approve(specificationHash, previewHash, Now))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task InvalidPlacementAndRawSecret_AreRejectedByDomain()
    {
        await Assert.That(() => EventDeploymentSpecification.Create(
                EventDeploymentMode.SingleTenant,
                InfrastructurePlacement.DedicatedServer,
                EventReleaseChannel.Stable,
                "1.2.3",
                EventDomainSettings.Create(
                    new Uri("https://events.example.test"),
                    "*.events.example.test",
                    "admin.events.example.test"),
                "server-uuid",
                "caller-selected-project",
                EventResourceProfile.Standard,
                EventIdentitySettings.Create(
                    EventKeycloakMode.External,
                    new Uri("https://identity.example.test"),
                    "ISLAMU"),
                EventStorageSettings.Create(EventStorageMode.LocalPersistent, null),
                EventEmailSettings.Create(EventEmailMode.Disabled, null, null),
                EventBackupProfile.Standard7Days,
                CreateSecretReferences()))
            .Throws<ArgumentException>();
        await Assert.That(() => EventSecretReferences.Create(
                "plaintext-password",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task DedicatedInstance_DefaultsToSingleTenant()
    {
        var selection = ClientFulfillmentSelection.ForDedicatedInstance(
            InfrastructurePlacement.DedicatedServer);

        await Assert.That(selection.FulfillmentMode)
            .IsEqualTo(ClientFulfillmentMode.DedicatedInstance);
        await Assert.That(selection.EventDeploymentMode)
            .IsEqualTo(EventDeploymentMode.SingleTenant);
        await Assert.That(selection.InfrastructurePlacement)
            .IsEqualTo(InfrastructurePlacement.DedicatedServer);
        await Assert.That(selection.TargetManagedInstanceId).IsNull();
    }

    [Test]
    public async Task TenantInExistingMultiTenantInstance_IsAllowed()
    {
        var targetInstanceId = Guid.Parse("01980b1f-cc00-7000-8000-000000000004");
        var selection = ClientFulfillmentSelection.ForTenantInExistingInstance(
            targetInstanceId,
            EventDeploymentMode.MultiTenant);

        await Assert.That(selection.FulfillmentMode)
            .IsEqualTo(ClientFulfillmentMode.TenantInExistingInstance);
        await Assert.That(selection.InfrastructurePlacement).IsNull();
        await Assert.That(selection.TargetManagedInstanceId).IsEqualTo(targetInstanceId);
    }

    [Test]
    public async Task TenantInExistingSingleTenantInstance_IsRejected()
    {
        await Assert.That(() => ClientFulfillmentSelection.ForTenantInExistingInstance(
                Guid.Parse("01980b1f-cc00-7000-8000-000000000005"),
                EventDeploymentMode.SingleTenant))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task TenantInExistingInstance_WithInfrastructurePlacement_IsRejected()
    {
        await Assert.That(() => ClientFulfillmentSelection.Create(
                ClientFulfillmentMode.TenantInExistingInstance,
                EventDeploymentMode.MultiTenant,
                InfrastructurePlacement.ExistingManagedResources,
                Guid.Parse("01980b1f-cc00-7000-8000-000000000006")))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task DedicatedOnboardingOrder_CompletesWithManagedInstance()
    {
        var order = CreateOnboardingOrder(ClientFulfillmentSelection.ForDedicatedInstance(
            InfrastructurePlacement.DedicatedServer));
        order.MarkPreviewed(Now.AddMinutes(1));
        order.AwaitApproval(Now.AddMinutes(2));
        order.Approve(Now.AddMinutes(3));
        order.StartExecution(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000010"),
            Now.AddMinutes(4));
        order.WaitForProvider(Now.AddMinutes(5));
        order.WaitForEventRegistration(Now.AddMinutes(6));
        var instanceId = Guid.Parse("01980b1f-cc00-7000-8000-000000000011");
        order.CompleteWithManagedInstance(instanceId, Now.AddMinutes(7));

        await Assert.That(order.State).IsEqualTo(ClientOnboardingOrderState.Completed);
        await Assert.That(order.ResultManagedInstanceId).IsEqualTo(instanceId);
        await Assert.That(order.ResultManagedTenantBindingId).IsNull();
        await Assert.That(order.CompletedAt).IsEqualTo(Now.AddMinutes(7));
    }

    [Test]
    public async Task TenantOnboardingOrder_CompletesOnlyWithTenantBinding()
    {
        var order = CreateOnboardingOrder(ClientFulfillmentSelection.ForTenantInExistingInstance(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000012"),
            EventDeploymentMode.MultiTenant));
        order.MarkPreviewed(Now.AddMinutes(1));
        order.AwaitApproval(Now.AddMinutes(2));
        order.Approve(Now.AddMinutes(3));
        order.StartExecution(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000013"),
            Now.AddMinutes(4));
        order.WaitForTenantProvisioning(Now.AddMinutes(5));

        await Assert.That(() => order.CompleteWithManagedInstance(
                Guid.Parse("01980b1f-cc00-7000-8000-000000000014"),
                Now.AddMinutes(6)))
            .Throws<InvalidOperationException>();

        var bindingId = Guid.Parse("01980b1f-cc00-7000-8000-000000000015");
        order.CompleteWithTenantBinding(bindingId, Now.AddMinutes(6));
        await Assert.That(order.ResultManagedTenantBindingId).IsEqualTo(bindingId);
        await Assert.That(order.ResultManagedInstanceId).IsNull();
    }

    [Test]
    public async Task ManagedTenantBinding_TracksFreshnessAndTerminalRevocation()
    {
        var binding = ManagedTenantBinding.Create(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000016"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000017"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000018"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000019"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000020"),
            "customer-community",
            Guid.Parse("01980b1f-cc00-7000-8000-000000000021"),
            Now);
        binding.RecordObservation(ManagedTenantBindingStatus.Unavailable, Now.AddMinutes(1));
        binding.RecordObservation(ManagedTenantBindingStatus.Active, Now.AddMinutes(2));
        binding.Revoke(Now.AddMinutes(3));

        await Assert.That(binding.Status).IsEqualTo(ManagedTenantBindingStatus.Revoked);
        await Assert.That(binding.LastObservedAt).IsEqualTo(Now.AddMinutes(3));
        await Assert.That(() => binding.RecordObservation(
                ManagedTenantBindingStatus.Active,
                Now.AddMinutes(4)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task DedicatedCustomerProfile_DefaultsToSingleTenantAndUsesClosedChoices()
    {
        var profile = CustomerProvisioningProfile.ForDedicatedInstance(
            InfrastructurePlacement.DedicatedServer,
            EventReleaseChannel.Stable,
            "1.2.3",
            EventResourceProfile.Standard,
            EventKeycloakMode.External,
            EventAuthorizationMode.Local,
            CustomerProvisioningStorageMode.LocalPersistent,
            EventEmailMode.Disabled,
            EventBackupProfile.Standard7Days,
            CreateProfileSecretReferences(),
            EventDomainSettings.Create(
                new Uri("https://customer.example"),
                "customer.example",
                "admin.customer.example"),
            [EventModulePolicy.Create("events.core")]);

        await Assert.That(profile.FulfillmentMode)
            .IsEqualTo(ClientFulfillmentMode.DedicatedInstance);
        await Assert.That(profile.EventDeploymentMode).IsEqualTo(EventDeploymentMode.SingleTenant);
        await Assert.That(profile.InfrastructurePlacement)
            .IsEqualTo(InfrastructurePlacement.DedicatedServer);
        await Assert.That(profile.Secrets!.DatabaseCredentials)
            .IsEqualTo("secret://database/primary");
    }

    [Test]
    public async Task TenantCustomerProfile_InheritsTargetDeploymentSettings()
    {
        var profile = CustomerProvisioningProfile.ForTenantInExistingInstance(
            100,
            CreateTenantDefaults(),
            [EventModulePolicy.Create("events.core")]);

        await Assert.That(profile.FulfillmentMode)
            .IsEqualTo(ClientFulfillmentMode.TenantInExistingInstance);
        await Assert.That(profile.EventDeploymentMode).IsEqualTo(EventDeploymentMode.MultiTenant);
        await Assert.That(profile.InfrastructurePlacement).IsNull();
        await Assert.That(profile.EventVersion).IsNull();
        await Assert.That(profile.Secrets).IsNull();
    }

    [Test]
    public async Task CustomerProfileRevision_ApprovalIsHashBound()
    {
        var revision = CustomerProvisioningProfileRevision.CreateDraft(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000022"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000023"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000024"),
            1,
            CustomerProvisioningProfile.ForTenantInExistingInstance(
                100,
                CreateTenantDefaults(),
                [EventModulePolicy.Create("events.core")]),
            "operator-123",
            Now);
        var profileHash = revision.ProfileHash;

        await Assert.That(() => revision.Approve(
                "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",
                "approver-123",
                Now.AddMinutes(1)))
            .Throws<InvalidOperationException>();
        revision.Approve(profileHash, "approver-123", Now.AddMinutes(1));
        revision.Approve(profileHash, "approver-123", Now.AddMinutes(2));

        await Assert.That(revision.Status)
            .IsEqualTo(CustomerProvisioningProfileRevisionStatus.Approved);
        await Assert.That(revision.ApprovedAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(revision.ApprovedByActorId).IsEqualTo("approver-123");
    }

    [Test]
    public async Task ManagedInstanceProviderBinding_HasTypedRoleAndImmutableIdentity()
    {
        var connectionId = Guid.Parse("01980b1f-cc00-7000-8000-000000000026");
        var binding = ManagedInstanceProviderResourceBinding.Create(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000025"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000027"),
            connectionId,
            ManagedInstanceProviderResourceKind.Server,
            ManagedInstanceProviderResourceRole.Placement,
            "coolify-server-uuid",
            ProviderResourceOwnership.PreExisting,
            null,
            Now);
        binding.ConfirmObservation(connectionId, "coolify-server-uuid", Now.AddMinutes(1));

        await Assert.That(binding.CanMutate).IsFalse();
        await Assert.That(binding.LastObservedAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(() => binding.ConfirmObservation(
                connectionId,
                "different-server",
                Now.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => ManagedInstanceProviderResourceBinding.Create(
                Guid.Parse("01980b1f-cc00-7000-8000-000000000028"),
                Guid.Parse("01980b1f-cc00-7000-8000-000000000029"),
                connectionId,
                ManagedInstanceProviderResourceKind.Service,
                ManagedInstanceProviderResourceRole.Placement,
                "coolify-service-uuid",
                ProviderResourceOwnership.PreExisting,
                null,
                Now))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task RevisionApproval_IsHashBoundAndBlockedPreviewsCannotApprove()
    {
        const string specificationHash =
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string previewHash =
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var allowed = EventDeploymentRevision.CreateDraft(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000002"),
            DeploymentId,
            1,
            "{}",
            specificationHash,
            "{}",
            previewHash,
            false,
            Now);
        allowed.Approve(specificationHash, previewHash, Now.AddMinutes(1));
        allowed.Approve(specificationHash, previewHash, Now.AddMinutes(2));
        var blocked = EventDeploymentRevision.CreateDraft(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000003"),
            DeploymentId,
            2,
            "{}",
            specificationHash,
            "{}",
            previewHash,
            true,
            Now);

        await Assert.That(allowed.Status).IsEqualTo(EventDeploymentRevisionStatus.Approved);
        await Assert.That(allowed.ApprovedAt).IsEqualTo(Now.AddMinutes(1));
        await Assert.That(() => blocked.Approve(specificationHash, previewHash, Now.AddMinutes(1)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => allowed.Approve(
                specificationHash,
                "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc",
                Now.AddMinutes(3)))
            .Throws<InvalidOperationException>();
    }

    private static EventDeploymentSpecification CreateSpecification(
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode =
            LocationPrivacyErasureDurabilityMode.ApplicationDatabase,
        string? locationPrivacyAuthority = null) =>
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
            CreateSecretReferences(locationPrivacyAuthority),
            locationPrivacyErasureDurabilityMode);

    private static EventSecretReferences CreateSecretReferences(
        string? locationPrivacyAuthority = null) =>
        EventSecretReferences.Create(
            "secret://database/primary",
            "secret://setup/token",
            "secret://keycloak/client",
            null,
            null,
            null,
            null,
            null,
            locationPrivacyAuthority);

    private static EventDeploymentSpecificationInput CreateSpecificationInput(
        LocationPrivacyErasureDurabilityMode locationPrivacyErasureDurabilityMode,
        string? locationPrivacyAuthority) =>
        new(
            EventDeploymentSpecification.CurrentSchemaVersion,
            EventDeploymentMode.SingleTenant,
            InfrastructurePlacement.ExistingManagedResources,
            EventReleaseChannel.Stable,
            "1.2.3",
            new Uri("https://events.example.test"),
            "*.events.example.test",
            "admin.events.example.test",
            "server-uuid",
            "shared-project",
            EventResourceProfile.Standard,
            EventKeycloakMode.External,
            new Uri("https://identity.example.test"),
            "ISLAMU",
            EventStorageMode.LocalPersistent,
            null,
            EventEmailMode.Disabled,
            null,
            null,
            EventBackupProfile.Standard7Days,
            new EventSecretReferencesInput(
                "secret://database/primary",
                "secret://setup/token",
                "secret://keycloak/client",
                null,
                null,
                null,
                null,
                null,
                locationPrivacyAuthority),
            locationPrivacyErasureDurabilityMode);

    private static CustomerProvisioningSecretReferences CreateProfileSecretReferences() =>
        CustomerProvisioningSecretReferences.Create(
            "secret://database/primary",
            "secret://setup/token",
            "secret://keycloak/client",
            null,
            null,
            null,
            null,
            null,
            null);

    private static EventTenantProvisioningDefaults CreateTenantDefaults() =>
        EventTenantProvisioningDefaults.Create(
            "community",
            Guid.Parse("01980b1f-cc00-7000-8000-000000000030"),
            [EventTenantQuotaPolicy.Create("events.maximum", 10, 20)],
            "customer",
            "customer.example.test",
            "Customer",
            new Uri("https://assets.example.test/logo.png"),
            null,
            null,
            [Domain.Onboarding.EventTenantInitialSetting.Create(
                "appearance.language",
                EventTenantSettingValueKind.String,
                "en")]);

    private static ClientOnboardingOrder CreateOnboardingOrder(
        ClientFulfillmentSelection fulfillment) =>
        ClientOnboardingOrder.Create(
            Guid.Parse("01980b1f-cc00-7000-8000-000000000007"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000008"),
            Guid.Parse("01980b1f-cc00-7000-8000-000000000009"),
            "partner-portal",
            "order-123",
            fulfillment,
            Guid.Parse("01980b1f-cc00-7000-8000-00000000000a"),
            fulfillment.FulfillmentMode == ClientFulfillmentMode.TenantInExistingInstance
                ? new ClientOnboardingExecutionBinding(
                    Guid.Parse("01980b1f-cc00-7000-8000-00000000000b"),
                    new string('a', 64),
                    new string('b', 64),
                    new string('c', 64))
                : new ClientOnboardingExecutionBinding(
                    Guid.Parse("01980b1f-cc00-7000-8000-00000000000b"),
                    new string('a', 64),
                    new string('b', 64),
                    new string('c', 64),
                    Guid.Parse("01980b1f-cc00-7000-8000-00000000000c"),
                    Guid.Parse("01980b1f-cc00-7000-8000-00000000000d"),
                    1,
                    new string('d', 64),
                    new string('e', 64)),
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "operator-123",
            Now);

    private static CoolifyDeploymentObservation Observation(bool reverse)
    {
        CoolifyServerSummary[] servers =
        [
            new(1, "server-uuid", "ignored-display-name", true, true),
            new(2, "other-server", "other", true, true)
        ];
        CoolifyServiceSummary[] services =
        [
            new(
                30,
                "service-ui",
                "event-01980b1fcc0070008000000000000001-stack",
                20,
                1,
                "docker-compose"),
            new(31, "unrelated", "unrelated", 20, 1, "docker-compose")
        ];
        if (reverse)
        {
            Array.Reverse(servers);
            Array.Reverse(services);
        }

        return new CoolifyDeploymentObservation(
            servers,
            [new CoolifyProjectSummary(10, "shared-project", "Shared")],
            [new CoolifyEnvironmentSummary(20, "environment-uuid", "shared-project", "production")],
            services);
    }
}
