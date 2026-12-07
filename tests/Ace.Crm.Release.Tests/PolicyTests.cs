using System.Text.Json;
using System.Text.Json.Nodes;
using Ace.Quality.Gates;

internal static class PolicyTests
{
    internal static void Run()
    {
        var producer = Run("Publish-Development", "push", 123);
        DeliveryPolicy.CheckProducer(Element(producer), "Acestus/ace", new());
        producer["conclusion"] = null;
        Reject("unfinished producer", () => DeliveryPolicy.CheckProducer(Element(producer), "Acestus/ace", new()));
        DeliveryPolicy.CheckProducer(Element(producer), "Acestus/ace", new(AllowCurrent: true, CurrentRun: "123"));
        Reject("unrelated in-progress producer", () => DeliveryPolicy.CheckProducer(Element(producer), "Acestus/ace", new(AllowCurrent: true, CurrentRun: "999")));
        producer["conclusion"] = "success";
        foreach (var pair in new[] { ("production", "publish"), ("staging", "restore"), ("production", "preview") })
            Reject("stage bypass", () => DeliveryPolicy.EvidenceStage(pair.Item1, pair.Item2));
        if (DeliveryPolicy.EvidenceStage("production", "promote") != "staging"
            || DeliveryPolicy.EvidenceStage("production", "restore") != "production") throw new Exception("Wrong promotion gate");
        var evidence = Run("Promote-Staging", "workflow_dispatch", 456);
        var receipt = new JsonObject
        {
            ["repository"] = "Acestus/ace", ["stage"] = "staging", ["archiveSha256"] = new string('a', 64),
            ["sourceRun"] = "123", ["sourceAttempt"] = "1", ["sourceCommit"] = "abc",
            ["runId"] = "456", ["runAttempt"] = "1"
        };
        Check();
        foreach (var key in new[] { "repository", "stage", "archiveSha256", "sourceRun", "sourceAttempt", "sourceCommit", "runId", "runAttempt" })
        {
            var original = receipt[key]!.GetValue<string>();
            receipt[key] = "wrong";
            Reject("mismatched receipt " + key, Check);
            receipt[key] = original;
        }
        evidence["path"] = ".github/workflows/Test-Production.yaml";
        Reject("test run cannot substitute for promotion", Check);
        var preview = Run("Test-PullRequest", "pull_request", 999);
        preview["pull_requests"] = new JsonArray(new JsonObject { ["number"] = 42 });
        var pr = new JsonObject { ["number"] = 42, ["state"] = "open", ["head"] = new JsonObject {
            ["sha"] = "abc", ["repo"] = new JsonObject { ["full_name"] = "Acestus/ace" } } };
        DeliveryPolicy.CheckProducer(Element(preview), "Acestus/ace", new(Preview: true));
        DeliveryPolicy.CheckPullRequest(Element(preview), Element(pr), "42", "Acestus/ace");
        pr["head"]!["sha"] = "stale";
        Reject("stale PR", () => DeliveryPolicy.CheckPullRequest(Element(preview), Element(pr), "42", "Acestus/ace"));
        Console.WriteLine("PASS promotion, restore, current-run and PR policy tests");
        void Check() => DeliveryPolicy.CheckEvidence(Element(evidence), Element(receipt), Element(producer), "Acestus/ace", "staging", new string('a', 64));
    }

    private static JsonObject Run(string workflow, string eventName, int id) => new()
    {
        ["repository"] = new JsonObject { ["full_name"] = "Acestus/ace" },
        ["head_repository"] = new JsonObject { ["full_name"] = "Acestus/ace" },
        ["head_branch"] = "main", ["head_sha"] = "abc", ["event"] = eventName,
        ["path"] = $".github/workflows/{workflow}.yaml", ["conclusion"] = "success", ["id"] = id, ["run_attempt"] = 1
    };
    private static JsonElement Element(JsonNode node) => JsonSerializer.SerializeToElement(node);
    private static void Reject(string name, Action check)
    {
        try { check(); }
        catch (InvalidDataException) { Console.WriteLine("PASS rejected " + name); return; }
        throw new Exception("Accepted invalid policy: " + name);
    }
}
