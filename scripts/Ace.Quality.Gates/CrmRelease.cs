using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ace.Quality.Gates;

// Candidate data is inspected in an unprivileged job; candidate code is never executed here.
internal static class CrmRelease
{
    internal sealed record Identity(string Repository, string SourceCommit, string ProducerRun, string ProducerAttempt);
    internal sealed record FileRecord(string Path, long Bytes, string Sha256);
    private const long MaxBytes = 250_000_000;
    private const int MaxFiles = 10_000;

    internal static void Package(string site, string api, string output)
    {
        var identity = new Identity(Required("GITHUB_REPOSITORY"), Environment.GetEnvironmentVariable("RELEASE_SOURCE_SHA") ?? Required("GITHUB_SHA"),
            Required("GITHUB_RUN_ID"), Required("GITHUB_RUN_ATTEMPT"));
        var metadata = JsonSerializer.SerializeToUtf8Bytes(identity);
        File.WriteAllBytes(Path.Combine(api, "release.json"), metadata);
        var files = ReadDirectory(site, "site/");
        // Configuration is bound at deployment; application bytes are built only once.
        files["site/crm-config.js"] = System.Text.Encoding.UTF8.GetBytes("// Deployment supplies the API endpoint.\n");
        files["release.json"] = metadata;
        files["site/release.json"] = metadata;
        files["api.zip"] = ZipDirectory(api);
        files["inventory.json"] = JsonSerializer.SerializeToUtf8Bytes(files.Select(
            p => new FileRecord(p.Key, p.Value.LongLength, Hash(p.Value))).ToArray());
        CheckLayout(files);
        Directory.CreateDirectory(output);
        var archive = Path.Combine(output, "release.zip");
        File.WriteAllBytes(archive, ZipFiles(files));
        var checksum = Hash(File.ReadAllBytes(archive));
        File.WriteAllText(Path.Combine(output, "release.sha256"), checksum + "  release.zip\n");
        Console.WriteLine($"CRM release SHA-256: {checksum}");
        Summary($"CRM candidate: commit `{identity.SourceCommit}`, run `{identity.ProducerRun}`, attempt `{identity.ProducerAttempt}`; archive SHA-256 `{checksum}`.");
    }

    internal static Dictionary<string, byte[]> Verify(string archive, string producerJson, string checksum, string repository,
        DeliveryPolicy.SourcePolicy? policy = null)
    {
        Require(checksum.Length == 64 && checksum.All(c => char.IsAsciiHexDigitLower(c)), "Invalid SHA-256");
        Require(new FileInfo(archive).Length <= MaxBytes, "Archive exceeds size bound");
        var bytes = File.ReadAllBytes(archive);
        Require(Hash(bytes) == checksum, "Release archive digest mismatch");
        using var producer = JsonDocument.Parse(producerJson);
        DeliveryPolicy.CheckProducer(producer.RootElement, repository, policy ?? new());
        var files = ReadZip(bytes);
        CheckInventory(files);
        CheckIdentity(files, producer.RootElement, repository);
        CheckLayout(files);
        return files;
    }

    private static void CheckIdentity(Dictionary<string, byte[]> files, JsonElement producer, string repository)
    {
        var identity = JsonSerializer.Deserialize<Identity>(files["release.json"])
            ?? throw new InvalidDataException("Missing release identity");
        Require(identity.Repository == repository && identity.SourceCommit == producer.GetProperty("head_sha").GetString()
            && identity.ProducerRun == producer.GetProperty("id").ToString()
            && identity.ProducerAttempt == producer.GetProperty("run_attempt").ToString(), "Release identity mismatch");
        Require(files["site/release.json"].SequenceEqual(files["release.json"]), "Frontend identity mismatch");
    }

    private static void CheckLayout(Dictionary<string, byte[]> files)
    {
        foreach (var path in files.Keys)
            Require(path.StartsWith("site/", StringComparison.Ordinal)
                || path is "api.zip" or "release.json" or "inventory.json", "Unexpected release path");
        foreach (var path in new[] { "site/index.html", "site/crm.html", "site/crm-config.js", "site/staticwebapp.config.json", "api.zip" })
            Require(files.ContainsKey(path), $"Missing required file: {path}");
        Require(System.Text.Encoding.UTF8.GetString(files["site/crm-config.js"]) == "// Deployment supplies the API endpoint.\n",
            "Release must use the declared environment configuration template");
        var api = ReadZip(files["api.zip"]);
        Require(api.ContainsKey("host.json") && api.ContainsKey("release.json"), "Missing API runtime or identity");
        Require(api["release.json"].SequenceEqual(files["release.json"]), "API identity mismatch");
        Require(!files.Keys.Concat(api.Keys).Any(p => p.Split('/')[^1].Equals("local.settings.json", StringComparison.OrdinalIgnoreCase)),
            "Local development settings must not be published");
    }

