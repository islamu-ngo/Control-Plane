// ABOUTME: Defines the Event management API, scope, environment, and credential-lifetime constants.
// ABOUTME: Preserves the registration protocol contract used by managed Event instances.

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
public static class EventManagementContract
{
    public const string ApiVersion = "1.0";
    public const string EventToControlPlaneScope = "event-instance:register";
    public const string ControlPlaneReadScope = "event-management:read";
    public const string ControlPlaneWriteScope = "event-management:write";
    public const string ManagedModeEnvironmentVariable = "CONTROL_PLANE_MANAGED_MODE";
    public const string ControlPlaneUrlEnvironmentVariable = "CONTROL_PLANE_URL";
    public const string ManagedInstanceIdEnvironmentVariable = "CONTROL_PLANE_INSTANCE_ID";
    public const string RegistrationTokenEnvironmentVariable = "CONTROL_PLANE_REGISTRATION_TOKEN";
    public static readonly TimeSpan MaximumCredentialLifetime = TimeSpan.FromDays(365);
}

