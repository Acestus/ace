using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ace.Quality.Gates;

var root = Path.Combine(Path.GetTempPath(), "crm-release-tests-" + Guid.NewGuid());
Directory.CreateDirectory(root);
try
{
    var producer = new JsonObjectFixture();
    var files = new Dictionary<string, byte[]>
    {
        ["site/index.html"] = Encoding.UTF8.GetBytes("<html>candidate</html>"),
        ["site/crm.html"] = Encoding.UTF8.GetBytes("<html>CRM</html>"),
        ["site/crm-config.js"] = Encoding.UTF8.GetBytes("// Deployment supplies the API endpoint.\n"),
        ["site/staticwebapp.config.json"] = Encoding.UTF8.GetBytes("{}"),
        ["api.zip"] = ApiZip("host.json")
    };
    var release = new CrmRelease.Identity("Acestus/ace", new string('a', 40), "123", "1");
    var metadata = JsonSerializer.SerializeToUtf8Bytes(release);
    files["api.zip"] = ApiZip("host.json", metadata);
    files["release.json"] = metadata;
    files["site/release.json"] = metadata;
    var valid = Archive(files);
    Accept("valid paired release", valid, producer.Json());
    Reject("wrong checksum", valid, producer.Json(), new string('0', 64));
    foreach (var key in new[] { "event", "head_branch", "path", "conclusion", "head_sha", "run_attempt", "id" })
        Reject("wrong producer " + key, valid, producer.Json(key, key == "id" || key == "run_attempt" ? "2" : "wrong"));
    Reject("foreign repository", valid, producer.Json("repository", "foreign"));
    Reject("foreign head repository", valid, producer.Json("head_repository", "foreign"));
    var changed = new Dictionary<string, byte[]>(files) { ["site/index.html"] = Encoding.UTF8.GetBytes("tampered") };
    Reject("inventory digest mismatch", Archive(changed, inventoryFiles: files), producer.Json());
    Reject("missing inventory file", Archive(files.Where(p => p.Key != "site/index.html").ToDictionary(), inventoryFiles: files), producer.Json());
    foreach (var path in new[] { "../escape", "/absolute", "site/../escape", "site\\escape", "site//alias", "site/./alias", "extra.txt" })
        Reject("unsafe or unexpected path " + path, Archive(new(files) { [path] = [1] }), producer.Json());
    Reject("duplicate archive entry", Archive(files, duplicate: "site/index.html"), producer.Json());
    Reject("symlink", Archive(files, symlink: "site/index.html"), producer.Json());
    Reject("unsafe nested API archive", Archive(new(files) { ["api.zip"] = ApiZip("../escape") }), producer.Json());
    Reject("frontend identity mismatch", Archive(new(files) { ["site/release.json"] = Encoding.UTF8.GetBytes("{}") }), producer.Json());
    Reject("missing frontend", Archive(files.Where(p => p.Key != "site/index.html").ToDictionary()), producer.Json());
    Reject("missing frontend API configuration", Archive(files.Where(p => p.Key != "site/crm-config.js").ToDictionary()), producer.Json());
    Reject("local settings in frontend", Archive(new(files) { ["site/local.settings.json"] = [123, 125] }), producer.Json());
    await SmokeTests.RunAsync(release);
    PolicyTests.Run();
    var site = Path.Combine(root, "site");
    var api = Path.Combine(root, "api");
    Directory.CreateDirectory(site);
    Directory.CreateDirectory(api);
    foreach (var (path, content) in files.Where(p => p.Key.StartsWith("site/")))
        File.WriteAllBytes(Path.Combine(site, path[5..]), content);
    File.WriteAllText(Path.Combine(api, "host.json"), "{}");
    Environment.SetEnvironmentVariable("GITHUB_REPOSITORY", release.Repository);
    Environment.SetEnvironmentVariable("GITHUB_SHA", release.SourceCommit);
    Environment.SetEnvironmentVariable("GITHUB_RUN_ID", release.ProducerRun);
    Environment.SetEnvironmentVariable("GITHUB_RUN_ATTEMPT", release.ProducerAttempt);
    Environment.SetEnvironmentVariable("CRM_API_BASE", "https://api.test/api");
    Environment.SetEnvironmentVariable("GITHUB_STEP_SUMMARY", null);
    var output = Path.Combine(root, "package");
    CrmRelease.Package(site, api, output);
    Accept("packager/verifier round trip", File.ReadAllBytes(Path.Combine(output, "release.zip")), producer.Json());
    var configurationWork = Path.Combine(root, "configure-case");
    Directory.CreateDirectory(configurationWork);
    var originalDirectory = Directory.GetCurrentDirectory();
    var candidate = CrmRelease.Verify(Path.Combine(output, "release.zip"), producer.Json(),
        Hash(File.ReadAllBytes(Path.Combine(output, "release.zip"))), "Acestus/ace");
    CrmRelease.Extract(candidate, Path.Combine(configurationWork, "verified-crm"));
    try
    {
        Directory.SetCurrentDirectory(configurationWork);
        CrmRelease.Configure();
        foreach (var (path, bytes) in candidate.Where(p => p.Key != "site/crm-config.js"))
            if (!File.ReadAllBytes(Path.Combine("verified-crm", path)).SequenceEqual(bytes))
                throw new Exception("Configuration changed application bytes: " + path);
        var config = File.ReadAllText("verified-crm/site/crm-config.js");
        if (config != "window.ACE_CRM_API_BASE = \"https://api.test/api\";\n") throw new Exception("Wrong API binding");
        Console.WriteLine("PASS environment binding changes only the declared configuration file");
    }
    finally { Directory.SetCurrentDirectory(originalDirectory); }
    File.WriteAllText(Path.Combine(api, "local.settings.json"), "{}");
    try
    {
        CrmRelease.Package(site, api, output);
        throw new Exception("Packager accepted local development settings");
    }
    catch (InvalidDataException) { Console.WriteLine("PASS packager refuses local development settings"); }
    Console.WriteLine("All CRM release boundary tests passed.");

    void Accept(string name, byte[] bytes, string source)
    {
        var archive = Path.Combine(root, Guid.NewGuid() + ".zip");
        File.WriteAllBytes(archive, bytes);
        var verified = CrmRelease.Verify(archive, source, Hash(bytes), "Acestus/ace");
        var destination = Path.Combine(root, Guid.NewGuid().ToString());
        CrmRelease.Extract(verified, destination);
        if (!File.Exists(Path.Combine(destination, "api.zip"))) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    void Reject(string name, byte[] bytes, string source, string? digest = null)
    {
        var archive = Path.Combine(root, Guid.NewGuid() + ".zip");
        File.WriteAllBytes(archive, bytes);
        try { CrmRelease.Verify(archive, source, digest ?? Hash(bytes), "Acestus/ace"); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or KeyNotFoundException)
        { Console.WriteLine("PASS rejected " + name); return; }
        throw new Exception("Accepted invalid release: " + name);
    }
}
finally { Directory.Delete(root, recursive: true); }

static string Hash(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));

