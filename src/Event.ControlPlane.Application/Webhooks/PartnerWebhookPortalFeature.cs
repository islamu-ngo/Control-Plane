// ABOUTME: Converges one partner-owned Svix application and creates scoped short-lived portal access.
// ABOUTME: Persists only opaque provider references and never exposes the provider API credential.

using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using Event.ControlPlane.Domain.Webhooks;
using MediatR;

namespace Event.ControlPlane.Application.Webhooks;

public sealed record CreateWebhookPortalAccessCommand
    : IRequest<CommandResult<WebhookPortalAccessView>>, IPartnerMachineAuthorizedRequest
{
    public static PartnerMachinePermission RequiredPermission =>
        PartnerMachinePermission.OnboardingCreate;
}

public sealed record WebhookPortalAccessView(Uri Url, DateTimeOffset ExpiresAt);

public sealed class CreateWebhookPortalAccessCommandHandler(
    ICurrentActor currentActor,
    IPartnerAccountRepository partnerAccounts,
    IPartnerWebhookApplicationRepository applications,
    ISvixMessagePublisher svix,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<CreateWebhookPortalAccessCommand, CommandResult<WebhookPortalAccessView>>
{
    private static readonly TimeSpan PortalLifetime = TimeSpan.FromMinutes(15);
    private static readonly string[] PortalCapabilities =
    [
        "ViewBase",
        "ManageEndpoint",
        "ManageEndpointSecret"
    ];

    public async Task<CommandResult<WebhookPortalAccessView>> Handle(
        CreateWebhookPortalAccessCommand request,
        CancellationToken cancellationToken)
    {
        if (!currentActor.IsAuthenticated
            || currentActor.Kind != CurrentActorKind.PartnerMachine
            || currentActor.PartnerAccountId is not { Version: 7 } partnerId)
        {
            return Failed("webhook_partner_required", ApplicationErrorCategory.Authorization);
        }

        PartnerAccount? partner = await partnerAccounts.GetByIdAsync(partnerId, cancellationToken);
        if (partner is null || partner.Status != AccountStatus.Active)
        {
            return Failed("webhook_partner_not_found", ApplicationErrorCategory.NotFound);
        }

        PartnerWebhookApplication? mapping = await applications.GetByPartnerAccountIdAsync(
            partnerId,
            cancellationToken);
        if (mapping is null)
        {
            SvixApplicationResult ensured = await svix.EnsureApplicationAsync(
                new SvixEnsureApplicationRequest(
                    partnerId,
                    $"partner-{partnerId:N}",
                    $"Partner {partnerId:D}",
                    partnerId.ToString("D")),
                cancellationToken);
            if (ensured.Outcome != SvixApplicationOutcome.Ready
                || string.IsNullOrWhiteSpace(ensured.ApplicationReference))
            {
                return Failed("webhook_provider_unavailable", ApplicationErrorCategory.Dependency);
            }

            mapping = await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    PartnerWebhookApplication? existing =
                        await applications.GetByPartnerAccountIdAsync(
                            partnerId,
                            transactionCancellationToken);
                    if (existing is not null)
                    {
                        return existing;
                    }

                    var created = PartnerWebhookApplication.Create(
                        uuidGenerator.New(),
                        partnerId,
                        ensured.ApplicationReference,
                        clock.UtcNow);
                    await applications.AddAsync(created, transactionCancellationToken);
                    return created;
                },
                cancellationToken);
        }

        SvixPortalAccessResult portal = await svix.CreatePortalAccessAsync(
            new SvixPortalAccessRequest(
                mapping.ProviderApplicationReference,
                PortalLifetime,
                PortalCapabilities),
            cancellationToken);
        return portal.Outcome == SvixPortalAccessOutcome.Created && portal.Url is not null
            ? CommandResult<WebhookPortalAccessView>.Succeeded(
                new WebhookPortalAccessView(portal.Url, clock.UtcNow.Add(PortalLifetime)))
            : Failed("webhook_portal_unavailable", ApplicationErrorCategory.Dependency);
    }

    private static CommandResult<WebhookPortalAccessView> Failed(
        string code,
        ApplicationErrorCategory category) =>
        CommandResult<WebhookPortalAccessView>.Failed(new ApplicationError(
            code,
            category,
            "Webhook portal access is unavailable."));
}
