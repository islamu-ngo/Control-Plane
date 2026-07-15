// ABOUTME: Validates focused Coolify connection command shapes before credentials or provider calls are used.
// ABOUTME: Keeps validators handler-local and limits secret memory to the protected-store maximum.

using FluentValidation;
using System.Linq.Expressions;
using Event.ControlPlane.Domain.Infrastructure;

namespace Event.ControlPlane.Application.Features.InfrastructureConnections;

internal sealed class CreateCoolifyConnectionCommandValidator
    : AbstractValidator<CreateCoolifyConnectionCommand>
{
    public CreateCoolifyConnectionCommandValidator()
    {
        RuleFor(request => request.Endpoint)
            .NotNull()
            .Must(IsAbsoluteHttpUri)
            .WithMessage("An absolute HTTP or HTTPS endpoint is required.");
        RuleFor(request => request.TeamReference)
            .NotEmpty()
            .MaximumLength(200);
        RuleFor(request => request.Credential)
            .Must(IsBoundedCredential)
            .WithMessage("A bounded connector credential is required.");
        RuleFor(request => request.TokenPermissions)
            .Must(IsValidPermissionProfile)
            .WithMessage("A distinct non-root Coolify permission profile including read is required.");
    }

    private static bool IsAbsoluteHttpUri(Uri value) =>
        value.IsAbsoluteUri
        && value.OriginalString.Length <= 2_048
        && (value.Scheme == Uri.UriSchemeHttp || value.Scheme == Uri.UriSchemeHttps);

    private static bool IsBoundedCredential(ReadOnlyMemory<char> value) =>
        !value.IsEmpty && value.Length <= 16_384;

    internal static bool IsValidPermissionProfile(IReadOnlyList<CoolifyTokenPermission>? values) =>
        values is { Count: > 0 and <= 4 }
        && values.Distinct().Count() == values.Count
        && values.All(Enum.IsDefined)
        && values.Contains(CoolifyTokenPermission.Read);
}

internal sealed class RotateCoolifyCredentialCommandValidator
    : AbstractValidator<RotateCoolifyCredentialCommand>
{
    public RotateCoolifyCredentialCommandValidator()
    {
        RuleFor(request => request.ConnectionId).Must(IsVersion7);
        RuleFor(request => request.Credential)
            .Must(value => !value.IsEmpty && value.Length <= 16_384)
            .WithMessage("A bounded connector credential is required.");
        RuleFor(request => request.TokenPermissions)
            .Must(CreateCoolifyConnectionCommandValidator.IsValidPermissionProfile)
            .WithMessage("A distinct non-root Coolify permission profile including read is required.");
    }

    private static bool IsVersion7(Guid value) => value.Version == 7;
}

internal sealed class ConnectionIdCommandValidator<TCommand> : AbstractValidator<TCommand>
{
    public ConnectionIdCommandValidator(Expression<Func<TCommand, Guid>> selectId) =>
        RuleFor(selectId).Must(value => value.Version == 7);
}

internal sealed class ListCoolifyEnvironmentsQueryValidator
    : AbstractValidator<ListCoolifyEnvironmentsQuery>
{
    public ListCoolifyEnvironmentsQueryValidator()
    {
        RuleFor(request => request.ConnectionId).Must(value => value.Version == 7);
        RuleFor(request => request.ProjectUuid).NotEmpty().MaximumLength(200);
    }
}
