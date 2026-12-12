// ABOUTME: Bootstraps and reads the single active managed-hosting partner for this installation.
// ABOUTME: Generates ownership identifiers server-side and never accepts a partner scope from callers.

using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Persistence;
using ControlPlane.Domain.Accounts;
using ControlPlane.Domain.Evidence;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.Partners;

public sealed class BootstrapPartnerAccountCommandHandler(
    IPartnerAccountRepository partnerAccounts,
    IUnitOfWork unitOfWork,
    IUuidGenerator uuidGenerator,
    IClock clock)
    : IRequestHandler<BootstrapPartnerAccountCommand, CommandResult<PartnerAccountView>>
{
    public async Task<CommandResult<PartnerAccountView>> Handle(
        BootstrapPartnerAccountCommand request,
        CancellationToken cancellationToken)
    {
        await new BootstrapPartnerAccountCommandValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var displayName = request.DisplayName.Trim();
        return await unitOfWork.ExecuteInTransactionAsync(
            async transactionCancellationToken =>
            {
                var activePartner = await partnerAccounts.GetActiveAsync(transactionCancellationToken);
                if (activePartner is not null)
                {
                    return activePartner.DisplayName.Equals(displayName, StringComparison.Ordinal)
                        ? CommandResult<PartnerAccountView>.Succeeded(
                            PartnerAccountView.From(activePartner))
                        : CommandResult<PartnerAccountView>.Failed(new ApplicationError(
                            "partner_already_bootstrapped",
                            ApplicationErrorCategory.Conflict,
                            "This Control Plane already has an active partner account."));
                }

                var partner = PartnerAccount.Create(uuidGenerator.New(), displayName, clock.UtcNow);
                await partnerAccounts.AddAsync(partner, transactionCancellationToken);
                return CommandResult<PartnerAccountView>.Succeeded(PartnerAccountView.From(partner));
            },
            cancellationToken);
    }
}
