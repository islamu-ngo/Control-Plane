// ABOUTME: Defines the authorization classification assigned to each sensitive Control Plane operation.
// ABOUTME: Keeps the catalog's stable caller categories available as an independent application contract.

namespace ControlPlane.Application.Authorization;

public enum ControlPlaneAuthorizationClassification
{
    HumanOperator,
    OperatorEnrollment,
    OwnerOperator,
    PartnerMachine,
    RegistrationChallenge,
    BootstrapHuman,
    Unrestricted
}
