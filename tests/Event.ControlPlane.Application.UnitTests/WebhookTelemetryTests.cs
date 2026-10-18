// ABOUTME: Proves Svix publication telemetry uses bounded metric dimensions and trace-only business IDs.
// ABOUTME: Rejects payload, endpoint, token, and provider-reference leakage from instruments.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Event.ControlPlane.Application.Observability;
using Event.ControlPlane.Application.Webhooks;
using Event.ControlPlane.Domain.Webhooks;

namespace Event.ControlPlane.Application.UnitTests;

public sealed class WebhookTelemetryTests
{
    [Test]
    public async Task Metrics_UseOnlyBoundedDimensionsAndNeverBusinessIdentifiers()
    {
        var measurements = new List<(string Name, KeyValuePair<string, object?>[] Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == ControlPlaneTelemetry.MeterName
                    && instrument.Name.StartsWith("control_plane.webhooks.", StringComparison.Ordinal))
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
            measurements.Add((instrument.Name, tags.ToArray())));
        listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) =>
            measurements.Add((instrument.Name, tags.ToArray())));
        listener.Start();

        ControlPlaneTelemetry.RecordWebhookEnqueue("client_onboarding.accepted", duplicate: false);
        ControlPlaneTelemetry.RecordWebhookEnqueue("correlation-canary-high-cardinality", duplicate: false);
        ControlPlaneTelemetry.RecordWebhookPublish(SvixPublishOutcome.Created, TimeSpan.FromSeconds(1));
        ControlPlaneTelemetry.RecordWebhookReconcile(
            SvixReconciliationOutcome.Unavailable,
            TimeSpan.FromSeconds(2));
        ControlPlaneTelemetry.RecordWebhookTransition(
            OutboundWebhookPublicationStatus.Claimed,
            OutboundWebhookPublicationStatus.Ambiguous);
        ControlPlaneTelemetry.RecordWebhookDueAge(ambiguous: true, TimeSpan.FromMinutes(3));
        ControlPlaneTelemetry.RecordWebhookAmbiguityAge(TimeSpan.FromMinutes(4));
        ControlPlaneTelemetry.RecordWebhookDeadLetter();
        ControlPlaneTelemetry.RecordWebhookTerminalLatency(
            OutboundWebhookPublicationStatus.DeadLettered,
            TimeSpan.FromMinutes(5));
        ControlPlaneTelemetry.RecordWebhookPurge(changed: true);

        await Assert.That(measurements.Select(item => item.Name)).Contains(
            "control_plane.webhooks.deadletters");
        await Assert.That(measurements.Select(item => item.Name)).Contains(
            "control_plane.webhooks.ambiguity_age");
        await Assert.That(measurements.Select(item => item.Name)).Contains(
            "control_plane.webhooks.payload_purges");
        await Assert.That(measurements.SelectMany(item => item.Tags)
            .Where(tag => tag.Key == "event.type")
            .Select(tag => tag.Value?.ToString())).Contains("unknown");
        var allowedKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "event.type", "outcome", "from", "to", "queue", "status"
        };
        foreach (var (_, tags) in measurements)
        {
            foreach (var tag in tags)
            {
                await Assert.That(allowedKeys).Contains(tag.Key);
                string value = tag.Value?.ToString() ?? string.Empty;
                await Assert.That(value).DoesNotContain("019b1234");
                await Assert.That(value).DoesNotContain("correlation-canary");
                await Assert.That(value).DoesNotContain("https://");
                await Assert.That(value).DoesNotContain("token-canary");
                await Assert.That(value).DoesNotContain("payload-canary");
            }
        }
    }

    [Test]
    public async Task Activity_StoresIdentifiersOnlyAsTraceTagsAndExcludesSensitiveValues()
    {
        Activity? stopped = null;
        const string operationName = "todo18.webhook.activity.test";
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ControlPlaneTelemetry.ActivitySourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.OperationName == operationName)
                {
                    stopped = activity;
                }
            }
        };
        ActivitySource.AddActivityListener(listener);
        Guid eventId = Guid.Parse("019b1234-5700-7000-8000-000000000018");

        using (ControlPlaneTelemetry.StartWebhookActivity(
                   operationName,
                   "correlation-canary",
                   eventId,
                   "client_onboarding.accepted",
                   traceParent: null))
        {
        }

        await Assert.That(stopped).IsNotNull();
        await Assert.That(stopped!.GetTagItem("webhook.correlation_id"))
            .IsEqualTo("correlation-canary");
        await Assert.That(stopped.GetTagItem("webhook.event_id"))
            .IsEqualTo(eventId.ToString("D"));
        string exported = string.Join('|', stopped.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        await Assert.That(exported).DoesNotContain("payload-canary");
        await Assert.That(exported).DoesNotContain("https://provider.invalid");
        await Assert.That(exported).DoesNotContain("token-canary");
    }
}
