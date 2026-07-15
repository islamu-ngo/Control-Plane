// ABOUTME: Defines one bounded Event tenant quota default and provider ceiling.
// ABOUTME: Rejects negative limits and defaults that exceed their permitted maximum.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed record EventTenantQuotaPolicy
{
    private EventTenantQuotaPolicy()
    {
        Key = null!;
    }

    private EventTenantQuotaPolicy(string key, long defaultLimit, long maximumLimit)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
        if (defaultLimit < 0 || maximumLimit < defaultLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumLimit),
                "Quota defaults must be non-negative and cannot exceed their provider ceiling.");
        }

        DefaultLimit = defaultLimit;
        MaximumLimit = maximumLimit;
    }

    public string Key { get; }
    public long DefaultLimit { get; }
    public long MaximumLimit { get; }

    public static EventTenantQuotaPolicy Create(string key, long defaultLimit, long maximumLimit) =>
        new(key, defaultLimit, maximumLimit);
}
