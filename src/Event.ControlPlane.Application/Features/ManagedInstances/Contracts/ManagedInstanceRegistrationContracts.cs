// ABOUTME: Defines one-time managed-instance registration challenge, credential, and acknowledgement views.
// ABOUTME: Keeps raw secrets callback-scoped and preserves the existing secret-safe public shapes.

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

public sealed record ManagedInstanceRegistrationChallengeView(
    Guid ManagedEventInstanceId,
    string RegistrationToken,
    DateTimeOffset ExpiresAt);

public sealed record ManagedInstanceCredentialInput(
    string KeyId,
    string Secret,
    IReadOnlyList<string> Scopes,
    DateTime ExpiresAt);

public sealed record ManagedInstanceRegistrationAcknowledgement(
    Guid ManagedInstanceId,
    Guid RegistrationAttemptId,
    string RegistrationState,
    Uri ManagementEndpoint,
    bool Replay);