    private static void CheckInventory(Dictionary<string, byte[]> files)
    {
        var inventory = JsonSerializer.Deserialize<FileRecord[]>(files["inventory.json"])
            ?? throw new InvalidDataException("Missing inventory");
        Require(inventory.Length == files.Count - 1, "Incomplete inventory");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in inventory)
        {
            Require(item.Path != "inventory.json" && seen.Add(item.Path) && files.ContainsKey(item.Path),
                "Duplicate or missing inventory file");
            var content = files[item.Path];
            Require(item.Bytes == content.LongLength && item.Sha256 == Hash(content), "Inventory digest mismatch");
        }
    }

    private static Dictionary<string, byte[]> ReadZip(byte[] bytes)
    {
        using var input = new MemoryStream(bytes, writable: false);
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        Require(zip.Entries.Count <= MaxFiles, "Too many archive entries");
        long total = 0;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            ValidatePath(entry.FullName);
            var mode = (entry.ExternalAttributes >> 16) & 0xF000;
            Require(mode is 0 or 0x8000, "Archive entry is not a regular file");
            Require(entry.Length >= 0 && entry.Length <= MaxBytes - total, "Expanded archive exceeds size bound");
            total += entry.Length;
            using var stream = entry.Open();
            var content = new byte[checked((int)entry.Length)];
            stream.ReadExactly(content);
            Require(stream.ReadByte() == -1, "Archive length mismatch");
            Require(files.TryAdd(entry.FullName, content), "Duplicate archive path");
        }
        return files;
    }

    private static void ValidatePath(string path)
    {
        Require(!string.IsNullOrEmpty(path) && !path.Contains('\\') && !path.Contains(':')
            && !path.Any(char.IsControl) && path.Split('/').All(p => p is not "" and not "." and not ".."),
            "Unsafe archive path");
    }

    internal static void Extract(Dictionary<string, byte[]> files, string destination)
    {
        Require(!Directory.Exists(destination), "Extraction destination already exists");
        Directory.CreateDirectory(destination);
        foreach (var (path, bytes) in files)
        {
            ValidatePath(path);
            var target = Path.Combine(destination, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }
    }

    private static Dictionary<string, byte[]> ReadDirectory(string root, string prefix = "")
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Require(Directory.Exists(root), $"Missing output directory {root}");
        ReadTree(new DirectoryInfo(root), "");
        return files;

        void ReadTree(DirectoryInfo directory, string relative)
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                Require(!entry.Attributes.HasFlag(FileAttributes.ReparsePoint), "Refusing package symlink");
                var path = relative + entry.Name;
                if (entry is DirectoryInfo child) ReadTree(child, path + "/");
                else if (!path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                {
                    Require(!entry.Name.Equals("local.settings.json", StringComparison.OrdinalIgnoreCase),
                        "Refusing local settings in release");
                    files.Add(prefix + path, File.ReadAllBytes(entry.FullName));
                }
            }
        }
    }

    private static byte[] ZipDirectory(string root) => ZipFiles(ReadDirectory(root));

    private static byte[] ZipFiles(Dictionary<string, byte[]> files)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            foreach (var (path, bytes) in files.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                ValidatePath(path);
                using var stream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        return output.ToArray();
    }

    internal static int Run(string command)
    {
        try
        {
            if (command == "crm-package") Package("web/wwwroot", "artifacts/crm-api", "artifacts/crm-release");
            else
            {
                var producerJson = File.ReadAllText("producer.json");
                var checksum = Required("EXPECTED_RELEASE_SHA256");
                var policy = new DeliveryPolicy.SourcePolicy(Required("DELIVERY_STAGE") == "pull-request",
                    Required("DELIVERY_OPERATION") == "publish", Environment.GetEnvironmentVariable("GITHUB_RUN_ID") ?? "");
                var files = Verify("retained/release.zip", producerJson, checksum, Required("GITHUB_REPOSITORY"), policy);
                using var producer = JsonDocument.Parse(producerJson);
                DeliveryPolicy.CheckFiles(producer.RootElement, checksum);
                Extract(files, "verified-crm");
                Console.WriteLine("Verified producer, release pair, archive and complete file inventory before Azure authentication.");
            }
            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    internal static int Configure()
    {
        var api = Required("CRM_API_BASE").TrimEnd('/');
        Require(Uri.TryCreate(api, UriKind.Absolute, out var uri) && uri.Scheme == "https", "API endpoint must use HTTPS");
        var site = "verified-crm/site";
        var config = $"window.ACE_CRM_API_BASE = {JsonSerializer.Serialize(api)};\n";
        Require(File.ReadAllText(Path.Combine(site, "crm-config.js")) == "// Deployment supplies the API endpoint.\n", "Unexpected configuration template");
        File.WriteAllText(Path.Combine(site, "crm-config.js"), config);
        var identity = new { api, configSha256 = Hash(System.Text.Encoding.UTF8.GetBytes(config)) };
        File.WriteAllText("deployment-config.json", JsonSerializer.Serialize(identity));
        return 0;
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidDataException($"Missing {name}");
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    private static void Summary(string message)
    {
        var path = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (!string.IsNullOrEmpty(path)) File.AppendAllText(path, message + "\n");
    }
}