static byte[] ApiZip(string path, byte[]? metadata = null)
{
    using var bytes = new MemoryStream();
    using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
    {
        using (var stream = zip.CreateEntry(path).Open()) stream.Write([123, 125]);
        if (metadata is not null)
        {
            using var stream = zip.CreateEntry("release.json").Open();
            stream.Write(metadata);
        }
    }
    return bytes.ToArray();
}

static byte[] Archive(Dictionary<string, byte[]> files, Dictionary<string, byte[]>? inventoryFiles = null,
    string? duplicate = null, string? symlink = null)
{
    using var bytes = new MemoryStream();
    using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
    {
        foreach (var (path, content) in files) Write(path, content);
        Write("inventory.json", JsonSerializer.SerializeToUtf8Bytes((inventoryFiles ?? files)
            .Select(p => new CrmRelease.FileRecord(p.Key, p.Value.Length, Hash(p.Value))).ToArray()));
        if (duplicate is not null) Write(duplicate, files[duplicate]);
        void Write(string path, byte[] content)
        {
            var entry = zip.CreateEntry(path);
            if (path == symlink) entry.ExternalAttributes = 0xA1FF << 16;
            using var stream = entry.Open();
            stream.Write(content);
        }
    }
    return bytes.ToArray();
}

sealed class JsonObjectFixture
{
    public string Json(string? key = null, string? value = null)
    {
        var fields = new Dictionary<string, object>
        {
            ["repository"] = new { full_name = "Acestus/ace" },
            ["head_repository"] = new { full_name = "Acestus/ace" },
            ["event"] = "push", ["head_branch"] = "main", ["head_sha"] = new string('a', 40),
            ["path"] = ".github/workflows/Publish-Development.yaml", ["conclusion"] = "success",
            ["id"] = 123, ["run_attempt"] = 1
        };
        if (key is "repository" or "head_repository") fields[key] = new { full_name = value };
        else if (key is "id" or "run_attempt") fields[key] = int.Parse(value!);
        else if (key is not null) fields[key] = value!;
        return JsonSerializer.Serialize(fields);
    }
}
