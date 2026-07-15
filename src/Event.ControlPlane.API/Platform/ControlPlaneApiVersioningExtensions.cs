// ABOUTME: Configures the Control Plane's initial API version without changing canonical route paths.
// ABOUTME: Accepts media-type, query-string, and header versions while excluding URL segments.

using Asp.Versioning;
using Asp.Versioning.ApiExplorer;

namespace Event.ControlPlane.API.Platform;

public static class ControlPlaneApiVersioningExtensions
{
    public static IServiceCollection AddControlPlaneApiVersioning(this IServiceCollection services)
    {
        var mediaTypeReader = new MediaTypeApiVersionReaderBuilder()
            .Parameter("v")
            .Include("application/json")
            .Include("application/hal+json")
            .Build();

        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(0, 1);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
            options.ApiVersionReader = ApiVersionReader.Combine(
                mediaTypeReader,
                new QueryStringApiVersionReader("api-version"),
                new HeaderApiVersionReader("X-Api-Version"));
        })
        .AddMvc()
        .AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = false;
        });

        return services;
    }
}
