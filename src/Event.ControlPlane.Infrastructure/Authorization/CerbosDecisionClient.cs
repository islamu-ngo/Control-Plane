// ABOUTME: Implements the sole runtime Cerbos decision client through the official gRPC SDK.
// ABOUTME: Maps private checks in bounded batches and converts provider failures to unavailable outcomes.

using Cerbos.Sdk;
using Cerbos.Sdk.Builder;
using Cerbos.Sdk.Response;
using Event.ControlPlane.Application.Authorization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SdkAttributeValue = Cerbos.Sdk.Builder.AttributeValue;
using SdkCheckResourcesRequest = Cerbos.Sdk.Builder.CheckResourcesRequest;
using SdkPrincipal = Cerbos.Sdk.Builder.Principal;
using SdkResourceEntry = Cerbos.Sdk.Builder.ResourceEntry;

namespace Event.ControlPlane.Infrastructure.Authorization;

public sealed class CerbosDecisionClient : ICerbosDecisionClient
{
    private readonly CerbosOptions _options;
    private readonly Func<CerbosBatchCheck, CancellationToken, Task<IReadOnlyDictionary<string, bool>>> _sendAsync;
    private readonly ILogger<CerbosDecisionClient>? _logger;

    public CerbosDecisionClient(
        IOptions<CerbosOptions> options,
        ILogger<CerbosDecisionClient> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ICerbosClient client = BuildClient(_options.Endpoint);
        _sendAsync = async (check, cancellationToken) =>
        {
            CheckResourcesResponse response = await client
                .CheckResourcesAsync(BuildRequest(check, _options.PolicyBundleVersion))
                .WaitAsync(cancellationToken);
            return Evaluate(check, response);
        };
    }

