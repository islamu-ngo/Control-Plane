// ABOUTME: Validates bounded native release evidence against independently trusted policy and producer identity.
// ABOUTME: Separates passing code checks from operational qualification and never grants runtime authority.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace Event.ControlPlane.Operations.Tests;

internal static class ReleaseReceiptValidator
{
    internal sealed record Producer(string Repository, string Workflow, string Ref, string Sha, string RunId, string RunAttempt, string Environment);
    internal sealed record Check(string Id, string Kind, string? Suite, int MinimumCases, string[] RequiredCases, string[] ExternalCases);
    internal sealed record Policy(int SchemaVersion, Check[] Checks, string[] Qualifications);
    internal sealed record Image(string Name, string IndexDigest, string PlatformDigest);
    internal sealed record Candidate(int SchemaVersion, string ControlPlaneCommit, string? EventCommit, string? ManagementSchemaSha256,
        Image[] Images, string? LocksSha256, string? ConfigurationSha256, string? PolicySha256, string? ControlPlaneMigration, string? EventMigration);
    internal sealed record Report(string Id, string Path, string Sha256, int ExitCode, DateTimeOffset StartedAt, DateTimeOffset CompletedAt);
    internal sealed record Receipt(int SchemaVersion, string CandidateSha256, Producer Producer, Report[] Reports, Report[] Qualifications);
    internal sealed record Counts(string Id, int Total, int Passed, int Failed, int Skipped);
    internal sealed record Assessment(bool CodeChecksComplete, bool ReadyForHumanAdmission, string CandidateSha256, Counts[] Counts, string[] Pending);

