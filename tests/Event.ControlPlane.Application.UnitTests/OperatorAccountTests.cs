// ABOUTME: Verifies the operator account lifecycle, typed role assignments, and owner invariants.
// ABOUTME: Covers Pending enrollment, activation, authority gating, rehydration, and monotonic revisions.

using System.Collections.ObjectModel;
using System.Reflection;
using Event.ControlPlane.Domain.Accounts;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class OperatorAccountTests
{
    private static readonly DateTimeOffset CreatedAt =
        new(2026, 7, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid OperatorId =
        Guid.Parse("01980f0c-4300-7000-8000-000000000010");

    [Test]
    public async Task EnrollPending_ValidatesIdentitySubjectAndUtcTime()
    {
        await Assert.That(() => OperatorAccount.EnrollPending(
                Guid.NewGuid(),
                "operator-subject",
                CreatedAt))
            .Throws<ArgumentException>();

        await Assert.That(() => OperatorAccount.EnrollPending(
                OperatorId,
                "   ",
                CreatedAt))
            .Throws<ArgumentException>();

        await Assert.That(() => OperatorAccount.EnrollPending(
                OperatorId,
                "operator-subject",
                CreatedAt.ToOffset(TimeSpan.FromHours(1))))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task EnrollPending_HasNoAuthorityUntilActivated()
    {
        var account = OperatorAccount.EnrollPending(
            OperatorId,
            "operator-subject",
            CreatedAt);

        await Assert.That(account.Status).IsEqualTo(OperatorAccountStatus.Pending);
        await Assert.That(account.RoleAssignments).IsEmpty();
        await Assert.That(account.HasRole(OperatorRole.Auditor)).IsFalse();

        await Assert.That(() => account.GrantRole(
                OperatorRole.Auditor,
                CreatedAt.AddMinutes(1)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Activate_CreatesTypedUniqueAssignmentsAndAuthority()
    {
        var account = OperatorAccount.EnrollPending(
            OperatorId,
            "operator-subject",
            CreatedAt);

        account.Activate(
            [OperatorRole.OperationsEngineer, OperatorRole.Auditor],
            CreatedAt.AddMinutes(1));

        await Assert.That(account.Status).IsEqualTo(OperatorAccountStatus.Active);
        await Assert.That(account.HasRole(OperatorRole.OperationsEngineer)).IsTrue();
        await Assert.That(account.HasRole(OperatorRole.Auditor)).IsTrue();
        await Assert.That(account.RoleAssignments.Select(assignment => assignment.Role))
            .IsEquivalentTo([OperatorRole.OperationsEngineer, OperatorRole.Auditor]);
        await Assert.That(account.RoleAssignments.All(
            assignment => assignment.OperatorAccountId == OperatorId
                && assignment.AssignedAt == CreatedAt.AddMinutes(1)))
            .IsTrue();
    }

    [Test]
    public async Task Activate_RejectsEmptyDuplicateAndUnknownRoles()
    {
        var account = OperatorAccount.EnrollPending(
            OperatorId,
            "operator-subject",
            CreatedAt);

        await Assert.That(() => account.Activate([], CreatedAt.AddMinutes(1)))
            .Throws<ArgumentException>();
        await Assert.That(() => account.Activate(
                [OperatorRole.Auditor, OperatorRole.Auditor],
                CreatedAt.AddMinutes(1)))
            .Throws<ArgumentException>();
        await Assert.That(() => account.Activate(
                [(OperatorRole)999],
                CreatedAt.AddMinutes(1)))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Disable_RetainsAssignmentsButRemovesAuthority_AndEnableRestoresIt()
    {
        var account = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "operator-subject",
            CreatedAt);

        account.Disable(CreatedAt.AddMinutes(1));

        await Assert.That(account.Status).IsEqualTo(OperatorAccountStatus.Disabled);
        await Assert.That(account.RoleAssignments.Select(assignment => assignment.Role))
            .IsEquivalentTo([OperatorRole.Owner]);
        await Assert.That(account.IsOwner).IsFalse();

        account.Enable(CreatedAt.AddMinutes(2));

        await Assert.That(account.IsOwner).IsTrue();
        await Assert.That(account.Revision).IsEqualTo(3);
    }

    [Test]
    public async Task RoleChanges_RequireActiveAccountAndPreserveAtLeastOneAssignment()
    {
        var account = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "operator-subject",
            CreatedAt);

        account.GrantRole(OperatorRole.Auditor, CreatedAt.AddMinutes(1));
        account.RevokeRole(OperatorRole.Owner, CreatedAt.AddMinutes(2));

        await Assert.That(account.HasRole(OperatorRole.Auditor)).IsTrue();
        await Assert.That(account.IsOwner).IsFalse();
        await Assert.That(() => account.RevokeRole(
                OperatorRole.Auditor,
                CreatedAt.AddMinutes(3)))
            .Throws<InvalidOperationException>();

        account.Disable(CreatedAt.AddMinutes(3));
        await Assert.That(() => account.GrantRole(
                OperatorRole.Owner,
                CreatedAt.AddMinutes(4)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task StateChanges_RequireMonotonicUtcTimeAndAdvanceRevision()
    {
        var account = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "operator-subject",
            CreatedAt);

        await Assert.That(() => account.GrantRole(
                OperatorRole.Auditor,
                CreatedAt.AddMinutes(-1)))
            .Throws<ArgumentOutOfRangeException>();

        account.GrantRole(OperatorRole.Auditor, CreatedAt.AddMinutes(1));
        account.Disable(CreatedAt.AddMinutes(2));

        await Assert.That(account.Revision).IsEqualTo(3);
        await Assert.That(account.UpdatedAt).IsEqualTo(CreatedAt.AddMinutes(2));
        await Assert.That(account.IsDisabled).IsTrue();
    }

    [Test]
    public async Task RepeatedStateTransition_IsRejectedWithoutChangingRevisionOrUpdatedAt()
    {
        var account = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "operator-subject",
            CreatedAt);

        var activeRevision = account.Revision;
        var activeUpdatedAt = account.UpdatedAt;

        await Assert.That(() => account.Enable(CreatedAt.AddMinutes(1)))
            .Throws<InvalidOperationException>();
        await Assert.That(account.Revision).IsEqualTo(activeRevision);
        await Assert.That(account.UpdatedAt).IsEqualTo(activeUpdatedAt);

        account.Disable(CreatedAt.AddMinutes(1));

        var disabledRevision = account.Revision;
        var disabledUpdatedAt = account.UpdatedAt;

        await Assert.That(() => account.Disable(CreatedAt.AddMinutes(2)))
            .Throws<InvalidOperationException>();
        await Assert.That(account.Revision).IsEqualTo(disabledRevision);
        await Assert.That(account.UpdatedAt).IsEqualTo(disabledUpdatedAt);
    }

    [Test]
    public async Task PersistenceEntities_HaveOnlyPrivateParameterlessConstructors()
    {
        foreach (var type in new[] { typeof(OperatorAccount), typeof(OperatorRoleAssignment) })
        {
            var constructors = type.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            await Assert.That(constructors.Length).IsEqualTo(1);
            await Assert.That(constructors[0].IsPrivate).IsTrue();
            await Assert.That(constructors[0].GetParameters()).IsEmpty();
        }
    }

    [Test]
    public async Task RoleAssignments_AreReadOnly_AndPrivateMaterializationStartsEmpty()
    {
        var account = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "operator-subject",
            CreatedAt);

        await Assert.That(account.RoleAssignments is ReadOnlyCollection<OperatorRoleAssignment>).IsTrue();
        await Assert.That(() => ((IList<OperatorRoleAssignment>)account.RoleAssignments).Clear())
            .Throws<NotSupportedException>();

        var materialized = (OperatorAccount)Activator.CreateInstance(typeof(OperatorAccount), nonPublic: true)!;
        var assignmentsField = typeof(OperatorAccount).GetField(
            "_roleAssignments",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var backingAssignments = (ICollection<OperatorRoleAssignment>)assignmentsField.GetValue(materialized)!;

        await Assert.That(backingAssignments).IsEmpty();
        await Assert.That(materialized.RoleAssignments).IsEmpty();
    }

    [Test]
    public async Task AtLeastOneOwner_Helper_RequiresAnActiveOwner()
    {
        var activeOwner = OperatorAccount.CreateInitialOwner(
            OperatorId,
            "active-owner",
            CreatedAt);
        var disabledOwner = OperatorAccount.CreateInitialOwner(
            Guid.Parse("01980f0c-4300-7000-8000-000000000011"),
            "disabled-owner",
            CreatedAt);
        disabledOwner.Disable(CreatedAt.AddMinutes(1));
        var nonOwner = OperatorAccount.EnrollPending(
            Guid.Parse("01980f0c-4300-7000-8000-000000000012"),
            "auditor",
            CreatedAt);
        nonOwner.Activate([OperatorRole.Auditor], CreatedAt.AddMinutes(1));

        await Assert.That(OperatorAccounts.HasAtLeastOneOwner([activeOwner, disabledOwner, nonOwner]))
            .IsTrue();
        await Assert.That(OperatorAccounts.HasAtLeastOneOwner([disabledOwner, nonOwner]))
            .IsFalse();
    }

    [Test]
    public async Task RoleCatalog_ContainsOnlyTheApprovedOperatorRoles()
    {
        await Assert.That(Enum.GetNames<OperatorRole>()).IsEquivalentTo(
            [
                nameof(OperatorRole.Owner),
                nameof(OperatorRole.Administrator),
                nameof(OperatorRole.OperationsEngineer),
                nameof(OperatorRole.SupportEngineer),
                nameof(OperatorRole.Auditor)
            ]);
    }

    [Test]
    public async Task Initialization_CloseIsPermanentAndRecordsTheFirstOwner()
    {
        var initialization = ControlPlaneInitialization.CreateOpen(CreatedAt);

        initialization.Close(OperatorId, CreatedAt.AddMinutes(1));

        await Assert.That(initialization.Id).IsEqualTo(ControlPlaneInitialization.SingletonId);
        await Assert.That(initialization.IsClosed).IsTrue();
        await Assert.That(initialization.ClosedByOperatorAccountId).IsEqualTo(OperatorId);
        await Assert.That(initialization.ClosedAt).IsEqualTo(CreatedAt.AddMinutes(1));
        await Assert.That(initialization.Revision).IsEqualTo(2);
        await Assert.That(() => initialization.Close(OperatorId, CreatedAt.AddMinutes(2)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Initialization_RequiresUtcMonotonicClosureByVersionSevenOperator()
    {
        var initialization = ControlPlaneInitialization.CreateOpen(CreatedAt);

        await Assert.That(() => initialization.Close(Guid.NewGuid(), CreatedAt.AddMinutes(1)))
            .Throws<ArgumentException>();
        await Assert.That(() => initialization.Close(
                OperatorId,
                CreatedAt.AddMinutes(1).ToOffset(TimeSpan.FromHours(1))))
            .Throws<ArgumentException>();
        await Assert.That(() => initialization.Close(OperatorId, CreatedAt.AddMinutes(-1)))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(initialization.IsClosed).IsFalse();
        await Assert.That(initialization.Revision).IsEqualTo(1);
    }
}
