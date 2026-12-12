// ABOUTME: Defines the independent Control Plane PostgreSQL unit-of-work model.
// ABOUTME: Applies explicit mappings without Event tenant filters, RLS bypass, or soft-delete behavior.

using ControlPlane.Domain.Accounts;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Messaging;
using ControlPlane.Domain.Observability;
using ControlPlane.Domain.Onboarding;
using ControlPlane.Domain.Operations;
using ControlPlane.Domain.Registration;
using ControlPlane.Domain.Security;
using ControlPlane.Domain.Support;
using ControlPlane.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace ControlPlane.Persistence;

public sealed class ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options)
    : DbContext(options)
{
    public DbSet<PartnerAccount> PartnerAccounts => Set<PartnerAccount>();
    public DbSet<OperatorAccount> OperatorAccounts => Set<OperatorAccount>();
    public DbSet<OperatorRoleAssignment> OperatorRoleAssignments => Set<OperatorRoleAssignment>();
    public DbSet<ControlPlaneInitialization> ControlPlaneInitialization => Set<ControlPlaneInitialization>();
    public DbSet<BootstrapProof> BootstrapProofs => Set<BootstrapProof>();
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<InfrastructureConnection> InfrastructureConnections => Set<InfrastructureConnection>();
    public DbSet<ManagedInstanceProviderResourceBinding> ManagedInstanceProviderResourceBindings =>
        Set<ManagedInstanceProviderResourceBinding>();
    public DbSet<EventDeployment> EventDeployments => Set<EventDeployment>();
    public DbSet<EventDeploymentRevision> EventDeploymentRevisions => Set<EventDeploymentRevision>();
    public DbSet<ManagedEventInstance> ManagedEventInstances => Set<ManagedEventInstance>();
    public DbSet<ClientOnboardingOrder> ClientOnboardingOrders => Set<ClientOnboardingOrder>();
    public DbSet<ClientOnboardingTenantPreview> ClientOnboardingTenantPreviews =>
        Set<ClientOnboardingTenantPreview>();
    public DbSet<ClientOnboardingDedicatedPreview> ClientOnboardingDedicatedPreviews =>
        Set<ClientOnboardingDedicatedPreview>();
    public DbSet<ClientOnboardingOrderEvent> ClientOnboardingOrderEvents =>
        Set<ClientOnboardingOrderEvent>();
    public DbSet<PartnerWebhookApplication> PartnerWebhookApplications =>
        Set<PartnerWebhookApplication>();
    public DbSet<OutboundWebhookPublication> OutboundWebhookPublications =>
        Set<OutboundWebhookPublication>();
    public DbSet<CustomerProvisioningProfileRevision> CustomerProvisioningProfileRevisions =>
        Set<CustomerProvisioningProfileRevision>();
    public DbSet<ManagedTenantBinding> ManagedTenantBindings => Set<ManagedTenantBinding>();
    public DbSet<ProvisioningOperation> ProvisioningOperations => Set<ProvisioningOperation>();
    public DbSet<DeploymentProviderResource> DeploymentProviderResources => Set<DeploymentProviderResource>();
    public DbSet<RegistrationChallenge> RegistrationChallenges => Set<RegistrationChallenge>();
    public DbSet<MachineCredentialMetadata> MachineCredentialMetadata => Set<MachineCredentialMetadata>();
    public DbSet<InstanceSnapshot> InstanceSnapshots => Set<InstanceSnapshot>();
    public DbSet<BackupSnapshot> BackupSnapshots => Set<BackupSnapshot>();
    public DbSet<ProviderReconciliationSnapshot> ProviderReconciliationSnapshots =>
        Set<ProviderReconciliationSnapshot>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<SupportGrant> SupportGrants => Set<SupportGrant>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<CommercialAttributionEntry> CommercialAttributionEntries => Set<CommercialAttributionEntry>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<CredentialFileIntent> CredentialFileIntents => Set<CredentialFileIntent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ControlPlaneDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
