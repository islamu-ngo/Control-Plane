// ABOUTME: Keeps real-provider authorization assertions bound to one exact catalog operation.
// ABOUTME: Proves shared Cerbos resource/action pairs cannot make fixture selection ambiguous.

using ControlPlane.Application.Authorization;
using ControlPlane.Application.Features.OperatorAuthority;
using ControlPlane.Application.Features.Operators;

namespace ControlPlane.PlatformDependencies.IntegrationTests;

public sealed class AuthorizationCatalogSelectionTests
{
    [Test]
    public async Task SharedPolicyActionRequiresAnExplicitOperationDiscriminator()
    {
        ControlPlaneAuthorizationCatalogEntry currentOperator =
            RealCerbosAuthorizationAssertions.Entry<GetCurrentOperatorQuery>();
        ControlPlaneAuthorizationCatalogEntry authority =
            RealCerbosAuthorizationAssertions.Entry<GetOperatorAuthorityQuery>();

        await Assert.That(currentOperator.ResourceKind).IsEqualTo(authority.ResourceKind);
        await Assert.That(currentOperator.Action).IsEqualTo(authority.Action);
        await Assert.That(currentOperator.Operation).IsNotEqualTo(authority.Operation);
        await Assert.That(currentOperator.RequestType).IsEqualTo(typeof(GetCurrentOperatorQuery));
        await Assert.That(authority.RequestType).IsEqualTo(typeof(GetOperatorAuthorityQuery));
    }
}
