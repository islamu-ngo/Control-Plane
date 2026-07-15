// ABOUTME: Canonicalizes onboarding requests into deterministic hashes for preview and idempotency checks.
// ABOUTME: Preserves the current normalized JSON fields and secret-free hashing behavior.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Event.ControlPlane.Application.Authorization;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Infrastructure;
using Event.ControlPlane.Domain.Deployments;
using Event.ControlPlane.Domain.Onboarding;
using Event.ControlPlane.Domain.Operations;
using MediatR;

namespace Event.ControlPlane.Application.Features.Onboarding;
internal sealed record CanonicalClientOnboardingRequest(
    ClientOnboardingRequestInput Request,
    string Json,
    string Hash,
    byte[] HashBytes);

public sealed class ClientOnboardingRequestCanonicalizer
{
    internal CanonicalClientOnboardingRequest Canonicalize(ClientOnboardingRequestInput request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalized = request with
        {
            ExternalSource = request.ExternalSource.Trim().ToLowerInvariant(),
            ExternalReference = request.ExternalReference.Trim(),
            ExpectedProfileHash = request.ExpectedProfileHash.Trim()
        };

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("customerAccountId", normalized.CustomerAccountId);
            writer.WriteString("externalSource", normalized.ExternalSource);
            writer.WriteString("externalReference", normalized.ExternalReference);
            writer.WriteNumber("profileRevision", normalized.ProfileRevision);
            writer.WriteString("expectedProfileHash", normalized.ExpectedProfileHash);
            writer.WriteString("fulfillmentMode", normalized.FulfillmentMode.ToString());
            writer.WriteString("eventDeploymentMode", normalized.EventDeploymentMode.ToString());
            if (normalized.InfrastructurePlacement is { } placement)
            {
                writer.WriteString("infrastructurePlacement", placement.ToString());
            }
            else
            {
                writer.WriteNull("infrastructurePlacement");
            }

            if (normalized.TargetManagedInstanceId is { } targetId)
            {
                writer.WriteString("targetManagedInstanceId", targetId);
            }
            else
            {
                writer.WriteNull("targetManagedInstanceId");
            }

            if (normalized.DedicatedDeploymentId is { } deploymentId)
            {
                writer.WriteString("dedicatedDeploymentId", deploymentId);
            }
            else
            {
                writer.WriteNull("dedicatedDeploymentId");
            }

            writer.WritePropertyName("tenant");
            WriteTenant(writer, normalized.Tenant);

            writer.WriteEndObject();
        }

        var bytes = buffer.WrittenSpan.ToArray();
        var hashBytes = SHA256.HashData(bytes);
        return new(
            normalized,
            Encoding.UTF8.GetString(bytes),
            Convert.ToHexString(hashBytes).ToLowerInvariant(),
            hashBytes);
    }

    internal static byte[] HashMutation(string route, Guid orderId) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{route}\n{orderId:D}"));

    public static string CanonicalizeTenantIntent(ClientTenantProvisioningInput tenant)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteTenant(writer, tenant);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteTenant(Utf8JsonWriter writer, ClientTenantProvisioningInput? tenant)
    {
        if (tenant is null)
        {
            writer.WriteNullValue();
            return;
        }

        var administrator = tenant.Administrator
            ?? throw new ArgumentException("A tenant administrator is required.", nameof(tenant));

        writer.WriteStartObject();
        writer.WriteString("tenantName", tenant.TenantName.Trim());
        writer.WriteString("tenantSlug", tenant.TenantSlug.Trim().ToLowerInvariant());
        writer.WritePropertyName("administrator");
        writer.WriteStartObject();
        if (administrator.ExternalIdentity is { } identity)
        {
            writer.WritePropertyName("externalIdentity");
            writer.WriteStartObject();
            writer.WriteString("identityProvider", identity.IdentityProvider.Trim());
            writer.WriteString("subject", identity.Subject.Trim());
            writer.WriteString("email", identity.Email.Trim().ToLowerInvariant());
            writer.WriteString("firstName", identity.FirstName.Trim());
            writer.WriteString("lastName", identity.LastName.Trim());
            WriteOptional(writer, "displayName", identity.DisplayName);
            writer.WriteBoolean("emailVerified", identity.EmailVerified);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("externalIdentity");
        }

        if (administrator.Invitation is { } invitation)
        {
            writer.WritePropertyName("invitation");
            writer.WriteStartObject();
            writer.WriteString("email", invitation.Email.Trim().ToLowerInvariant());
            writer.WriteString("firstName", invitation.FirstName.Trim());
            writer.WriteString("lastName", invitation.LastName.Trim());
            WriteOptional(writer, "displayName", invitation.DisplayName);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("invitation");
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value.Trim());
        }
    }
}
