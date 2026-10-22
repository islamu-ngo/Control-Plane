// ABOUTME: Exercises synthetic candidate evidence, malformed native results and trust-boundary failures.
// ABOUTME: Synthetic success proves the validator only and is never operational recovery evidence.

using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using static Event.ControlPlane.Operations.Tests.ReleaseReceiptValidator;

namespace Event.ControlPlane.Operations.Tests;

public sealed class ReleaseReceiptTests
{
    [Test]
    public async Task FreshFixturesCannotClaimRecoveryOrCurrentAuthority()
    {
        using var fixture = new EvidenceFixture();
        Assessment result = fixture.Validate();
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
        await Assert.That(result.Pending.Contains("Q02")).IsTrue();
        await Assert.That(result.Pending.Contains("Q05")).IsTrue();
    }

    [Test]
    public async Task CompleteSyntheticEvidenceIsReachableButDoesNotGrantRuntimeAuthority()
    {
        using var fixture = new EvidenceFixture();
        fixture.AddQualification("Q02");
        fixture.AddQualification("Q05");
        Assessment result = fixture.Validate();
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsTrue();
        await Assert.That(result.Counts.Single().Passed).IsEqualTo(1);
    }

    [Test]
    [Arguments("candidate-bytes")]
    [Arguments("source")]
    [Arguments("image")]
    [Arguments("schema")]
    [Arguments("config")]
    [Arguments("policy")]
    [Arguments("locks")]
    [Arguments("report-bytes")]
    [Arguments("missing")]
    [Arguments("duplicate")]
    [Arguments("unknown")]
    [Arguments("skipped")]
    [Arguments("failed")]
    [Arguments("empty")]
    [Arguments("totals")]
    [Arguments("duplicate-case")]
    [Arguments("aliased-case")]
    [Arguments("overflow")]
    [Arguments("schema-version")]
    [Arguments("case-time")]
    [Arguments("case-limit")]
    [Arguments("missing-case")]
    [Arguments("wrong-suite")]
    [Arguments("exit")]
    [Arguments("dtd")]
    [Arguments("traversal")]
    [Arguments("absolute")]
    [Arguments("symlink")]
    [Arguments("root-symlink")]
    [Arguments("parent-symlink")]
    [Arguments("unknown-json")]
    [Arguments("duplicate-json")]
    [Arguments("nested-duplicate")]
    [Arguments("depth")]
    [Arguments("encoding")]
    [Arguments("manifest-limit")]
    [Arguments("report-limit")]
    [Arguments("report-count")]
    [Arguments("digest")]
    [Arguments("future")]
    [Arguments("inverted")]
    [Arguments("producer")]
    [Arguments("required-list")]
    [Arguments("invented-approval")]
    [Arguments("stale-recovery")]
    [Arguments("other-candidate-recovery")]
    [Arguments("fixture-recovery")]
    public async Task HostileOrIncompleteEvidenceIsRejected(string scenario)
    {
        using var fixture = new EvidenceFixture();
        fixture.Mutate(scenario);
        string? reason = null;
        try { fixture.Validate(); }
        catch (InvalidDataException exception) { reason = exception.Message; }
        await Assert.That(reason is { Length: > 0 and <= 160 }).IsTrue();
        await Assert.That(reason?.Contains("SECRET-CANARY") ?? true).IsFalse();
    }

    [Test]
    public async Task ExternalCasesAreExplicitlyPendingAndUnknownSkipsFail()
    {
        using var fixture = new EvidenceFixture();
        fixture.Policy = fixture.Policy with { Checks = [fixture.Policy.Checks[0] with { ExternalCases = [EvidenceFixture.Case] }] };
        fixture.EditTrx(document => {
            document.Descendants(EvidenceFixture.Ns + "UnitTestResult").Single().SetAttributeValue("outcome", "NotExecuted");
            var counts = document.Descendants(EvidenceFixture.Ns + "Counters").Single();
            counts.SetAttributeValue("passed", 0); counts.SetAttributeValue("executed", 0); counts.SetAttributeValue("notExecuted", 1);
        });
        Assessment result = fixture.Validate();
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
        await Assert.That(result.Pending.Contains("sample:external-cases")).IsTrue();
    }

