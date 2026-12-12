// ABOUTME: Maps provider reconciliation drift enum values to their stable contract codes.
// ABOUTME: Preserves the existing drift-code wire values used by reconciliation views.

using System.Security.Cryptography;
using System.Text;
using ControlPlane.Application.Abstractions;
using ControlPlane.Application.Authorization;
using ControlPlane.Application.Common;
using ControlPlane.Application.Features.Deployments;
using ControlPlane.Application.Infrastructure;
using ControlPlane.Application.Observability;
using ControlPlane.Application.Persistence;
using ControlPlane.Application.Security;
using ControlPlane.Domain.Evidence;
using ControlPlane.Domain.Infrastructure;
using ControlPlane.Domain.Observability;
using ControlPlane.Domain.Operations;
using FluentValidation;
using MediatR;

namespace ControlPlane.Application.Features.ManagedInstances;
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

