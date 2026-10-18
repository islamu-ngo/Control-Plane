// ABOUTME: Refreshes protected cookie administrator authority on one explicit bounded cadence.
// ABOUTME: Serializes claim replacement through the existing ticket lease and version compare-and-swap.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace Event.ControlPlane.Blazor.Authentication;

internal sealed class AdminAuthorityTicketValidator(
    ProtectedTicketStore ticketStore,
    OidcSessionTokenService tokenService,
    AdminAuthorityClaimsEnricher claimsEnricher,
    TimeProvider timeProvider,
    ILogger<AdminAuthorityTicketValidator> logger)
{
    private const string ValidatedAtProperty = ".control-plane.admin-authority-validated-at";
    private static readonly TimeSpan LeaseTimeout = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan ValidationInterval = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan ValidationTimeout = TimeSpan.FromSeconds(20);
    private readonly TimeSpan _validationTimeout = ValidationTimeout;

    internal AdminAuthorityTicketValidator(
        ProtectedTicketStore ticketStore,
        OidcSessionTokenService tokenService,
        AdminAuthorityClaimsEnricher claimsEnricher,
        TimeProvider timeProvider,
        ILogger<AdminAuthorityTicketValidator> logger,
        TimeSpan validationTimeout)
        : this(ticketStore, tokenService, claimsEnricher, timeProvider, logger)
    {
        if (validationTimeout <= TimeSpan.Zero || validationTimeout > ValidationTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(validationTimeout));
        }

        _validationTimeout = validationTimeout;
    }

    internal async Task EnrichNewTicketAsync(
        ClaimsPrincipal principal,
        AuthenticationProperties properties,
        CancellationToken cancellationToken)
    {
        await claimsEnricher.EnrichAsync(principal, properties, cancellationToken);
        MarkValidated(properties);
    }

    internal async Task<ClaimsPrincipal> ValidateAsync(
        AuthenticationTicket ticket,
        string correlationId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (!RequiresValidation(ticket.Properties))
        {
            return ticket.Principal;
        }

        if (!ProtectedTicketStore.TryGetSessionKey(ticket, out var sessionKey))
        {
            AdminAuthorityClaimsEnricher.RemoveAdminClaims(ticket.Principal);
            return ticket.Principal;
        }

        using var validationDeadline = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        validationDeadline.CancelAfter(_validationTimeout);
        var validationToken = validationDeadline.Token;

        try
        {
            string? providerValidatedAccessToken = await tokenService.GetProviderValidatedAccessTokenAsync(
                ticket,
                correlationId,
                validationToken);
            await using var lease = await ticketStore.TryAcquireLeaseAsync(
                sessionKey,
                LeaseTimeout,
                validationToken);
            if (lease is null)
            {
                return Deny(ticket.Principal);
            }

            var current = await ticketStore.RetrieveForUpdateAsync(
                sessionKey,
                lease,
                validationToken);
            if (current is null)
            {
                return Deny(ticket.Principal);
            }

            if (!RequiresValidation(current.Properties))
            {
                return current.Principal;
            }

            var hasUsableAccessToken = OidcSessionTokenService.TryGetUsableAccessToken(
                current.Properties,
                out var currentAccessToken)
                && string.Equals(
                    currentAccessToken,
                    providerValidatedAccessToken,
                    StringComparison.Ordinal);
            await claimsEnricher.EnrichAsync(
                current.Principal,
                hasUsableAccessToken ? providerValidatedAccessToken : null,
                validationToken);
            MarkValidated(current.Properties);

            if (!ProtectedTicketStore.TryGetSessionVersion(current, out var expectedVersion))
            {
                return Deny(ticket.Principal);
            }

            var replacement = new AuthenticationTicket(
                current.Principal,
                current.Properties,
                current.AuthenticationScheme);
            if (!await ticketStore.TryReplaceAsync(
                    sessionKey,
                    expectedVersion,
                    replacement,
                    lease,
                    validationToken))
            {
                return Deny(ticket.Principal);
            }

            return replacement.Principal;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Control Plane administrator authority refresh failed. CorrelationId {CorrelationId}",
                correlationId);
            return Deny(ticket.Principal);
        }
    }

    private bool RequiresValidation(AuthenticationProperties properties) =>
        !properties.Items.TryGetValue(ValidatedAtProperty, out var value)
        || !DateTimeOffset.TryParseExact(
            value,
            "O",
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var validatedAt)
        || validatedAt > timeProvider.GetUtcNow()
        || timeProvider.GetUtcNow() - validatedAt >= ValidationInterval;

    private void MarkValidated(AuthenticationProperties properties) =>
        properties.Items[ValidatedAtProperty] = timeProvider.GetUtcNow()
            .ToString("O", CultureInfo.InvariantCulture);

    private static ClaimsPrincipal Deny(ClaimsPrincipal principal)
    {
        AdminAuthorityClaimsEnricher.RemoveAdminClaims(principal);
        return principal;
    }
}
