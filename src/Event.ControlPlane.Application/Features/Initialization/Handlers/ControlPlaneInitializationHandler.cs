// ABOUTME: Adapts initialization queries and commands to the existing atomic bootstrap service.
// ABOUTME: Preserves authenticated-human, one-time proof, closure, and fixed-time secret semantics.

using MediatR;

namespace Event.ControlPlane.Application.Features.Initialization;

public sealed class ControlPlaneInitializationHandler(ControlPlaneBootstrapService service)
    : IRequestHandler<GetControlPlaneInitializationQuery, bool>,
      IRequestHandler<IssueBootstrapProofCommand, BootstrapProofIssueResult>,
      IRequestHandler<ClaimFirstOwnerCommand, BootstrapClaimResult>,
      IRequestHandler<RotateBootstrapSecretCommand, BootstrapSecretRotationStatus>
{
    public Task<bool> Handle(
        GetControlPlaneInitializationQuery request,
        CancellationToken cancellationToken) =>
        service.IsOpenAsync(cancellationToken);

    public Task<BootstrapProofIssueResult> Handle(
        IssueBootstrapProofCommand request,
        CancellationToken cancellationToken) =>
        service.IssueProofAsync(request.DeploymentSecret, cancellationToken);

    public Task<BootstrapClaimResult> Handle(
        ClaimFirstOwnerCommand request,
        CancellationToken cancellationToken) =>
        service.ClaimFirstOwnerAsync(request.Proof, cancellationToken);

    public Task<BootstrapSecretRotationStatus> Handle(
        RotateBootstrapSecretCommand request,
        CancellationToken cancellationToken) =>
        service.RotateDeploymentSecretAsync(
            request.CurrentSecret,
            request.ReplacementSecret,
            cancellationToken);
}
