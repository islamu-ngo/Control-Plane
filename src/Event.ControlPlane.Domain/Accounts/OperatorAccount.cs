// ABOUTME: Models operator identity, lifecycle, and typed application-role assignments.
// ABOUTME: Keeps pending enrollment and active-owner behavior free of framework concerns.

using System.Collections.ObjectModel;
using Event.ControlPlane.Domain.Common;

namespace Event.ControlPlane.Domain.Accounts;

public sealed class OperatorAccount
{
    private readonly List<OperatorRoleAssignment> _roleAssignments = [];
    private readonly ReadOnlyCollection<OperatorRoleAssignment> _readOnlyRoleAssignments;

    private OperatorAccount()
    {
        KeycloakSubject = null!;
        _readOnlyRoleAssignments = _roleAssignments.AsReadOnly();
    }

    public Guid Id { get; private set; }
    public string KeycloakSubject { get; private set; }
    public OperatorAccountStatus Status { get; private set; }
    public bool IsDisabled => Status == OperatorAccountStatus.Disabled;
    public bool IsActive => Status == OperatorAccountStatus.Active;
    public bool IsOwner => HasRole(OperatorRole.Owner);
    public IReadOnlyCollection<OperatorRoleAssignment> RoleAssignments => _readOnlyRoleAssignments;
    public long Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static OperatorAccount EnrollPending(
        Guid id,
        string keycloakSubject,
        DateTimeOffset createdAt) =>
        Create(id, keycloakSubject, createdAt);

    public static OperatorAccount CreateInitialOwner(
        Guid id,
        string keycloakSubject,
        DateTimeOffset createdAt)
    {
        var account = Create(id, keycloakSubject, createdAt);
        account.Status = OperatorAccountStatus.Active;
        account.AddRoleAssignment(OperatorRole.Owner, account.CreatedAt);
        return account;
    }

    public bool HasRole(OperatorRole role) =>
        Status == OperatorAccountStatus.Active
        && _roleAssignments.Any(assignment => assignment.Role == role);

    public void Activate(IEnumerable<OperatorRole> roles, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        if (Status != OperatorAccountStatus.Pending)
        {
            throw new InvalidOperationException("Only a pending operator can be activated.");
        }

        foreach (var role in NormalizeRoles(roles))
        {
            AddRoleAssignment(role, changedAt);
        }

        Status = OperatorAccountStatus.Active;
        RecordChange(changedAt);
    }

    public void Enable(DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        if (Status != OperatorAccountStatus.Disabled)
        {
            throw new InvalidOperationException("Only a disabled operator can be enabled.");
        }

        if (_roleAssignments.Count == 0)
        {
            throw new InvalidOperationException("An operator requires at least one role before being enabled.");
        }

        Status = OperatorAccountStatus.Active;
        RecordChange(changedAt);
    }

    public void Disable(DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        if (Status != OperatorAccountStatus.Active)
        {
            throw new InvalidOperationException("Only an active operator can be disabled.");
        }

        Status = OperatorAccountStatus.Disabled;
        RecordChange(changedAt);
    }

    public void GrantRole(OperatorRole role, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        EnsureActive();
        RequireRole(role, nameof(role));

        if (_roleAssignments.Any(assignment => assignment.Role == role))
        {
            throw new InvalidOperationException("The operator already has that role.");
        }

        AddRoleAssignment(role, changedAt);
        RecordChange(changedAt);
    }

    public void RevokeRole(OperatorRole role, DateTimeOffset changedAt)
    {
        EnsureChangedAt(changedAt);
        EnsureActive();
        RequireRole(role, nameof(role));

        var assignment = _roleAssignments.SingleOrDefault(candidate => candidate.Role == role);
        if (assignment is null)
        {
            throw new InvalidOperationException("The operator does not have that role.");
        }

        if (_roleAssignments.Count == 1)
        {
            throw new InvalidOperationException("An active operator must retain at least one role.");
        }

        _roleAssignments.Remove(assignment);
        RecordChange(changedAt);
    }

    private static OperatorAccount Create(Guid id, string keycloakSubject, DateTimeOffset createdAt)
    {
        var account = new OperatorAccount
        {
            Id = DomainIdentity.RequireVersion7(id, nameof(id)),
            KeycloakSubject = DomainGuard.Required(keycloakSubject, 200, nameof(keycloakSubject)),
            Status = OperatorAccountStatus.Pending,
            CreatedAt = UtcTime.Require(createdAt, nameof(createdAt)),
            Revision = 1
        };
        account.UpdatedAt = account.CreatedAt;
        return account;
    }

    private void EnsureChangedAt(DateTimeOffset changedAt) =>
        UtcTime.RequireNotBefore(changedAt, UpdatedAt, nameof(changedAt));

    private void EnsureActive()
    {
        if (Status != OperatorAccountStatus.Active)
        {
            throw new InvalidOperationException("Only an active operator can change roles.");
        }
    }

    private void AddRoleAssignment(OperatorRole role, DateTimeOffset assignedAt)
    {
        _roleAssignments.Add(OperatorRoleAssignment.Create(Id, role, assignedAt));
        _roleAssignments.Sort((left, right) => left.Role.CompareTo(right.Role));
    }

    private void RecordChange(DateTimeOffset changedAt)
    {
        Revision = checked(Revision + 1);
        UpdatedAt = changedAt;
    }

    private static OperatorRole[] NormalizeRoles(IEnumerable<OperatorRole> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var normalized = roles.ToArray();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("At least one operator role is required.", nameof(roles));
        }

        if (normalized.Any(role => !Enum.IsDefined(role)))
        {
            throw new ArgumentException("An approved operator role is required.", nameof(roles));
        }

        if (normalized.Distinct().Count() != normalized.Length)
        {
            throw new ArgumentException("Operator roles must be unique.", nameof(roles));
        }

        Array.Sort(normalized);
        return normalized;
    }

    private static void RequireRole(OperatorRole role, string parameterName)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException("An approved operator role is required.", parameterName);
        }
    }
}
