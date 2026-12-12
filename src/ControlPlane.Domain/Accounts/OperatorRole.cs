// ABOUTME: Defines the fixed application-role catalog assignable to Control Plane operators.
// ABOUTME: Keeps authority role names typed and independent from identity-provider groups.

namespace ControlPlane.Domain.Accounts;

public enum OperatorRole
{
    Owner,
    Administrator,
    OperationsEngineer,
    SupportEngineer,
    Auditor
}
