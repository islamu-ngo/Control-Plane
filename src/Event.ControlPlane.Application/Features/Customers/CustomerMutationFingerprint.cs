// ABOUTME: Fingerprints ordered normalized customer fields without delimiter ambiguity.
// ABOUTME: Shares one canonical encoding across human and partner-machine customer writes.

using System.Security.Cryptography;
using System.Text.Json;

namespace Event.ControlPlane.Application.Features.Customers;

internal static class CustomerMutationFingerprint
{
    public static byte[] Hash(params string[] values) =>
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values));
}