    [Test]
    public async Task RequiredSuppliedEvidenceCannotFallBackToFixtures()
    {
        using var fixture = new EvidenceFixture();
        bool rejected = false;
        try { ReleaseReceiptValidator.ValidateSupplied(null, true, fixture.Policy, new Dictionary<string, string?>(), EvidenceFixture.Now); }
        catch (InvalidDataException) { rejected = true; }
        await Assert.That(rejected).IsTrue();
    }

    [Test]
    public async Task OptionalMissingInputIsNotQualificationAndSuppliedInputIsActuallyConsumed()
    {
        using var fixture = new EvidenceFixture();
        var environment = TrustedEnvironment(fixture.Trusted);
        await Assert.That(ReleaseReceiptValidator.ValidateSupplied(null, false, fixture.Policy, environment, EvidenceFixture.Now) is null).IsTrue();
        Assessment result = ReleaseReceiptValidator.ValidateSupplied(fixture.Root, true, fixture.Policy, environment, EvidenceFixture.Now)!;
        await Assert.That(result.CandidateSha256).IsEqualTo(fixture.Receipt.CandidateSha256);
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
        await Assert.That(result.Pending.SequenceEqual(new[] { "Q02", "Q05" })).IsTrue();
    }

    [Test]
    [Arguments("GITHUB_EVENT_NAME", "pull_request")]
    [Arguments("GITHUB_REF_PROTECTED", "false")]
    [Arguments("GITHUB_REPOSITORY", "attacker/fork")]
    [Arguments("GITHUB_WORKFLOW_REF", "islamu-ngo/Event-Control-Plane/.github/workflows/control-plane-ci.yml@refs/heads/main")]
    [Arguments("GITHUB_REF", "refs/pull/1/merge")]
    [Arguments("GITHUB_SHA", "0000000000000000000000000000000000000000")]
    [Arguments("GITHUB_WORKFLOW_SHA", "0000000000000000000000000000000000000000")]
    [Arguments("CONTROL_PLANE_EXPECTED_SHA", "0000000000000000000000000000000000000000")]
    [Arguments("GITHUB_RUN_ID", "124")]
    [Arguments("GITHUB_RUN_ATTEMPT", "2")]
    [Arguments("CONTROL_PLANE_QUALIFICATION_ENVIRONMENT", "production")]
    public async Task SuppliedAdapterRejectsForeignProducer(string key, string value)
    {
        using var fixture = new EvidenceFixture();
        var environment = TrustedEnvironment(fixture.Trusted);
        environment[key] = value;
        bool rejected = false;
        try { ReleaseReceiptValidator.ValidateSupplied(fixture.Root, true, fixture.Policy, environment, EvidenceFixture.Now); }
        catch (InvalidDataException exception) { rejected = exception.Message.Length <= 160; }
        await Assert.That(rejected).IsTrue();
    }

