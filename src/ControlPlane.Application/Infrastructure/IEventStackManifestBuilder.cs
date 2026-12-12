// ABOUTME: Defines the Application port for rendering an Event stack deployment manifest.
// ABOUTME: Accepts domain deployment intent while hiding provider-specific rendering details.

using ControlPlane.Application.Common;
using ControlPlane.Domain.Deployments;

namespace ControlPlane.Application.Infrastructure;

public interface IEventStackManifestBuilder
{
    Task<CommandResult<EventStackManifest>> BuildAsync(
        EventDeploymentSpecification specification,
        string resourcePrefix,
        CancellationToken cancellationToken);
}
