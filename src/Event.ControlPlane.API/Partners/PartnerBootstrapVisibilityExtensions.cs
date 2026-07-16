// ABOUTME: Removes the Development-only partner bootstrap action from production MVC discovery.
// ABOUTME: Retains the action during Development and deterministic OpenAPI generation.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Event.ControlPlane.API.Partners;

public static class PartnerBootstrapVisibilityExtensions
{
    public static IServiceCollection AddPartnerBootstrapVisibility(
        this IServiceCollection services,
        bool enabled)
    {
        services.Configure<MvcOptions>(options =>
            options.Conventions.Add(new PartnerBootstrapVisibilityConvention(enabled)));
        return services;
    }

    private sealed class PartnerBootstrapVisibilityConvention(bool enabled) : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            if (enabled)
            {
                return;
            }

            ControllerModel? controller = application.Controllers.SingleOrDefault(candidate =>
                candidate.ControllerType.AsType() == typeof(PartnerController));
            if (controller is null)
            {
                return;
            }

            ActionModel bootstrap = controller.Actions.SingleOrDefault(action =>
                    action.ActionMethod.Name == nameof(PartnerController.Bootstrap))
                ?? throw new InvalidOperationException("The Partner bootstrap MVC action is missing.");
            controller.Actions.Remove(bootstrap);
        }
    }
}
