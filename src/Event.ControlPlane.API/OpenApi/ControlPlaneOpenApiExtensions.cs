// ABOUTME: Defines the private API's native OpenAPI document and development-only Swagger UI.
// ABOUTME: Adds normalized bearer security metadata without exposing provider or credential details.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Event.ControlPlane.API.Authentication;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Initialization;
using Event.ControlPlane.API.ManagedInstances;
using Microsoft.OpenApi;

namespace Event.ControlPlane.API.OpenApi;

public static class ControlPlaneOpenApiExtensions
{
    private const string BearerScheme = "humanBearer";
    private const string PartnerMachineBearerScheme = "partnerMachineBearer";
    private const string RegistrationChallengeScheme = "registrationChallenge";
    private static readonly HashSet<string> NullableEnumSchemaNames = typeof(ControlPlaneOpenApiExtensions)
        .Assembly.GetTypes()
        .SelectMany(type => type.GetProperties())
        .Select(property => Nullable.GetUnderlyingType(property.PropertyType))
        .Where(type => type?.IsEnum == true)
        .Select(type => type!.Name)
        .ToHashSet(StringComparer.Ordinal);

    public static IServiceCollection AddControlPlaneOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            options.ShouldInclude = description =>
                description.GroupName is null || description.GroupName == "v0.1";
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "Event Control Plane API";
                document.Info.Version = "v1";
                document.Info.Description = "Private API for operating managed ISLAMU Event deployments. "
                    + "Control-Plane-to-Event management uses the outbound X-Control-Plane-Key directional credential; "
                    + "Coolify API tokens are outbound protected connector credentials and are never inbound API authentication.";
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??=
                    new Dictionary<string, IOpenApiSecurityScheme>(StringComparer.Ordinal);
                document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Keycloak access token for a scoped human operator."
                };
                document.Components.SecuritySchemes[PartnerMachineBearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Keycloak client-credentials token for one bound partner account."
                };
                document.Components.SecuritySchemes[RegistrationChallengeScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = ManagedInstanceRegistrationHeaders.Challenge,
                    Description = "One-time managed Event registration challenge."
                };
                if (document.Components.Schemas is { } schemas)
                {
                    foreach ((string name, IOpenApiSchema schema) in schemas)
                    {
                        if (NullableEnumSchemaNames.Contains(name)
                            && schema.Enum is { } enumValues
                            && enumValues.All(value => value is not null))
                        {
                            enumValues.Add(null!);
                        }
                    }
                }

                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (operation.RequestBody is OpenApiRequestBody { Content: { } requestContent } requestBody
                    && requestContent.TryGetValue("application/json", out var jsonContent))
                {
                    requestBody.Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
                    {
                        ["application/json"] = jsonContent
                    };
                }

                if (string.Equals(
                        operation.OperationId,
                        "ExportOperationalEvidence",
                        StringComparison.Ordinal)
                    && operation.Responses?.TryGetValue("200", out var successResponse) == true
                    && successResponse is OpenApiResponse concreteSuccessResponse)
                {
                    concreteSuccessResponse.Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
                    {
                        ["application/x-ndjson"] = new()
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary"
                            }
                        }
                    };
                    concreteSuccessResponse.Headers = new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal)
                    {
                        ["X-Evidence-Record-Count"] = CountHeader("Records written to this response."),
                        ["X-Evidence-Byte-Count"] = CountHeader("NDJSON body bytes written to this response."),
                        ["X-Evidence-Truncated"] = new OpenApiHeader
                        {
                            Description = "True when the count or byte ceiling omitted matching records.",
                            Schema = new OpenApiSchema { Type = JsonSchemaType.Boolean }
                        },
                        ["X-Evidence-Max-Records"] = CountHeader("Hard export record ceiling."),
                        ["X-Evidence-Max-Bytes"] = CountHeader("Hard export byte ceiling.")
                    };
                }

                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                bool rateLimited = metadata.OfType<EnableRateLimitingAttribute>().Any();
                if (rateLimited)
                {
                    AddProblemResponse(operation, context.Document!, "429", "Too Many Requests");
                }

                if (rateLimited || metadata.OfType<RequestTimeoutAttribute>().Any())
                {
                    AddProblemResponse(operation, context.Document!, "504", "Gateway Timeout");
                }

                if (metadata.OfType<RegistrationChallengeAuthenticationMetadata>().Any())
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(RegistrationChallengeScheme, context.Document)] = []
                    });
                    return Task.CompletedTask;
                }

                if (metadata.OfType<IAllowAnonymous>().Any()
                    || !metadata.OfType<IAuthorizeData>().Any())
                {
                    return Task.CompletedTask;
                }

                AddProblemResponse(operation, context.Document!, "503", "Authorization Service Unavailable");
                operation.Security ??= [];
                var policy = metadata.OfType<IAuthorizeData>()
                    .Select(value => value.Policy)
                    .FirstOrDefault(ControlPlaneJwtAuthenticationExtensions.IsPartnerMachinePolicy);
                var scheme = policy is null ? BearerScheme : PartnerMachineBearerScheme;
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(scheme, context.Document)] = []
                });
                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonTypeInfo.Type == typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))
                {
                    schema.AdditionalPropertiesAllowed = true;
                    return Task.CompletedTask;
                }

                var properties = context.JsonTypeInfo.Type switch
                {
                    Type type when type == typeof(CreateCoolifyConnectionRequest)
                        || type == typeof(RotateCoolifyCredentialRequest) => new[] { "credential" },
                    Type type when type == typeof(IssueBootstrapProofRequest) => new[] { "deploymentSecret" },
                    Type type when type == typeof(ClaimFirstOwnerRequest) => new[] { "proof" },
                    Type type when type == typeof(RotateBootstrapSecretRequest) =>
                        ["currentSecret", "replacementSecret"],
                    _ => []
                };
                foreach (var propertyName in properties)
                {
                    if (schema.Properties?.TryGetValue(propertyName, out var propertySchema) == true
                        && propertySchema is OpenApiSchema property)
                    {
                        property.WriteOnly = true;
                        property.Format = "password";
                        property.MinLength = propertyName == "proof" ? 64 : 1;
                        property.MaxLength = propertyName == "proof" ? 64 : 512;
                    }
                }

                return Task.CompletedTask;
            });
        });
        return services;
    }

    private static OpenApiHeader CountHeader(string description) =>
        new()
        {
            Description = description,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Format = "int32"
            }
        };

    private static void AddProblemResponse(
        OpenApiOperation operation,
        OpenApiDocument document,
        string status,
        string description)
    {
        operation.Responses ??= new OpenApiResponses();
        if (operation.Responses.ContainsKey(status))
        {
            return;
        }

        operation.Responses[status] = new OpenApiResponse
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
            {
                ["application/problem+json"] = new()
                {
                    Schema = new OpenApiSchemaReference("ProblemDetails", document)
                }
            }
        };
    }

    public static WebApplication MapControlPlaneOpenApi(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return app;
        }

        app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
        app.UseSwaggerUI(options =>
        {
            options.RoutePrefix = "swagger";
            options.DocumentTitle = "Event Control Plane API";
            options.SwaggerEndpoint("/openapi/v1.json", "Event Control Plane API v1");
            options.EnableTryItOutByDefault();
        });
        return app;
    }
}

public sealed record RegistrationChallengeAuthenticationMetadata;
