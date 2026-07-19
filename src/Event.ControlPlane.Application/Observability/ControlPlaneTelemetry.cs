// ABOUTME: Defines low-cardinality traces and metrics for shipped Control Plane workflows.
// ABOUTME: Restricts dimensions to bounded operation types, states, outcomes, providers, and queues.

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Event.ControlPlane.Application.Observability;

public static class ControlPlaneTelemetry
{
    public const string ActivitySourceName = "Event.ControlPlane";
    public const string MeterName = "Event.ControlPlane";

    private static readonly ActivitySource Activities = new(ActivitySourceName);
    private static readonly Meter Metrics = new(MeterName);
    private static readonly Counter<long> CqrsRequests = Metrics.CreateCounter<long>(
        "control_plane.cqrs.requests",
        description: "Completed CQRS requests.");
    private static readonly Histogram<double> CqrsDuration = Metrics.CreateHistogram<double>(
        "control_plane.cqrs.duration",
        unit: "ms",
        description: "CQRS request duration.");
    private static readonly Counter<long> OperationExecutions = Metrics.CreateCounter<long>(
        "control_plane.operations.executions",
        description: "Durable operation processing outcomes.");
    private static readonly Counter<long> Registrations = Metrics.CreateCounter<long>(
        "control_plane.registrations",
        description: "Managed Event registration transitions.");
    private static readonly Counter<long> ProviderRequests = Metrics.CreateCounter<long>(
        "control_plane.provider.requests",
        description: "Bounded provider transport outcomes.");
    private static readonly Histogram<double> ProviderDuration = Metrics.CreateHistogram<double>(
        "control_plane.provider.duration",
        unit: "ms",
        description: "Bounded provider request duration.");
    private static readonly Counter<long> Reconciliations = Metrics.CreateCounter<long>(
        "control_plane.reconciliations",
        description: "Managed state reconciliation outcomes.");
    private static readonly Histogram<long> Backlog = Metrics.CreateHistogram<long>(
        "control_plane.worker.backlog",
        unit: "items",
        description: "Bounded durable worker backlog observations.");
    private static readonly Counter<long> IncidentTransitions = Metrics.CreateCounter<long>(
        "control_plane.incidents.transitions",
        description: "Operational incident transitions.");
    private static readonly Counter<long> CredentialFileIntents = Metrics.CreateCounter<long>(
        "control_plane.credential_file_intents",
        description: "Protected credential file reconciliation outcomes.");

    public static Activity? StartActivity(string name) =>
        Activities.StartActivity(name, ActivityKind.Internal);

    public static void RecordCqrs(
        string requestType,
        string outcome,
        TimeSpan elapsed)
    {
        var tags = new TagList
        {
            { "request.type", requestType },
            { "outcome", outcome }
        };
        CqrsRequests.Add(1, tags);
        CqrsDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordOperation(string kind, string step, string outcome) =>
        OperationExecutions.Add(
            1,
            new TagList
            {
                { "operation.kind", kind },
                { "operation.step", step },
                { "outcome", outcome }
            });

    public static void RecordRegistration(string stage, string outcome) =>
        Registrations.Add(
            1,
            new TagList
            {
                { "registration.stage", stage },
                { "outcome", outcome }
            });

    public static void RecordProvider(
        string provider,
        string method,
        string outcome,
        TimeSpan elapsed)
    {
        var tags = new TagList
        {
            { "provider", provider },
            { "http.method", method },
            { "outcome", outcome }
        };
        ProviderRequests.Add(1, tags);
        ProviderDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordReconciliation(string kind, string outcome) =>
        Reconciliations.Add(
            1,
            new TagList
            {
                { "reconciliation.kind", kind },
                { "outcome", outcome }
            });

    public static void RecordBacklog(string queue, int count) =>
        Backlog.Record(
            count,
            new TagList { { "queue", queue } });

    public static void RecordIncident(string transition, string code) =>
        IncidentTransitions.Add(
            1,
            new TagList
            {
                { "incident.transition", transition },
                { "incident.code", code }
            });

    public static void RecordCredentialFileIntent(string kind, string outcome) =>
        CredentialFileIntents.Add(
            1,
            new TagList
            {
                { "credential.kind", kind },
                { "outcome", outcome }
            });
}
