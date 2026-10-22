// ABOUTME: Guards the Task 13 customer MVC conversion and its frozen HTTP metadata inventory.
// ABOUTME: Proves the retired endpoint modules are replaced by thin, policy-bound controllers.

using System.Reflection;
using Asp.Versioning;
using Event.ControlPlane.API.Infrastructure;
using Event.ControlPlane.API.Platform;
using Event.ControlPlane.API.Results;
using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Features.Customers;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class Task13CustomerMvcConversionTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly ActionContract[] ExpectedActions =
    [
        new("CustomerController", "List", "GET", "", "ListCustomerAccounts", "Lists customer accounts owned by the active partner", "control-plane-read", null, [200, 400, 401, 403, 404]),
        new("CustomerController", "Create", "POST", "", "CreateCustomerAccount", "Creates a customer account for the active partner", "control-plane-write", "create", [201, 400, 401, 403, 404]),
        new("CustomerController", "Update", "PUT", "{customerAccountId:guid}", "UpdateCustomerAccount", "Updates bounded customer attribution metadata", "control-plane-write", "update", [200, 400, 401, 403, 404, 409]),
        new("CustomerController", "Archive", "POST", "{customerAccountId:guid}/archive", "ArchiveCustomerAccount", "Archives a customer without deleting retained evidence", "control-plane-write", "archive", [200, 400, 401, 403, 404, 409]),
        new("CustomerController", "Restore", "POST", "{customerAccountId:guid}/restore", "RestoreCustomerAccount", "Restores an archived customer after capacity revalidation", "control-plane-write", "restore", [200, 400, 401, 403, 404, 409]),
        new("CustomerController", "Get", "GET", "{customerAccountId:guid}", "GetCustomerAccount", "Gets a customer account owned by the active partner", "control-plane-read", null, [200, 401, 403, 404]),
        new("CustomerController", "GetSummary", "GET", "{customerAccountId:guid}/summary", "GetCustomerOperationsSummary", "Gets bounded customer-attributed fleet operations and evidence", "control-plane-read", null, [200, 400, 401, 403, 404]),
        new("CustomerProvisioningProfileController", "Create", "POST", "", "CreateCustomerProvisioningProfile", "Creates the first immutable customer provisioning profile revision", "control-plane-write", "create", [201, 400, 401, 403, 404, 409, 429]),
        new("CustomerProvisioningProfileController", "List", "GET", "", "ListCustomerProvisioningProfiles", "Lists immutable provisioning profile revisions for one owned customer", "control-plane-read", null, [200, 401, 403, 404, 429]),
        new("CustomerProvisioningProfileController", "Get", "GET", "{revision:long}", "GetCustomerProvisioningProfile", "Gets one immutable customer provisioning profile revision", "control-plane-read", null, [200, 401, 403, 404, 429]),
        new("CustomerProvisioningProfileController", "Clone", "POST", "{sourceRevision:long}/clone", "CloneCustomerProvisioningProfile", "Creates a new immutable revision from an exact source hash", "control-plane-write", "clone", [201, 400, 401, 403, 404, 409, 429]),
        new("CustomerProvisioningProfileController", "Approve", "POST", "{revision:long}/approve", "ApproveCustomerProvisioningProfile", "Approves the exact hash of an immutable customer profile revision", "control-plane-write", "approve", [200, 400, 401, 403, 404, 409, 429])
    ];

    [Test]
    public async Task OwnedEndpointModules_AreReplacedByFocusedCustomerMvcFiles()
    {
        string customers = Path.Combine(
            RepositoryRoot,
            "src/Event.ControlPlane.API/Customers");

        await Assert.That(File.Exists(Path.Combine(customers, "CustomerEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(
            customers,
            "CustomerProvisioningProfileEndpointExtensions.cs"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(customers, "CustomerController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            customers,
            "CustomerProvisioningProfileController.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(customers, "CustomerRequests.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(customers, "CustomerResources.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            customers,
            "CustomerProvisioningProfileRequests.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(
            customers,
            "CustomerProvisioningProfileResources.cs"))).IsTrue();
    }

    [Test]
    public async Task CustomerControllerActions_PreserveFrozenRoutePolicyAndTransportMetadata()
    {
        Assembly api = typeof(ControlPlaneMutationRelationMetadata).Assembly;
        foreach (IGrouping<string, ActionContract> controllerActions in ExpectedActions.GroupBy(
                     action => action.Controller,
                     StringComparer.Ordinal))
        {
            Type controller = api.GetType($"Event.ControlPlane.API.Customers.{controllerActions.Key}")!;
            await Assert.That(controller).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<ApiControllerAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<ApiVersionNeutralAttribute>()).IsNotNull();
            await Assert.That(controller.GetCustomAttribute<AuthorizeAttribute>()?.Policy)
                .IsEqualTo("control-plane-human-operator");

            string expectedRoute = controllerActions.Key == "CustomerController"
                ? "api/customers"
                : "api/customers/{customerAccountId:guid}/provisioning-profiles";
            await Assert.That(controller.GetCustomAttribute<RouteAttribute>()?.Template)
                .IsEqualTo(expectedRoute);
            await Assert.That(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .Count(method => method.GetCustomAttributes<HttpMethodAttribute>().Any()))
                .IsEqualTo(controllerActions.Count());

            foreach (ActionContract expected in controllerActions)
            {
                MethodInfo action = controller.GetMethod(expected.Action)!;
                await Assert.That(action).IsNotNull();
                HttpMethodAttribute http = action.GetCustomAttributes<HttpMethodAttribute>().Single();
                await Assert.That(http.HttpMethods.Single()).IsEqualTo(expected.Method);
                await Assert.That(http.Template).IsEqualTo(expected.Template);
                await Assert.That(http.Name).IsEqualTo(expected.Name);
                await Assert.That(action.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName)
                    .IsEqualTo(expected.RatePolicy);
                await Assert.That(action.GetCustomAttribute<RequestTimeoutAttribute>()?.PolicyName)
                    .IsEqualTo(expected.Method == HttpMethods.Get
                        ? ControlPlaneApiPlatformExtensions.LookupTimeoutPolicy
                        : ControlPlaneApiPlatformExtensions.MutationTimeoutPolicy);
                await Assert.That(action.GetCustomAttribute<EndpointSummaryAttribute>()?.Summary)
                    .IsEqualTo(expected.Summary);
                await Assert.That(action.GetCustomAttribute<EndpointDescriptionAttribute>()?.Description)
                    .IsEmpty();
                await Assert.That(action.GetCustomAttributes<ProducesResponseTypeAttribute>()
                        .Select(ResponseContract)
                        .Order(StringComparer.Ordinal))
                    .IsEquivalentTo(ResponseContracts(expected.ResponseStatuses));

                ControlPlaneMutationRelationMetadata? mutation =
                    action.GetCustomAttribute<ControlPlaneMutationRelationMetadata>();
                await Assert.That(mutation?.Relation).IsEqualTo(expected.MutationRelation);
                await Assert.That(mutation?.Method).IsEqualTo(
                    expected.MutationRelation is null ? null : expected.Method);
            }
        }

        Type customerController = api.GetType(
            "Event.ControlPlane.API.Customers.CustomerController")!;
        var requiredIdempotencyHeaders = customerController
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(action => action.GetParameters()
                .Where(parameter => parameter.GetCustomAttribute<FromHeaderAttribute>()?.Name
                    == "Idempotency-Key")
                .Select(parameter => new
                {
                    OperationId = action.GetCustomAttribute<HttpMethodAttribute>()?.Name
                        ?? throw new InvalidOperationException(
                            $"{action.Name} does not declare an operation identifier."),
                    Required = parameter.GetCustomAttribute<BindRequiredAttribute>() is not null
                }))
            .ToArray();
        await Assert.That(requiredIdempotencyHeaders.Select(header => header.OperationId))
            .IsEquivalentTo(new[]
            {
                "CreateCustomerAccount",
                "UpdateCustomerAccount",
                "ArchiveCustomerAccount",
                "RestoreCustomerAccount"
            });
        await Assert.That(requiredIdempotencyHeaders.All(header => header.Required)).IsTrue();
    }

    [Test]
    [Arguments("customer_revision_mismatch")]
    [Arguments("idempotency_key_conflict")]
    [Category("CustomerMutationIdempotency")]
    public async Task InvalidLifecycleAndProfileRevisionInputs_RemainValidationFailuresAndConflictsStay409(
        string conflictCode)
    {
        var customerId = Guid.Parse("01980f0c-4300-7000-8000-000000000010");
        IValidator<ArchiveCustomerAccountCommand> lifecycle = CreateValidator<ArchiveCustomerAccountCommand>(
            "ArchiveCustomerAccountCommandValidator");
        IValidator<GetCustomerProvisioningProfileQuery> profile =
            CreateValidator<GetCustomerProvisioningProfileQuery>(
                "GetCustomerProvisioningProfileQueryValidator");

        var invalidLifecycle = await lifecycle.ValidateAsync(
            new ArchiveCustomerAccountCommand(customerId, 0, "task-13-probe"));
        var invalidProfileRevision = await profile.ValidateAsync(
            new GetCustomerProvisioningProfileQuery(customerId, 0));

        await Assert.That(invalidLifecycle.IsValid).IsFalse();
        await Assert.That(invalidLifecycle.Errors.Select(error => error.PropertyName))
            .Contains(nameof(ArchiveCustomerAccountCommand.ExpectedRevision));
        await Assert.That(invalidProfileRevision.IsValid).IsFalse();
        await Assert.That(invalidProfileRevision.Errors.Select(error => error.PropertyName))
            .Contains(nameof(GetCustomerProvisioningProfileQuery.Revision));

        CommandResult<CustomerAccountView> conflict = CommandResult<CustomerAccountView>.Failed(
            new ApplicationError(
                conflictCode,
                ApplicationErrorCategory.Conflict,
                "The customer changed; reload before retrying."));
        var mapped = (ControlPlaneHttpActionResult)conflict.ToActionResult(_ => TypedResults.Ok());
        var problem = (MvcProblemDetails)((IValueHttpResult)mapped.Result).Value!;

        await Assert.That(problem.Status).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(problem.Type)
            .IsEqualTo($"urn:event-control-plane:problem:{conflictCode}");
        await Assert.That(problem.Extensions["code"]).IsEqualTo(conflictCode);
    }

    private static IValidator<TRequest> CreateValidator<TRequest>(string typeName)
    {
        Type validatorType = typeof(TRequest).Assembly.GetType(
            $"Event.ControlPlane.Application.Features.Customers.{typeName}")
            ?? throw new InvalidOperationException($"Could not locate {typeName}.");
        return (IValidator<TRequest>)(Activator.CreateInstance(validatorType, nonPublic: true)
            ?? throw new InvalidOperationException($"Could not create {typeName}."));
    }

    private static string[] ResponseContracts(IEnumerable<int> statusCodes) =>
        statusCodes.Select(statusCode => statusCode is >= 200 and < 300
                ? $"{statusCode}:application/json"
                : $"{statusCode}:application/problem+json")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string ResponseContract(ProducesResponseTypeAttribute metadata)
    {
        var contentTypes = new MediaTypeCollection();
        ((IApiResponseMetadataProvider)metadata).SetContentTypes(contentTypes);
        return $"{metadata.StatusCode}:{string.Join(',', contentTypes.Order(StringComparer.Ordinal))}";
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Event.ControlPlane.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate Event.ControlPlane.slnx.");
    }

    private sealed record ActionContract(
        string Controller,
        string Action,
        string Method,
        string Template,
        string Name,
        string Summary,
        string RatePolicy,
        string? MutationRelation,
        IReadOnlyList<int> ResponseStatuses);
}
