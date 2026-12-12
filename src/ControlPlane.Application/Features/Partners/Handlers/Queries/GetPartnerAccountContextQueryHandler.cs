// ABOUTME: Reads optional active-partner context for bootstrap flows.
// ABOUTME: Returns a successful empty context when no active partner exists.

using ControlPlane.Application.Common;
using ControlPlane.Application.Persistence;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed class GetPartnerAccountContextQueryHandler(
    IPartnerAccountRepository partnerAccounts)
    : IRequestHandler<GetPartnerAccountContextQuery, CommandResult<PartnerAccountContextView>>
{
    public async Task<CommandResult<PartnerAccountContextView>> Handle(
        GetPartnerAccountContextQuery request,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        return CommandResult<PartnerAccountContextView>.Succeeded(
            new PartnerAccountContextView(
                partner is null ? null : PartnerAccountView.From(partner)));
    }
}