    private sealed record CommandResult(int SchemaVersion, string Id, string CandidateSha256, int ExitCode, int Cases, int Passed);
    private sealed record Qualification(string CandidateSha256, string Kind, DateTimeOffset ObservedAt, DateTimeOffset ExpiresAt);
    private const int ManifestLimit = 1024 * 1024;
    private const int ReportLimit = 64 * 1024 * 1024;
    private const long TotalLimit = 1024L * 1024 * 1024;
    private const int CaseLimit = 250_000;
    private static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true, MaxDepth = 32
    };

    internal static Assessment Validate(string root, Policy policy, Producer trusted, DateTimeOffset now,
        IReadOnlyDictionary<string, string>? trustedQualifications = null)
    {
        try { return ValidateCore(root, policy, trusted, now, trustedQualifications ?? new Dictionary<string, string>()); }
        catch (InvalidDataException) { throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or XmlException
            or DecoderFallbackException or ArgumentException or InvalidOperationException or OverflowException or NullReferenceException)
        { throw Failure("evidence", "malformed or inaccessible input"); }
    }

    internal static Policy LoadPolicy(string repositoryRoot) => Parse<Policy>(Read(repositoryRoot, "deploy/release/required-checks.json", ManifestLimit));

    internal static Assessment? ValidateSupplied(string? root, bool required, Policy policy,
        IReadOnlyDictionary<string, string?> environment, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            Require(!required, "evidence", "required supplied directory missing");
            return null;
        }
        string Value(string name) => environment.GetValueOrDefault(name) ?? "";
        string sha = Value("GITHUB_SHA");
        Require(Value("GITHUB_EVENT_NAME") == "workflow_dispatch" && Value("GITHUB_REF_PROTECTED") == "true"
            && Value("CONTROL_PLANE_EXPECTED_SHA") == sha && Value("GITHUB_WORKFLOW_SHA") == sha,
            "producer", "untrusted dispatch or source revision");
        var producer = new Producer(Value("GITHUB_REPOSITORY"), Value("GITHUB_WORKFLOW_REF"), Value("GITHUB_REF"), sha,
            Value("GITHUB_RUN_ID"), Value("GITHUB_RUN_ATTEMPT"), Value("CONTROL_PLANE_QUALIFICATION_ENVIRONMENT"));
        // No external issuer is trusted until R14B establishes its independent access and retention contract.
        return Validate(root, policy, producer, now);
    }

    private static Assessment ValidateCore(string root, Policy policy, Producer trusted, DateTimeOffset now,
        IReadOnlyDictionary<string, string> trustedQualifications)
    {
        Require(policy.SchemaVersion == 1 && policy.Checks.Length is > 0 and <= 24 && policy.Qualifications.Length <= 8, "policy", "unsupported inventory");
        Unique(policy.Checks.Select(check => check.Id), "policy");
        Unique(policy.Qualifications, "policy");
        ValidateProducer(trusted);
        byte[] candidateBytes = Read(root, "candidate.json", ManifestLimit);
        string identity = Hash(candidateBytes);
        Candidate candidate = Parse<Candidate>(candidateBytes);
        Require(candidate.SchemaVersion == 1 && candidate.ControlPlaneCommit == trusted.Sha, "candidate", "source identity mismatch");
        bool complete = Complete(candidate);
        Receipt receipt = Parse<Receipt>(Read(root, "receipt.json", ManifestLimit));
        Require(receipt.SchemaVersion == 1 && IsHash(receipt.CandidateSha256) && receipt.CandidateSha256 == identity, "candidate", "byte identity mismatch");
        Require(receipt.Producer == trusted, "producer", "trusted workflow identity mismatch");
        Require(receipt.Reports.Length + receipt.Qualifications.Length <= 32, "evidence", "too many reports");
        Unique(receipt.Reports.Select(report => report.Id), "reports");
        Unique(receipt.Qualifications.Select(report => report.Id), "qualifications");
        Unique(receipt.Reports.Concat(receipt.Qualifications).Select(report => report.Path), "paths");
        Require(receipt.Reports.Select(report => report.Id).ToHashSet(StringComparer.Ordinal).SetEquals(policy.Checks.Select(check => check.Id)), "reports", "required inventory mismatch");
        Require(receipt.Qualifications.All(report => policy.Qualifications.Contains(report.Id, StringComparer.Ordinal)), "qualifications", "unknown qualification");
        var pending = new List<string>();
        var counts = new List<Counts>();
        long totalBytes = 0;
        int totalCases = 0;
        if (!complete) pending.Add("candidate:incomplete");
        foreach (Check check in policy.Checks)
        {
            Require(IsId(check.Id) && check.MinimumCases >= 0 && check.MinimumCases <= CaseLimit, "policy", "invalid check");
            Unique(check.RequiredCases, "policy"); Unique(check.ExternalCases, "policy");
            Require(check.ExternalCases.All(id => check.RequiredCases.Contains(id, StringComparer.Ordinal)), "policy", "external case must be required");
            Report report = receipt.Reports.Single(report => report.Id == check.Id);
            byte[] bytes = ReadReport(root, report, check.Kind == "trx" ? ReportLimit : ManifestLimit, now, ref totalBytes);
            Counts result;
            if (check.Kind == "trx") result = ValidateTrx(bytes, check, report, now);
            else
            {
                Require(check.Kind == "command" && check.Suite is null && check.RequiredCases.Length == 0 && check.ExternalCases.Length == 0, "policy", "unknown check kind");
                CommandResult command = Parse<CommandResult>(bytes);
                Require(command.SchemaVersion == 1 && command.Id == check.Id && command.CandidateSha256 == identity && command.ExitCode == 0
                    && command.Cases > 0 && command.Cases <= CaseLimit && command.Passed == command.Cases, check.Id, "native command failed or empty");
                result = new(check.Id, command.Cases, command.Passed, 0, 0);
            }
            totalCases = checked(totalCases + result.Total);
            Require(totalCases <= CaseLimit, "reports", "case limit exceeded");
            counts.Add(result);
            if (result.Skipped > 0) pending.Add(check.Id + ":external-cases");
        }
        foreach (string id in policy.Qualifications)
        {
            Report? report = receipt.Qualifications.SingleOrDefault(report => report.Id == id);
            if (report is null) { pending.Add(id); continue; }
            byte[] bytes = ReadReport(root, report, ManifestLimit, now, ref totalBytes);
            Require(trustedQualifications.TryGetValue(id, out string? expected) && IsHash(expected) && expected == report.Sha256, id, "untrusted qualification producer");
            Qualification qualification = Parse<Qualification>(bytes);
            Require(qualification.CandidateSha256 == identity && qualification.Kind == "operational", id, "wrong candidate or fixture evidence");
            Require(qualification.ObservedAt.Offset == TimeSpan.Zero && qualification.ExpiresAt.Offset == TimeSpan.Zero
                && qualification.ObservedAt >= report.StartedAt && qualification.ObservedAt <= report.CompletedAt
                && qualification.ObservedAt <= now && qualification.ExpiresAt > now && qualification.ExpiresAt > qualification.ObservedAt, id, "stale or invalid qualification");
        }
        return new(true, pending.Count == 0, identity, counts.ToArray(), pending.ToArray());
    }

    private static bool Complete(Candidate candidate)
    {
        Require(candidate.EventCommit is null || IsHex(candidate.EventCommit, 40), "candidate", "invalid public commit");
        foreach (string? hash in new[] { candidate.ManagementSchemaSha256, candidate.LocksSha256, candidate.ConfigurationSha256, candidate.PolicySha256 })
            Require(hash is null || IsHash(hash), "candidate", "invalid contract digest");
        Require(candidate.Images.Length <= 4, "candidate", "unexpected images");
        Unique(candidate.Images.Select(image => image.Name), "candidate");
        foreach (Image image in candidate.Images)
            Require(new[] { "api", "bff", "event", "migrator" }.Contains(image.Name, StringComparer.Ordinal)
                && IsOciDigest(image.IndexDigest) && IsOciDigest(image.PlatformDigest), "candidate", "invalid image identity");
        foreach (string? lineage in new[] { candidate.ControlPlaneMigration, candidate.EventMigration })
            Require(lineage is null || IsId(lineage), "candidate", "invalid migration lineage");
        return candidate.EventCommit is not null && candidate.ManagementSchemaSha256 is not null && candidate.LocksSha256 is not null
            && candidate.ConfigurationSha256 is not null && candidate.PolicySha256 is not null && candidate.Images.Length == 4
            && candidate.ControlPlaneMigration is not null && candidate.EventMigration is not null;
    }

    private static Counts ValidateTrx(byte[] bytes, Check check, Report report, DateTimeOffset now)
    {
        Require(check.Suite is { Length: > 0 and <= 160 } && check.MinimumCases > 0, "policy", "invalid suite");
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = ReportLimit,
            MaxCharactersFromEntities = 0, IgnoreComments = true, IgnoreProcessingInstructions = true
        });
        XDocument document = XDocument.Load(reader);
        XElement root = document.Root ?? throw Failure(check.Id, "missing TRX root");
        Require(root.Name == Ns + "TestRun", check.Id, "unsupported TRX");
        XElement One(XElement parent, string name) => parent.Elements(Ns + name).Single();
        string Attr(XElement element, string name) => (string?)element.Attribute(name) ?? throw Failure(check.Id, "missing TRX attribute");
        DateTimeOffset Time(XElement element, string name)
        {
            Require(DateTimeOffset.TryParse(Attr(element, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time), check.Id, "invalid TRX time");
            return time;
        }
        var times = One(root, "Times");
        DateTimeOffset start = Time(times, "start"), finish = Time(times, "finish");
        Require(start >= report.StartedAt && finish >= start && finish <= report.CompletedAt && finish <= now, check.Id, "TRX outside process interval");
        XElement[] results = One(root, "Results").Elements().ToArray();
        XElement[] definitions = One(root, "TestDefinitions").Elements().ToArray();
        XElement[] entries = One(root, "TestEntries").Elements().ToArray();
        Require(results.Length >= check.MinimumCases && results.Length <= CaseLimit && definitions.Length == results.Length && entries.Length == results.Length,
            check.Id, "empty or inconsistent case inventory");
        Require(results.All(result => result.Name == Ns + "UnitTestResult") && definitions.All(definition => definition.Name == Ns + "UnitTest")
            && entries.All(entry => entry.Name == Ns + "TestEntry"), check.Id, "unsupported TRX case record");
        Unique(results.Select(result => Attr(result, "testId")), check.Id);
        Unique(results.Select(result => Attr(result, "executionId")), check.Id);
        Unique(definitions.Select(definition => Attr(definition, "id")), check.Id);
        Unique(entries.Select(entry => Attr(entry, "testId")), check.Id);
        var byId = definitions.ToDictionary(definition => Attr(definition, "id"), StringComparer.Ordinal);
        var entryById = entries.ToDictionary(entry => Attr(entry, "testId"), StringComparer.Ordinal);
        var observed = new HashSet<string>(StringComparer.Ordinal);
        var executions = new HashSet<string>(StringComparer.Ordinal);
        int passed = 0, skipped = 0;
        foreach (XElement result in results)
        {
            string testId = Attr(result, "testId");
            Require(byId.ContainsKey(testId) && entryById.ContainsKey(testId), check.Id, "unknown test identity");
            XElement definition = byId[testId], method = One(definition, "TestMethod");
            string className = Attr(method, "className"), name = Attr(method, "name");
            Require(className.StartsWith(check.Suite + ".", StringComparison.Ordinal)
                && Path.GetFileName(Attr(method, "codeBase")) == check.Suite + ".dll", check.Id, "wrong suite identity");
            string identity = className + "." + name;
            observed.Add(identity);
            Require(executions.Add(identity + "\n" + Attr(result, "testName")), check.Id, "duplicate case identity");
            Require(Attr(result, "executionId") == Attr(One(definition, "Execution"), "id")
                && Attr(result, "executionId") == Attr(entryById[testId], "executionId")
                && Attr(result, "testName") == Attr(definition, "name"), check.Id, "inconsistent case identity");
            DateTimeOffset caseStart = Time(result, "startTime"), caseEnd = Time(result, "endTime");
            Require(caseStart >= start && caseEnd >= caseStart && caseEnd <= finish, check.Id, "case outside run interval");
            switch (Attr(result, "outcome"))
            {
                case "Passed": passed++; break;
                case "NotExecuted":
                    Require(check.ExternalCases.Contains(identity, StringComparer.Ordinal), check.Id, "required or unknown case skipped");
                    skipped++; break;
                default: throw Failure(check.Id, "case did not pass");
            }
        }
        Require(check.RequiredCases.All(observed.Contains), check.Id, "required case missing");
        XElement summary = One(root, "ResultSummary"), counters = One(summary, "Counters");
        Require(Attr(summary, "outcome") == "Completed" && !summary.Descendants(Ns + "RunInfo").Any(info => (string?)info.Attribute("outcome") is not "Passed" and not "Completed"), check.Id, "run failed");
        var expected = new Dictionary<string, int>(StringComparer.Ordinal) { ["total"] = results.Length, ["executed"] = passed, ["passed"] = passed, ["notExecuted"] = skipped, ["failed"] = 0 };
        foreach (string name in expected.Keys) Require(counters.Attribute(name) is not null, check.Id, "missing native totals");
        foreach (XAttribute counter in counters.Attributes())
        {
            Require(int.TryParse(counter.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                && value == expected.GetValueOrDefault(counter.Name.LocalName), check.Id, "falsified native totals");
        }
        return new(check.Id, results.Length, passed, 0, skipped);
    }

    private static byte[] ReadReport(string root, Report report, int limit, DateTimeOffset now, ref long total)
    {
        Require(IsId(report.Id) && IsHash(report.Sha256), "report", "invalid report identity");
        Require(report.ExitCode == 0, report.Id, "process failed");
        Require(report.StartedAt.Offset == TimeSpan.Zero && report.CompletedAt.Offset == TimeSpan.Zero
            && report.StartedAt >= DateTimeOffset.UnixEpoch && report.CompletedAt >= report.StartedAt && report.CompletedAt <= now, report.Id, "invalid process interval");
        byte[] bytes = Read(root, report.Path, limit);
        total = checked(total + bytes.Length);
        Require(total <= TotalLimit, "reports", "total report limit exceeded");
        Require(Hash(bytes) == report.Sha256, report.Id, "report byte identity mismatch");
        return bytes;
    }

    private static byte[] Read(string root, string relative, int limit)
    {
        Require(Path.IsPathFullyQualified(root) && !string.IsNullOrWhiteSpace(relative) && relative.Length <= 240
            && !relative.Contains('\\') && !relative.Contains(':') && !Path.IsPathRooted(relative)
            && relative.Split('/').All(part => part.Length > 0 && part is not "." and not ".."), "path", "unsafe evidence path");
        string fullRoot = Path.GetFullPath(root);
        for (DirectoryInfo? parent = new(fullRoot); parent is not null; parent = parent.Parent)
            Require(parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) == 0, "path", "linked or missing evidence root");
        string path = fullRoot;
        foreach (string part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            Require((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Device)) == 0, "path", "linked or special evidence input");
        }
        var file = new FileInfo(path);
        Require((file.Attributes & FileAttributes.Directory) == 0 && file.Length is > 0 && file.Length <= limit, "input", "file size or type limit");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(input.CanSeek && input.Length == file.Length, "input", "input changed or is not regular");
        byte[] bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        Require(input.ReadByte() == -1, "input", "input changed while reading");
        return bytes;
    }

    private static T Parse<T>(byte[] bytes)
    {
        // JSON manifests use unambiguous UTF-8 without a BOM; native TRX keeps its reporter encoding.
        string text = new UTF8Encoding(false, true).GetString(bytes);
        using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        void UniqueProperties(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                { Require(keys.Add(property.Name), "json", "duplicate property"); UniqueProperties(property.Value); }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in element.EnumerateArray()) UniqueProperties(item);
        }
        UniqueProperties(document.RootElement);
        return JsonSerializer.Deserialize<T>(text, Json) ?? throw Failure("json", "null document");
    }

    private static void ValidateProducer(Producer producer) => Require(
        producer.Repository == "islamu-ngo/Event-Control-Plane" && producer.Ref == "refs/heads/main"
        && producer.Workflow == producer.Repository + "/.github/workflows/control-plane-candidate.yml@refs/heads/main"
        && producer.Environment == "control-plane-qualification" && IsHex(producer.Sha, 40)
        && PositiveNumber(producer.RunId) && PositiveNumber(producer.RunAttempt), "producer", "unapproved workflow origin");
    private static bool PositiveNumber(string value) => ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0;
    private static bool IsId(string? value) => value is { Length: > 0 and <= 200 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    private static bool IsHex(string? value, int length) => value?.Length == length && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool IsHash(string? value) => IsHex(value, 64);
    private static bool IsOciDigest(string? value) => value is not null && value.StartsWith("sha256:", StringComparison.Ordinal) && IsHash(value[7..]);
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Unique(IEnumerable<string> values, string id)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string value in values) Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 512 && seen.Add(value), id, "duplicate or invalid identity");
    }
    private static void Require(bool condition, string id, string reason) { if (!condition) throw Failure(id, reason); }
    private static InvalidDataException Failure(string id, string reason) => new($"{(IsId(id) ? id : "evidence")}: {reason}");
}
