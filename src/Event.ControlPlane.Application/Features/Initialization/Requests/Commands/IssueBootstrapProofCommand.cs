// ABOUTME: Carries the deployment secret for one bootstrap proof issuance through MediatR.
// ABOUTME: Keeps plaintext memory internal and redacts command stringification.

using MediatR;

namespace Event.ControlPlane.Application.Features.Initialization;

public sealed class IssueBootstrapProofCommand(ReadOnlyMemory<char> deploymentSecret)
    : IRequest<BootstrapProofIssueResult>
{
    internal ReadOnlyMemory<char> DeploymentSecret { get; } = deploymentSecret;

    public override string ToString() => nameof(IssueBootstrapProofCommand);
}
