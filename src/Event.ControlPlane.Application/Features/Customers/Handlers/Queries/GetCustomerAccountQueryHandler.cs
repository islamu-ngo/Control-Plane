// ABOUTME: Reads a customer account within the installation's active partner boundary.
// ABOUTME: Preserves not-found behavior for absent and foreign-partner accounts.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.Customers;

public sealed class GetCustomerAccountQueryHandler(
    IPartnerAccountRepository partnerAccounts,
    ICustomerAccountRepository customerAccounts)
    : IRequestHandler<GetCustomerAccountQuery, CommandResult<CustomerAccountView>>
{
    public async Task<CommandResult<CustomerAccountView>> Handle(
        GetCustomerAccountQuery request,
        CancellationToken cancellationToken)
    {
        await new GetCustomerAccountQueryValidator()
            .ValidateAndThrowAsync(request, cancellationToken);
        var activePartner = await partnerAccounts.GetActiveAsync(cancellationToken);
        if (activePartner is null)
        {
            return CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                "partner_not_bootstrapped",
                ApplicationErrorCategory.NotFound,
                "This Control Plane does not have an active partner account."));
        }

        var customer = await customerAccounts.GetByIdAsync(
            request.CustomerAccountId,
            cancellationToken);
        return customer is null || customer.PartnerAccountId != activePartner.Id
            ? CommandResult<CustomerAccountView>.Failed(new ApplicationError(
                "customer_not_found",
                ApplicationErrorCategory.NotFound,
                "The customer account was not found."))
            : CommandResult<CustomerAccountView>.Succeeded(CustomerAccountView.From(customer));
    }
}
