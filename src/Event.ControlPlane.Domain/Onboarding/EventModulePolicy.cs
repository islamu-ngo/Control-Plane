// ABOUTME: Defines one governed Event module reference in a customer provisioning profile.
// ABOUTME: Accepts only bounded contract references and carries no module implementation behavior.

using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public sealed record EventModulePolicy
{
    private EventModulePolicy()
    {
        Key = null!;
    }

    private EventModulePolicy(string key)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
    }

    public string Key { get; }

    public static EventModulePolicy Create(string key) => new(key);
}
