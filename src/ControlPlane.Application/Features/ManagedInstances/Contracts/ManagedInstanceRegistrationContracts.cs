// ABOUTME: Defines one-time managed-instance registration challenge, credential, and acknowledgement views.
// ABOUTME: Keeps raw secrets callback-scoped and preserves the existing secret-safe public shapes.

using System.Security.Cryptography;
using System.Text;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Observability;
using ControlPlane.Application.Security;
using ControlPlane.Domain.Deployments;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Registration;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.ManagedInstances;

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
