using System.Text.Json;

namespace Ace.Quality.Gates;

internal static class DeliveryPolicy
{
    internal sealed record SourcePolicy(bool Preview = false, bool AllowCurrent = false, string CurrentRun = "");

    internal static void CheckProducer(JsonElement run, string repository, SourcePolicy policy)
    {
        SameRepository(run, repository);
        var workflow = policy.Preview ? "Test-PullRequest" : "Publish-Development";
        Require(run.GetProperty("path").GetString() == $".github/workflows/{workflow}.yaml", "Unexpected producer workflow");
        Require(run.GetProperty("event").GetString() == (policy.Preview ? "pull_request" : "push"), "Unexpected source event");
        if (!policy.Preview) Require(run.GetProperty("head_branch").GetString() == "main", "Source must be main");
        var current = !policy.Preview && policy.AllowCurrent && run.GetProperty("id").ToString() == policy.CurrentRun
            && run.GetProperty("conclusion").ValueKind == JsonValueKind.Null;
        Require(run.GetProperty("conclusion").GetString() == "success" || current, "Producer has not passed qualification");
    }

    internal static void CheckPullRequest(JsonElement run, JsonElement pr, string number, string repository)
    {
        Require(number.All(char.IsAsciiDigit) && number.Length > 0, "Invalid PR number");
        Require(pr.GetProperty("number").ToString() == number && pr.GetProperty("state").GetString() == "open", "PR is not open");
        Require(pr.GetProperty("head").GetProperty("repo").GetProperty("full_name").GetString() == repository, "Fork previews require a separate trust policy");
        Require(pr.GetProperty("head").GetProperty("sha").GetString() == run.GetProperty("head_sha").GetString(), "Stale PR candidate");
        Require(run.GetProperty("pull_requests").EnumerateArray().Any(p => p.GetProperty("number").ToString() == number), "Producer belongs to another PR");
    }

    internal static string? EvidenceStage(string stage, string operation) => (stage, operation) switch
    {
        ("development", "publish") or ("pull-request", "preview") => null,
        ("development", "test") or ("staging", "promote") => "development",
        ("production", "promote") => "staging",
        ("production", "restore") or ("production", "test") => "production",
        _ => throw new InvalidDataException("Unsupported delivery stage/operation")
    };

    internal static void CheckEvidence(JsonElement run, JsonElement receipt, JsonElement producer,
        string repository, string stage, string checksum)
    {
        SameRepository(run, repository);
        Require(run.GetProperty("head_branch").GetString() == "main" && run.GetProperty("conclusion").GetString() == "success", "Evidence run did not succeed on main");
        var paths = stage switch
        {
            "development" => new[] { "Publish-Development" },
            "staging" => new[] { "Promote-Staging" },
            "production" => new[] { "Promote-Production", "Restore-Production" },
            _ => throw new InvalidDataException("Unexpected evidence stage")
        };
        Require(paths.Any(p => run.GetProperty("path").GetString() == $".github/workflows/{p}.yaml"), "Unexpected evidence workflow");
        Require(run.GetProperty("event").GetString() == (stage == "development" ? "push" : "workflow_dispatch"), "Unexpected evidence event");
        foreach (var (key, expected) in new[] { ("repository", repository), ("stage", stage), ("archiveSha256", checksum),
            ("sourceRun", producer.GetProperty("id").ToString()), ("sourceAttempt", producer.GetProperty("run_attempt").ToString()),
            ("sourceCommit", producer.GetProperty("head_sha").GetString()!), ("runId", run.GetProperty("id").ToString()),
            ("runAttempt", run.GetProperty("run_attempt").ToString()) })
            Require(receipt.GetProperty(key).GetString() == expected, "Evidence does not identify this tested release: " + key);
    }

    internal static void CheckFiles(JsonElement producer, string checksum)
    {
        var stage = Required("DELIVERY_STAGE");
        var operation = Required("DELIVERY_OPERATION");
        if (stage == "pull-request")
        {
            using var pr = JsonDocument.Parse(File.ReadAllText("pull-request.json"));
            CheckPullRequest(producer, pr.RootElement, Required("PR_NUMBER"), Required("GITHUB_REPOSITORY"));
        }
        var evidenceStage = EvidenceStage(stage, operation);
        if (evidenceStage is null) return;
        using var run = JsonDocument.Parse(File.ReadAllText("evidence-run.json"));
        using var receipt = JsonDocument.Parse(File.ReadAllText("evidence/receipt.json"));
        CheckEvidence(run.RootElement, receipt.RootElement, producer, Required("GITHUB_REPOSITORY"), evidenceStage, checksum);
    }

    internal static int WriteReceipt()
    {
        var source = JsonSerializer.Deserialize<CrmRelease.Identity>(File.ReadAllText("verified-crm/release.json"))!;
        var receipt = new
        {
            repository = Required("GITHUB_REPOSITORY"), stage = Required("DELIVERY_STAGE"),
            archiveSha256 = Required("EXPECTED_RELEASE_SHA256"), sourceRun = source.ProducerRun,
            sourceAttempt = source.ProducerAttempt, sourceCommit = source.SourceCommit,
            runId = Required("GITHUB_RUN_ID"), runAttempt = Required("GITHUB_RUN_ATTEMPT"),
            siteUrl = Required("DELIVERY_SITE_URL").TrimEnd('/'),
            apiUrl = Environment.GetEnvironmentVariable("DELIVERY_API_URL")?.TrimEnd('/')
        };
        Directory.CreateDirectory("receipt");
        File.WriteAllText("receipt/receipt.json", JsonSerializer.Serialize(receipt));
        if (File.Exists("deployment-config.json")) File.Copy("deployment-config.json", "receipt/deployment-config.json", true);
        return 0;
    }

    private static void SameRepository(JsonElement run, string repository)
    {
        Require(run.GetProperty("repository").GetProperty("full_name").GetString() == repository
            && run.GetProperty("head_repository").GetProperty("full_name").GetString() == repository, "Foreign repository");
    }
    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidDataException("Missing " + name);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
