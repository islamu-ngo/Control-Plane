// ABOUTME: Defines low-cardinality traces and metrics for shipped Control Plane workflows.
// ABOUTME: Restricts dimensions to bounded operation types, states, outcomes, providers, and queues.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Webhooks;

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
    private static readonly Counter<long> WebhookEnqueues = Metrics.CreateCounter<long>(
        "control_plane.webhooks.enqueues",
        description: "Durable webhook publication enqueue outcomes.");
    private static readonly Counter<long> WebhookPublishes = Metrics.CreateCounter<long>(
        "control_plane.webhooks.publishes",
        description: "Svix publication outcomes.");
    private static readonly Histogram<double> WebhookPublishDuration = Metrics.CreateHistogram<double>(
        "control_plane.webhooks.publish_duration",
        unit: "ms",
        description: "Svix publication duration.");
    private static readonly Counter<long> WebhookReconciliations = Metrics.CreateCounter<long>(
        "control_plane.webhooks.reconciliations",
        description: "Svix lookup reconciliation outcomes.");
    private static readonly Histogram<double> WebhookReconcileDuration = Metrics.CreateHistogram<double>(
        "control_plane.webhooks.reconcile_duration",
        unit: "ms",
        description: "Svix lookup reconciliation duration.");
    private static readonly Counter<long> WebhookTransitions = Metrics.CreateCounter<long>(
        "control_plane.webhooks.transitions",
        description: "Durable webhook publication state transitions.");
    private static readonly Histogram<double> WebhookDueAge = Metrics.CreateHistogram<double>(
        "control_plane.webhooks.due_age",
        unit: "ms",
        description: "Age of due webhook publication work.");
    private static readonly Histogram<double> WebhookAmbiguityAge = Metrics.CreateHistogram<double>(
        "control_plane.webhooks.ambiguity_age",
        unit: "ms",
        description: "Age of ambiguous Svix acceptance evidence.");
    private static readonly Counter<long> WebhookDeadLetters = Metrics.CreateCounter<long>(
        "control_plane.webhooks.deadletters",
        description: "Webhook publications entering dead-letter state.");
    private static readonly Histogram<double> WebhookTerminalLatency = Metrics.CreateHistogram<double>(
        "control_plane.webhooks.terminal_latency",
        unit: "ms",
        description: "Webhook publication time to a terminal state.");
    private static readonly Counter<long> WebhookPayloadPurges = Metrics.CreateCounter<long>(
        "control_plane.webhooks.payload_purges",
        description: "Terminal webhook payload purge outcomes.");

    public static Activity? StartActivity(string name) =>
        Activities.StartActivity(name, ActivityKind.Internal);

    public static Activity? StartWebhookActivity(
        string name,
        string correlationId,
        Guid eventId,
        string eventType,
        string? traceParent = null)
    {
        Activity? activity = ActivityContext.TryParse(traceParent, null, true, out var parent)
            ? Activities.StartActivity(name, ActivityKind.Internal, parent)
            : Activities.StartActivity(name, ActivityKind.Internal);
        activity?.SetTag("webhook.correlation_id", correlationId);
        activity?.SetTag("webhook.event_id", eventId.ToString("D"));
        activity?.SetTag("webhook.event_type", KnownEventType(eventType));
        return activity;
    }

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

    public static void RecordWebhookEnqueue(string eventType, bool duplicate) =>
        WebhookEnqueues.Add(
            1,
            new TagList
            {
                { "event.type", KnownEventType(eventType) },
                { "outcome", duplicate ? "duplicate" : "created" }
            });

    public static void RecordWebhookPublish(SvixPublishOutcome outcome, TimeSpan elapsed)
    {
        var tags = new TagList { { "outcome", EnumTag(outcome) } };
        WebhookPublishes.Add(1, tags);
        WebhookPublishDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordWebhookPublishFailure(TimeSpan elapsed)
    {
        var tags = new TagList { { "outcome", "failed" } };
        WebhookPublishes.Add(1, tags);
        WebhookPublishDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordWebhookReconcile(
        SvixReconciliationOutcome outcome,
        TimeSpan elapsed)
    {
        var tags = new TagList { { "outcome", EnumTag(outcome) } };
        WebhookReconciliations.Add(1, tags);
        WebhookReconcileDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordWebhookReconcileFailure(TimeSpan elapsed)
    {
        var tags = new TagList { { "outcome", "failed" } };
        WebhookReconciliations.Add(1, tags);
        WebhookReconcileDuration.Record(elapsed.TotalMilliseconds, tags);
    }

    public static void RecordWebhookTransition(
        OutboundWebhookPublicationStatus from,
        OutboundWebhookPublicationStatus to) =>
        WebhookTransitions.Add(
            1,
            new TagList
            {
                { "from", EnumTag(from) },
                { "to", EnumTag(to) }
            });

    public static void RecordWebhookDueAge(bool ambiguous, TimeSpan age) =>
        WebhookDueAge.Record(
            NonNegativeMilliseconds(age),
            new TagList { { "queue", ambiguous ? "ambiguous" : "ordinary" } });

    public static void RecordWebhookAmbiguityAge(TimeSpan age) =>
        WebhookAmbiguityAge.Record(NonNegativeMilliseconds(age));

    public static void RecordWebhookDeadLetter() => WebhookDeadLetters.Add(1);

    public static void RecordWebhookTerminalLatency(
        OutboundWebhookPublicationStatus status,
        TimeSpan elapsed) =>
        WebhookTerminalLatency.Record(
            NonNegativeMilliseconds(elapsed),
            new TagList { { "status", EnumTag(status) } });

    public static void RecordWebhookPurge(bool changed) =>
        WebhookPayloadPurges.Add(
            1,
            new TagList { { "outcome", changed ? "purged" : "unchanged" } });

    private static string KnownEventType(string eventType) =>
        ControlPlaneWebhookEventCatalog.IsKnownEventType(eventType) ? eventType : "unknown";

    private static string EnumTag<T>(T value) where T : struct, Enum =>
        value.ToString().ToLowerInvariant();

    private static double NonNegativeMilliseconds(TimeSpan elapsed) =>
        Math.Max(0, elapsed.TotalMilliseconds);
}
