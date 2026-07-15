// ABOUTME: Defines one typed initial Event tenant setting in a provisioning profile.
// ABOUTME: Canonicalizes string, boolean, and integer values without accepting raw infrastructure input.

using System.Globalization;
using Event.ControlPlane.Domain.Common;
using Event.ControlPlane.Domain.Deployments;

namespace Event.ControlPlane.Domain.Onboarding;

public enum EventTenantSettingValueKind
{
    String,
    Boolean,
    Integer
}

public sealed record EventTenantInitialSetting
{
    private EventTenantInitialSetting()
    {
        Key = null!;
        Value = null!;
    }

    private EventTenantInitialSetting(
        string key,
        EventTenantSettingValueKind valueKind,
        string value)
    {
        Key = SpecificationGuard.ContractReference(key, nameof(key));
        if (!Enum.IsDefined(valueKind))
        {
            throw new ArgumentOutOfRangeException(nameof(valueKind));
        }

        ValueKind = valueKind;
        Value = NormalizeValue(valueKind, value);
    }

    public string Key { get; }
    public EventTenantSettingValueKind ValueKind { get; }
    public string Value { get; }

    public static EventTenantInitialSetting Create(
        string key,
        EventTenantSettingValueKind valueKind,
        string value) =>
        new(key, valueKind, value);

    private static string NormalizeValue(EventTenantSettingValueKind valueKind, string value)
    {
        if (valueKind == EventTenantSettingValueKind.String)
        {
            var normalized = DomainGuard.Required(value, 500, nameof(value));
            if (normalized.Any(char.IsControl))
            {
                throw new ArgumentException("Setting strings cannot contain control characters.", nameof(value));
            }

            return normalized;
        }

        if (valueKind == EventTenantSettingValueKind.Boolean
            && bool.TryParse(value, out var booleanValue))
        {
            return booleanValue ? "true" : "false";
        }

        if (valueKind == EventTenantSettingValueKind.Integer
            && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integerValue))
        {
            return integerValue.ToString(CultureInfo.InvariantCulture);
        }

        throw new ArgumentException("The initial setting value does not match its declared type.", nameof(value));
    }
}