    [Test]
    public async Task SuppliedAdapterDoesNotTrustSelfIssuedRecoveryEvenWithCorrectBytes()
    {
        using var fixture = new EvidenceFixture();
        fixture.AddQualification("Q02");
        bool rejected = false;
        try { ReleaseReceiptValidator.ValidateSupplied(fixture.Root, true, fixture.Policy, TrustedEnvironment(fixture.Trusted), EvidenceFixture.Now); }
        catch (InvalidDataException exception) { rejected = exception.Message == "Q02: untrusted qualification producer"; }
        await Assert.That(rejected).IsTrue();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NativeTrxFromInstalledReporterIsConsumedWithoutConsoleParsing(bool includeExternalSkip)
    {
        using var fixture = new EvidenceFixture();
        const string suite = "Event.ControlPlane.Operations.Tests";
        string required = suite + ".ReleaseReceiptTests.FreshFixturesCannotClaimRecoveryOrCurrentAuthority";
        string external = suite + ".RecoverySetTests.SuppliedRecoverySet_IsIntegrityCheckedBeforeRestore";
        fixture.Policy = fixture.Policy with { Checks = [new("sample", "trx", suite, 1,
            includeExternalSkip ? [suite + ".RecoverySetTests.RecoveryValidation_RejectsPartialCorruptAndHostileSets", external] : [required],
            includeExternalSkip ? [external] : [])] };
        DateTimeOffset start = DateTimeOffset.UtcNow;
        await Repository.Run("dotnet", typeof(ReleaseReceiptTests).Assembly.Location,
            "--treenode-filter", includeExternalSkip ? "/*/*/RecoverySetTests/*" : "/*/*/ReleaseReceiptTests/FreshFixturesCannotClaimRecoveryOrCurrentAuthority",
            "--minimum-expected-tests", "1", "--report-trx", "--report-trx-filename", "native.trx", "--results-directory", fixture.Root);
        DateTimeOffset completed = DateTimeOffset.UtcNow;
        fixture.Receipt = fixture.Receipt with { Reports = [new("sample", "native.trx", fixture.Hash("native.trx"), 0, start, completed)] };
        fixture.Save();
        Assessment result = fixture.Validate(completed);
        await Assert.That(result.Counts.Single().Passed).IsEqualTo(1);
        await Assert.That(result.Counts.Single().Skipped).IsEqualTo(includeExternalSkip ? 1 : 0);
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
    }

    private static Dictionary<string, string?> TrustedEnvironment(Producer producer) => new()
    {
        ["GITHUB_EVENT_NAME"] = "workflow_dispatch", ["GITHUB_REF_PROTECTED"] = "true",
        ["GITHUB_REPOSITORY"] = producer.Repository, ["GITHUB_WORKFLOW_REF"] = producer.Workflow,
        ["GITHUB_REF"] = producer.Ref, ["GITHUB_SHA"] = producer.Sha, ["GITHUB_WORKFLOW_SHA"] = producer.Sha,
        ["CONTROL_PLANE_EXPECTED_SHA"] = producer.Sha, ["GITHUB_RUN_ID"] = producer.RunId,
        ["GITHUB_RUN_ATTEMPT"] = producer.RunAttempt, ["CONTROL_PLANE_QUALIFICATION_ENVIRONMENT"] = producer.Environment
    };

    [Test]
    [Arguments("valid")]
    [Arguments("empty")]
    [Arguments("failed")]
    [Arguments("foreign-candidate")]
    [Arguments("unknown-field")]
    public async Task NativeCommandEvidenceIsBoundToTheSuccessfulFixedCheck(string scenario)
    {
        using var fixture = new EvidenceFixture();
        fixture.Policy = fixture.Policy with { Checks = [new("boundary", "command", null, 0, [], [])] };
        fixture.Write("command.json", new { schemaVersion = 1, id = "boundary", candidateSha256 = scenario == "foreign-candidate" ? new string('0', 64) : fixture.Receipt.CandidateSha256,
            exitCode = scenario == "failed" ? 1 : 0, cases = scenario == "empty" ? 0 : 1, passed = scenario == "empty" ? 0 : 1 });
        if (scenario == "unknown-field")
        {
            string path = Path.Combine(fixture.Root, "command.json");
            File.WriteAllText(path, File.ReadAllText(path)[..^1] + ",\"approved\":true}");
        }
        fixture.Receipt = fixture.Receipt with { Reports = [new("boundary", "command.json", fixture.Hash("command.json"), 0,
            EvidenceFixture.Now.AddMinutes(-2), EvidenceFixture.Now.AddMinutes(-1))] };
        fixture.Save();
        bool accepted = false;
        try { accepted = fixture.Validate().CodeChecksComplete; }
        catch (InvalidDataException) { }
        await Assert.That(accepted).IsEqualTo(scenario == "valid");
    }

    [Test]
    public async Task IncompleteCandidateCanPassCodeChecksButCannotBeReady()
    {
        using var fixture = new EvidenceFixture();
        string path = Path.Combine(fixture.Root, "candidate.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        Candidate candidate = JsonSerializer.Deserialize<Candidate>(document, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        fixture.Write("candidate.json", candidate with { Images = [], EventCommit = null, ConfigurationSha256 = null });
        fixture.Receipt = fixture.Receipt with { CandidateSha256 = fixture.Hash("candidate.json") };
        fixture.Save();
        Assessment result = fixture.Validate();
        await Assert.That(result.CodeChecksComplete).IsTrue();
        await Assert.That(result.ReadyForHumanAdmission).IsFalse();
        await Assert.That(result.Pending.Contains("candidate:incomplete")).IsTrue();
    }

    internal sealed class EvidenceFixture : IDisposable
    {
        internal static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        internal const string Case = "Sample.Tests.Safety.Required";
        internal static readonly DateTimeOffset Now = new(2026, 10, 22, 18, 0, 0, TimeSpan.Zero);
        internal string Root { get; private set; } = Path.Combine(Path.GetTempPath(), $"ecp-receipt-{Guid.NewGuid():N}");
        private readonly string directory;
        internal Policy Policy { get; set; } = new(1, [new("sample", "trx", "Sample.Tests", 1, [Case], [])], ["Q02", "Q05"]);
        internal Producer Trusted { get; set; } = new("islamu-ngo/Event-Control-Plane", "islamu-ngo/Event-Control-Plane/.github/workflows/control-plane-candidate.yml@refs/heads/main", "refs/heads/main", new('a', 40), "123", "1", "control-plane-qualification");
        internal Dictionary<string, string> Qualifications { get; } = [];
        internal Receipt Receipt { get; set; } = null!;
        internal EvidenceFixture()
        {
            directory = Root;
            Directory.CreateDirectory(Root);
            var candidate = new Candidate(1, Trusted.Sha, new('b', 40), new('c', 64),
                new[] { "api", "bff", "event", "migrator" }.Select(name => new Image(name, "sha256:" + new string('d', 64), "sha256:" + new string('e', 64))).ToArray(),
                new('f', 64), new('a', 64), new('b', 64), "cp-current", "event-current");
            Write("candidate.json", candidate);
            File.WriteAllText(Path.Combine(Root, "sample.trx"), $"""
                <TestRun xmlns="{Ns}">
                  <Times creation="{Now.AddMinutes(-2):O}" queuing="{Now.AddMinutes(-2):O}" start="{Now.AddMinutes(-2):O}" finish="{Now.AddMinutes(-1):O}"/>
                  <Results><UnitTestResult testId="one" executionId="exec" testName="Required" outcome="Passed" startTime="{Now.AddMinutes(-2):O}" endTime="{Now.AddMinutes(-1):O}" /></Results>
                  <TestDefinitions><UnitTest id="one" name="Required"><Execution id="exec"/><TestMethod className="Sample.Tests.Safety" name="Required" codeBase="Sample.Tests.dll" /></UnitTest></TestDefinitions>
                  <TestEntries><TestEntry testId="one" executionId="exec" /></TestEntries>
                  <ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" error="0" timeout="0" aborted="0" inconclusive="0" passedButRunAborted="0" notRunnable="0" notExecuted="0" disconnected="0" completed="0" inProgress="0" pending="0" /></ResultSummary>
                </TestRun>
                """);
            Receipt = new(1, Hash("candidate.json"), Trusted, [ReportFor("sample", "sample.trx")], []);
            Save();
        }
        internal Assessment Validate(DateTimeOffset? now = null) => ReleaseReceiptValidator.Validate(Root, Policy, Trusted, now ?? Now, Qualifications);
        internal void Save() => Write("receipt.json", Receipt);
        internal void Write<T>(string path, T value) => File.WriteAllText(Path.Combine(Root, path), JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        internal string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, path))));
        private Report ReportFor(string id, string path) => new(id, path, Hash(path), 0, Now.AddMinutes(-2), Now.AddMinutes(-1));
        internal void AddQualification(string id)
        {
            string path = id + ".json";
            Write(path, new { candidateSha256 = Receipt.CandidateSha256, kind = "operational", observedAt = Now.AddMinutes(-2), expiresAt = Now.AddDays(1) });
            Report report = ReportFor(id, path);
            Qualifications[id] = report.Sha256;
            Receipt = Receipt with { Qualifications = [.. Receipt.Qualifications, report] };
            Save();
        }
        internal void EditTrx(Action<XDocument> edit)
        {
            string path = Path.Combine(Root, "sample.trx");
            XDocument document = XDocument.Load(path); edit(document); document.Save(path);
            Receipt = Receipt with { Reports = [ReportFor("sample", "sample.trx")] }; Save();
        }
        internal void Mutate(string scenario)
        {
            switch (scenario)
            {
                case "candidate-bytes": File.AppendAllText(Path.Combine(Root, "candidate.json"), " "); return;
                case "source": case "image": case "schema": case "config": case "policy": case "locks":
                    string candidate = File.ReadAllText(Path.Combine(Root, "candidate.json"));
                    string from = scenario switch { "source" => new('b', 40), "image" => new('d', 64), "schema" => new('c', 64), "config" => new('a', 64), "policy" => new('b', 64), _ => new('f', 64) };
                    File.WriteAllText(Path.Combine(Root, "candidate.json"), candidate.Replace(from, new string('0', from.Length))); return;
                case "report-bytes": File.AppendAllText(Path.Combine(Root, "sample.trx"), " "); return;
                case "missing": Receipt = Receipt with { Reports = [] }; break;
                case "duplicate": Receipt = Receipt with { Reports = [Receipt.Reports[0], Receipt.Reports[0]] }; break;
                case "unknown": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { Id = "other" }] }; break;
                case "exit": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { ExitCode = 1 }] }; break;
                case "schema-version": Receipt = Receipt with { SchemaVersion = 2 }; break;
                case "case-limit": Policy = Policy with { Checks = [Policy.Checks[0] with { MinimumCases = 250_001 }] }; break;
                case "digest": Receipt = Receipt with { CandidateSha256 = "sha256:bad" }; break;
                case "future": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { CompletedAt = Now.AddDays(1) }] }; break;
                case "inverted": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { StartedAt = Now }] }; break;
                case "producer": Receipt = Receipt with { Producer = Trusted with { RunId = "999" } }; break;
                case "traversal": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { Path = "../sample.trx" }] }; break;
                case "absolute": Receipt = Receipt with { Reports = [Receipt.Reports[0] with { Path = Path.Combine(Root, "sample.trx") }] }; break;
                case "symlink": File.Move(Path.Combine(Root, "sample.trx"), Path.Combine(Root, "actual.trx")); File.CreateSymbolicLink(Path.Combine(Root, "sample.trx"), "actual.trx"); break;
                case "root-symlink": Directory.CreateSymbolicLink(Root + "-link", Root); Root += "-link"; return;
                case "parent-symlink": Directory.CreateSymbolicLink(Root + "-link", Root); Root += "-link/child"; Directory.CreateDirectory(Root); return;
                case "unknown-json": File.WriteAllText(Path.Combine(Root, "receipt.json"), File.ReadAllText(Path.Combine(Root, "receipt.json"))[..^1] + ",\"SECRET-CANARY\":1}"); return;
                case "duplicate-json": File.WriteAllText(Path.Combine(Root, "receipt.json"), File.ReadAllText(Path.Combine(Root, "receipt.json"))[..^1] + ",\"schemaVersion\":1}"); return;
                case "nested-duplicate": File.WriteAllText(Path.Combine(Root, "receipt.json"), File.ReadAllText(Path.Combine(Root, "receipt.json")).Replace("\"runId\":\"123\"", "\"runId\":\"123\",\"runId\":\"123\"")); return;
                case "required-list": case "invented-approval": File.WriteAllText(Path.Combine(Root, "receipt.json"), File.ReadAllText(Path.Combine(Root, "receipt.json"))[..^1] + (scenario == "required-list" ? ",\"requiredChecks\":[]}" : ",\"approved\":true}")); return;
                case "depth": File.WriteAllText(Path.Combine(Root, "receipt.json"), new string('[', 34) + "0" + new string(']', 34)); return;
                case "encoding": File.WriteAllBytes(Path.Combine(Root, "receipt.json"), [0xff, 0xfe, 0]); return;
                case "manifest-limit": using (var stream = File.OpenWrite(Path.Combine(Root, "receipt.json"))) stream.SetLength(1024 * 1024 + 1); return;
                case "report-limit": using (var stream = File.OpenWrite(Path.Combine(Root, "sample.trx"))) stream.SetLength(64 * 1024 * 1024 + 1); Receipt = Receipt with { Reports = [ReportFor("sample", "sample.trx")] }; break;
                case "report-count": Receipt = Receipt with { Reports = Enumerable.Repeat(Receipt.Reports[0], 33).ToArray() }; break;
                case "dtd": File.WriteAllText(Path.Combine(Root, "sample.trx"), "<!DOCTYPE TestRun [<!ENTITY x SYSTEM 'file:///SECRET-CANARY'>]><TestRun>&x;</TestRun>"); Receipt = Receipt with { Reports = [ReportFor("sample", "sample.trx")] }; break;
                case "stale-recovery": case "other-candidate-recovery": case "fixture-recovery":
                    AddQualification("Q02");
                    Write("Q02.json", new { candidateSha256 = scenario == "other-candidate-recovery" ? new string('0', 64) : Receipt.CandidateSha256, kind = scenario == "fixture-recovery" ? "fixture" : "operational", observedAt = scenario == "stale-recovery" ? Now.AddDays(-2) : Now.AddMinutes(-2), expiresAt = scenario == "stale-recovery" ? Now.AddDays(-1) : Now.AddDays(1) });
                    var report = ReportFor("Q02", "Q02.json"); Qualifications["Q02"] = report.Sha256; Receipt = Receipt with { Qualifications = [report] }; break;
                default:
                    EditTrx(document => {
                        var result = document.Descendants(Ns + "UnitTestResult").Single();
                        switch (scenario)
                        {
                            case "skipped": result.SetAttributeValue("outcome", "NotExecuted"); break;
                            case "failed": result.SetAttributeValue("outcome", "Failed"); break;
                            case "empty": result.Remove(); break;
                            case "totals": document.Descendants(Ns + "Counters").Single().SetAttributeValue("total", 999); break;
                            case "duplicate-case": result.AddAfterSelf(new XElement(result)); break;
                            case "aliased-case":
                                var alias = new XElement(result); alias.SetAttributeValue("testId", "two"); alias.SetAttributeValue("executionId", "exec-two"); result.AddAfterSelf(alias);
                                var definition = new XElement(document.Descendants(Ns + "UnitTest").Single()); definition.SetAttributeValue("id", "two"); definition.Element(Ns + "Execution")!.SetAttributeValue("id", "exec-two"); document.Descendants(Ns + "TestDefinitions").Single().Add(definition);
                                document.Descendants(Ns + "TestEntries").Single().Add(new XElement(Ns + "TestEntry", new XAttribute("testId", "two"), new XAttribute("executionId", "exec-two")));
                                document.Descendants(Ns + "Counters").Single().SetAttributeValue("total", 2); document.Descendants(Ns + "Counters").Single().SetAttributeValue("executed", 2); document.Descendants(Ns + "Counters").Single().SetAttributeValue("passed", 2); break;
                            case "overflow": document.Descendants(Ns + "Counters").Single().SetAttributeValue("total", "99999999999999999999"); break;
                            case "case-time": result.SetAttributeValue("endTime", Now.AddDays(1).ToString("O")); break;
                            case "missing-case": document.Descendants(Ns + "TestMethod").Single().SetAttributeValue("name", "Other"); break;
                            case "wrong-suite": document.Descendants(Ns + "TestMethod").Single().SetAttributeValue("className", "Attacker.Safety"); break;
                            default: throw new InvalidOperationException(scenario);
                        }
                    }); return;
            }
            Save();
        }
        public void Dispose()
        {
            if (Directory.Exists(directory + "-link")) Directory.Delete(directory + "-link");
            Directory.Delete(directory, recursive: true);
        }
    }
}