    internal CerbosDecisionClient(
        CerbosOptions options,
        Func<CerbosBatchCheck, CancellationToken, Task<IReadOnlyDictionary<string, bool>>> sendAsync)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _sendAsync = sendAsync ?? throw new ArgumentNullException(nameof(sendAsync));
    }

    public async Task<CerbosDecisionResult> CheckAsync(
        CerbosCheck check,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        const string correlationId = "single";
        CerbosBatchDecisionResult result = await CheckBatchAsync(
            new CerbosBatchCheck(
                check.Principal,
                [new CerbosBatchCheckItem(correlationId, check.Resource, check.Action)]),
            cancellationToken);
        return new CerbosDecisionResult(result.Decisions.Single().Outcome);
    }

    public async Task<CerbosBatchDecisionResult> CheckBatchAsync(
        CerbosBatchCheck check,
        CancellationToken cancellationToken)
    {
        Validate(check);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        try
        {
            IReadOnlyDictionary<string, bool> effects = await _sendAsync(check, timeout.Token);
            if (effects.Count != check.Items.Count
                || check.Items.Any(item => !effects.ContainsKey(item.CorrelationId)))
            {
                return Unavailable(check);
            }

            return new CerbosBatchDecisionResult(check.Items
                .Select(item => new CerbosBatchDecision(
                    item.CorrelationId,
                    effects[item.CorrelationId]
                        ? CerbosDecisionOutcome.Allow
                        : CerbosDecisionOutcome.Deny))
                .ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is OperationCanceledException
            or TimeoutException
            or HttpRequestException
            or IOException
            or RpcException)
        {
            _logger?.LogWarning(
                "Cerbos authorization request is unavailable with failure type {FailureType}",
                exception.GetType().Name);
            return Unavailable(check);
        }
    }

    internal static SdkCheckResourcesRequest BuildRequest(
        CerbosBatchCheck check,
        string policyBundleVersion)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentException.ThrowIfNullOrWhiteSpace(policyBundleVersion);
        SdkPrincipal principal = SdkPrincipal
            .NewInstance(check.Principal.Id, check.Principal.Roles.ToArray())
            .WithAttributes(Attributes(check.Principal.Attributes));
        SdkResourceEntry[] resources = check.Items
            .GroupBy(item => (item.Resource.Kind, item.Resource.Id))
            .Select(group => SdkResourceEntry
                .NewInstance(group.Key.Kind, WireResourceId(group.Key.Kind, group.Key.Id))
                .WithPolicyVersion(policyBundleVersion)
                .WithAttributes(Attributes(MergeAttributes(group.Select(item => item.Resource.Attributes))))
                .WithActions(group.Select(item => item.Action.Value)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()))
            .ToArray();
        return SdkCheckResourcesRequest
            .NewInstance()
            .WithRequestId(Guid.CreateVersion7().ToString("D"))
            .WithPrincipal(principal)
            .WithResourceEntries(resources);
    }

    private static IReadOnlyDictionary<string, bool> Evaluate(
        CerbosBatchCheck check,
        CheckResourcesResponse response)
    {
        var effects = new Dictionary<string, bool>(check.Items.Count, StringComparer.Ordinal);
        foreach (CerbosBatchCheckItem item in check.Items)
        {
            effects[item.CorrelationId] = response
                .Find(WireResourceId(item.Resource.Kind, item.Resource.Id))
                .IsAllowed(item.Action.Value);
        }

        return effects;
    }

    private static string WireResourceId(string kind, string id) => $"{kind}:{id}";

    private static CerbosAttributeSet MergeAttributes(IEnumerable<CerbosAttributeSet> sources)
    {
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        var booleans = new Dictionary<string, bool>(StringComparer.Ordinal);
        var stringLists = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (CerbosAttributeSet source in sources)
        {
            foreach ((string key, string value) in source.Strings)
            {
                if (strings.TryGetValue(key, out string? existing) && existing != value)
                {
                    throw new ArgumentException("A Cerbos resource has conflicting attributes.");
                }
                strings[key] = value;
            }

            foreach ((string key, bool value) in source.Booleans)
            {
                if (booleans.TryGetValue(key, out bool existing) && existing != value)
                {
                    throw new ArgumentException("A Cerbos resource has conflicting attributes.");
                }
                booleans[key] = value;
            }

            foreach ((string key, IReadOnlyList<string> value) in source.StringLists)
            {
                if (stringLists.TryGetValue(key, out IReadOnlyList<string>? existing)
                    && !existing.SequenceEqual(value, StringComparer.Ordinal))
                {
                    throw new ArgumentException("A Cerbos resource has conflicting attributes.");
                }
                stringLists[key] = value;
            }
        }

        return new CerbosAttributeSet(strings, booleans, stringLists);
    }

    private static Dictionary<string, SdkAttributeValue> Attributes(CerbosAttributeSet source)
    {
        var attributes = new Dictionary<string, SdkAttributeValue>(StringComparer.Ordinal);
        foreach ((string key, string value) in source.Strings)
        {
            attributes.Add(key, SdkAttributeValue.StringValue(value));
        }

        foreach ((string key, bool value) in source.Booleans)
        {
            attributes.Add(key, SdkAttributeValue.BoolValue(value));
        }

        foreach ((string key, IReadOnlyList<string> value) in source.StringLists)
        {
            attributes.Add(
                key,
                SdkAttributeValue.ListValue(value.Select(SdkAttributeValue.StringValue).ToArray()));
        }

        return attributes;
    }

    private void Validate(CerbosBatchCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.Items.Count is 0 || check.Items.Count > _options.MaximumBatchSize
            || check.Items.Any(item => string.IsNullOrWhiteSpace(item.CorrelationId))
            || check.Items.Select(item => item.CorrelationId).Distinct(StringComparer.Ordinal).Count()
                != check.Items.Count)
        {
            throw new ArgumentException("The Cerbos check batch is invalid.", nameof(check));
        }
    }

    private static CerbosBatchDecisionResult Unavailable(CerbosBatchCheck check) =>
        new(check.Items
            .Select(item => new CerbosBatchDecision(
                item.CorrelationId,
                CerbosDecisionOutcome.Unavailable))
            .ToArray());

    private static ICerbosClient BuildClient(string endpoint)
    {
        var uri = new Uri(endpoint, UriKind.Absolute);
        CerbosClientBuilder builder = CerbosClientBuilder.ForTarget(uri.AbsoluteUri);
        return uri.Scheme == Uri.UriSchemeHttp
            ? builder.WithPlaintext().Build()
            : builder.Build();
    }
}
