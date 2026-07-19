// ABOUTME: Verifies the Application-owned transaction race preserves the established API conflict contract.
// ABOUTME: Keeps typed persistence boundaries from falling through to an unexpected-error response.

using Event.ControlPlane.API.ProblemDetails;
using Event.ControlPlane.Application.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Event.ControlPlane.API.IntegrationTests;

public sealed class UnitOfWorkConcurrencyProblemTests
{
    [Test]
    public async Task ApplicationConcurrencyRace_MapsToEstablishedConflictProblem()
    {
        var problemDetails = new CapturingProblemDetailsService();
        var handler = new RequestTransportExceptionHandler(
            problemDetails,
            NullLogger<RequestTransportExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/test-resource";

        var handled = await handler.TryHandleAsync(
            context,
            new UnitOfWorkConcurrencyException(new DbUpdateConcurrencyException("lost update")),
            CancellationToken.None);

        await Assert.That(handled).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(problemDetails.Value).IsNotNull();
        await Assert.That(problemDetails.Value!.Status).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(problemDetails.Value.Type).IsEqualTo(
            "urn:event-control-plane:problem:concurrency_conflict");
        await Assert.That(problemDetails.Value.Extensions["code"]).IsEqualTo("concurrency_conflict");
        await Assert.That(problemDetails.Value.Instance).IsEqualTo("/api/test-resource");
    }

    [Test]
    public async Task CommitAcknowledgementLoss_MapsToNonReplayableStableProblem()
    {
        var problemDetails = new CapturingProblemDetailsService();
        var handler = new RequestTransportExceptionHandler(
            problemDetails,
            NullLogger<RequestTransportExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/test-resource";

        var handled = await handler.TryHandleAsync(
            context,
            new TransactionCommitUnknownException(new IOException("provider-canary")),
            CancellationToken.None);

        await Assert.That(handled).IsTrue();
        await Assert.That(context.Response.StatusCode)
            .IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(problemDetails.Value).IsNotNull();
        await Assert.That(problemDetails.Value!.Type).IsEqualTo(
            "urn:event-control-plane:problem:transaction_commit_unknown");
        await Assert.That(problemDetails.Value.Extensions["code"])
            .IsEqualTo("transaction_commit_unknown");
        await Assert.That(problemDetails.Value.Detail).DoesNotContain("provider-canary");
    }

    private sealed class CapturingProblemDetailsService : IProblemDetailsService
    {
        public MvcProblemDetails? Value { get; private set; }

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            Value = context.ProblemDetails;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context)
        {
            Value = context.ProblemDetails;
            return ValueTask.FromResult(true);
        }
    }
}
