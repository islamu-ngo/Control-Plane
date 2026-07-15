// ABOUTME: Reads the single active partner account for the installation.
// ABOUTME: Preserves the partner-not-bootstrapped failure contract.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using MediatR;

namespace Event.ControlPlane.Application.Features.Partners;

public sealed class GetCurrentPartnerAccountQueryHandler(
    IPartnerAccountRepository partnerAccounts)
    : IRequestHandler<GetCurrentPartnerAccountQuery, CommandResult<PartnerAccountView>>
{
    public async Task<CommandResult<PartnerAccountView>> Handle(
        GetCurrentPartnerAccountQuery request,
        CancellationToken cancellationToken)
    {
        var partner = await partnerAccounts.GetActiveAsync(cancellationToken);
        return partner is null
            ? CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."))
            : CommandResult<PartnerAccountView>.Succeeded(PartnerAccountView.From(partner));
    }
}
