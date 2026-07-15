// ABOUTME: Maps provider reconciliation drift enum values to their stable contract codes.
// ABOUTME: Preserves the existing drift-code wire values used by reconciliation views.

using System.Security.Cryptography;
using System.Text;
using Event.ControlPlane.Application.Abstractions;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Deployments;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Persistence;
using Event.ControlPlane.Application.Security;
using Event.ControlPlane.Domain.Evidence;
using Event.ControlPlane.Domain.Infrastructure;
using Event.ControlPlane.Domain.Observability;
using Event.ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace Event.ControlPlane.Application.Features.ManagedInstances;
internal static class ProviderReconciliationDriftCodes
{
    public static string ToCode(ProviderReconciliationDriftCode code) =>
        code switch
        {
            ProviderReconciliationDriftCode.ProjectIdentity => "coolify-project-identity-drift",
            ProviderReconciliationDriftCode.EnvironmentIdentity => "coolify-environment-identity-drift",
            ProviderReconciliationDriftCode.ServerIdentity => "coolify-server-identity-drift",
            ProviderReconciliationDriftCode.ServiceIdentity => "coolify-service-identity-drift",
            ProviderReconciliationDriftCode.ServiceName => "coolify-service-name-drift",
            ProviderReconciliationDriftCode.ServicePlacement => "coolify-service-placement-drift",
            ProviderReconciliationDriftCode.ServiceCompose => "coolify-service-compose-drift",
            ProviderReconciliationDriftCode.ServiceEnvironment => "coolify-service-environment-drift",
            ProviderReconciliationDriftCode.ServiceEnvironmentIndeterminate =>
                "coolify-service-environment-indeterminate",
            ProviderReconciliationDriftCode.ServiceDomains => "coolify-service-domain-drift",
            ProviderReconciliationDriftCode.ServiceDomainsIndeterminate =>
                "coolify-service-domain-indeterminate",
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
}

