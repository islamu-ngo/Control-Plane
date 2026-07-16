// ABOUTME: Defines the MediatR query for the permanent Control Plane initialization state.
// ABOUTME: Delegates authenticated-human enforcement to the bootstrap application service.

using Event.ControlPlane.Application.Authorization;
using MediatR;

namespace Event.ControlPlane.Application.Features.Initialization;

public sealed record GetControlPlaneInitializationQuery : IRequest<bool>, IAuthorizedRequest;
