// ABOUTME: Defines managed-instance registration challenge and completion mutation requests.
// ABOUTME: Preserves MediatR responses and the existing resource-authorization classification.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
public sealed record IssueManagedInstanceRegistrationChallengeCommand(Guid ManagedEventInstanceId)
    : IRequest<CommandResult<ManagedInstanceRegistrationChallengeView>>, IAuthorizedRequest;

public sealed record CompleteManagedInstanceRegistrationCommand(
    Guid ManagedEventInstanceId,
    Guid RegistrationAttemptId,
    Guid EventInstanceId,
    string RegistrationToken,
    string RequestHash,
    string ManagementApiVersion,
    string EventVersion,
    EventDeploymentMode DeploymentMode,
    ManagedInstanceCredentialInput EventToControlPlaneCredential,
    ManagedInstanceCredentialInput ControlPlaneToEventCredential)
    : IRequest<CommandResult<ManagedInstanceRegistrationAcknowledgement>>;

