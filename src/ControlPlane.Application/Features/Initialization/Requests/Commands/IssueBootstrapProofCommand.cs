// ABOUTME: Carries the deployment secret for one bootstrap proof issuance through MediatR.
// ABOUTME: Keeps plaintext memory internal and redacts command stringification.

using ControlPlane.Application.Authorization;
using MediatR;

namespace ControlPlane.Application.Features.Initialization;

public sealed class IssueBootstrapProofCommand(ReadOnlyMemory<char> deploymentSecret)
    : IRequest<BootstrapProofIssueResult>, IAuthorizedRequest
{
    internal ReadOnlyMemory<char> DeploymentSecret { get; } = deploymentSecret;

    public override string ToString() => nameof(IssueBootstrapProofCommand);
}
