// ABOUTME: Lists and reads bounded outbound webhook publication metadata for human administrators.
// ABOUTME: Enforces the active partner boundary before returning any publication evidence.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Domain.Accounts;
using MediatR;

namespace Event.ControlPlane.Application.Webhooks;

public sealed class OutboundWebhookPublicationQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    IOutboundWebhookPublicationRepository publications) :
    IRequestHandler<
        ListOutboundWebhookPublicationsQuery,
        CommandResult<PaginatedResult<OutboundWebhookPublicationView>>>,
    IRequestHandler<GetOutboundWebhookPublicationQuery, CommandResult<OutboundWebhookPublicationView>>
{
    public async Task<CommandResult<PaginatedResult<OutboundWebhookPublicationView>>> Handle(
        ListOutboundWebhookPublicationsQuery request,
        CancellationToken cancellationToken)
    {
        PageRequest page;
        try
        {
            page = new(request.PageNumber, request.PageSize);
        }
        catch (ArgumentOutOfRangeException)
        {
            return CommandResult<PaginatedResult<OutboundWebhookPublicationView>>.Failed(
                InvalidPage());
        }

        PartnerAccount? partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (partner is null)
        {
            return CommandResult<PaginatedResult<OutboundWebhookPublicationView>>.Failed(
                MissingPartner());
        }

        PaginatedResult<Event.ControlPlane.Domain.Webhooks.OutboundWebhookPublication> result =
            await publications.ListForOperationsAsync(partner.Id, page, cancellationToken);
        return CommandResult<PaginatedResult<OutboundWebhookPublicationView>>.Succeeded(
            new(
                [.. result.Items.Select(OutboundWebhookPublicationView.From)],
                result.PageNumber,
                result.PageSize,
                result.TotalCount));
    }

    public async Task<CommandResult<OutboundWebhookPublicationView>> Handle(
        GetOutboundWebhookPublicationQuery request,
        CancellationToken cancellationToken)
    {
        if (request.PublicationId.Version != 7)
        {
            return CommandResult<OutboundWebhookPublicationView>.Failed(InvalidId());
        }

        PartnerAccount? partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        var publication = await publications.GetByIdAsync(request.PublicationId, cancellationToken);
        return partner is null || publication is null || publication.PartnerAccountId != partner.Id
            ? CommandResult<OutboundWebhookPublicationView>.Failed(NotFound())
            : CommandResult<OutboundWebhookPublicationView>.Succeeded(
                OutboundWebhookPublicationView.From(publication));
    }

    internal static ApplicationError InvalidId() => new(
        "webhook_publication_id_invalid",
        ApplicationErrorCategory.Validation,
        "A valid webhook publication identifier is required.");

    internal static ApplicationError NotFound() => new(
        "webhook_publication_not_found",
        ApplicationErrorCategory.NotFound,
        "The webhook publication was not found.");

    internal static ApplicationError MissingPartner() => new(
        "partner_not_bootstrapped",
        ApplicationErrorCategory.NotFound,
        "This Control Plane does not have an active partner account.");

    private static ApplicationError InvalidPage() => new(
        "page_invalid",
        ApplicationErrorCategory.Validation,
        "Page number and page size are outside the supported range.");
}
