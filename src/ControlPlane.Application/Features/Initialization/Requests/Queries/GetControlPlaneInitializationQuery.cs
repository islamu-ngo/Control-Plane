// ABOUTME: Defines the MediatR query for the permanent Control Plane initialization state.
// ABOUTME: Delegates authenticated-human enforcement to the bootstrap application service.

using ControlPlane.Application.Authorization;
using MediatR;

namespace ControlPlane.Application.Features.Initialization;

public sealed record GetControlPlaneInitializationQuery : IRequest<bool>, IAuthorizedRequest;
