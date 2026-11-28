using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;

namespace Ace.Tools.Cli;

internal static class BackupCommands
{
    private const string DigestKey = "backup_sha256";
    private const string RehydratedSuffix = ".rehydrated";
    private const string Prefix = "backups/";
    private const int MaxCommittedBlocks = 50_000;
    private const int BlockSize = 64 * 1024 * 1024;

    public static void PrintHelp(TextWriter output)
    {
        output.WriteLine("backup mac-sd [mount-path]");
        output.WriteLine("backup snapshot-sd <output.tar.gz> [mount-path]");
        output.WriteLine("backup nextcloud [--local]");
        output.WriteLine("backup upload <mac-sd|nextcloud> <snapshot.tar.gz>");
        output.WriteLine("backup list <mac-sd|nextcloud>");
        output.WriteLine("backup show <mac-sd|nextcloud> <blob>");
        output.WriteLine("backup rehydrate <mac-sd|nextcloud> <blob>");
        output.WriteLine("backup download <mac-sd|nextcloud> <blob> <output.tar.gz>");
        output.WriteLine("Set ACE_BACKUP_STORAGE_ACCOUNT. See docs/cli/nextcloud-and-backups.md for authentication.");
    }

    public static async Task<int> RunAsync(
        string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        try
        {
            switch (args)
            {
                case ["mac-sd"] or ["mac-sd", _]:
                    var mount = SdMount(args.Length == 2 ? args[1] : null);
                    var container = Connect("mac-sd");
                    await container.GetPropertiesAsync(cancellationToken: cancellationToken);
                    var target = container.GetBlockBlobClient($"{Prefix}{DateTimeOffset.UtcNow:yyyyMMddTHHmmssZ}-{Guid.NewGuid():N}.tar.gz");
                    await ArchiveSdAsync(target, mount, output, error, cancellationToken);
                    break;
                case ["snapshot-sd", _] or ["snapshot-sd", _, _]:
                    mount = SdMount(args.Length == 3 ? args[2] : null);
                    await BackupFiles.WriteNewAsync(args[1], path => CaptureSdAsync(mount, path, error, cancellationToken));
                    output.WriteLine(Path.GetFullPath(args[1]));
                    break;
                case ["nextcloud"] or ["nextcloud", "--local"]:
                    container = Connect("nextcloud");
                    await container.GetPropertiesAsync(cancellationToken: cancellationToken);
                    var stagingRoot = Environment.GetEnvironmentVariable("ACE_BACKUP_STAGING_DIR") ?? Path.GetTempPath();
                    var stage = BackupFiles.CreatePrivateDirectory(stagingRoot);
                    try
                    {
                        var path = Path.Combine(stage.FullName, "snapshot.tar.gz");
                        await NextcloudCommands.CaptureSnapshotAsync(args.Length == 2, path, error, cancellationToken);
                        await UploadAsync(container, path, output, cancellationToken);
                    }
                    finally
                    {
                        stage.Delete(recursive: true);
                    }
                    break;
                case ["upload", var source, var file]:
                    await UploadAsync(Connect(source), Path.GetFullPath(file), output, cancellationToken);
                    break;
                case ["list", var source]:
                    container = Connect(source);
                    await foreach (var item in container.GetBlobsAsync(cancellationToken: cancellationToken))
                        output.WriteLine($"{item.Name}\t{item.Properties.AccessTier}\t{item.Properties.ContentLength}");
                    break;
                case ["show", var source, var blob]:
                    var client = GetBlob(source, blob);
                    BlobProperties properties = await client.GetPropertiesAsync(cancellationToken: cancellationToken);
                    output.WriteLine($"Blob       {client.Name}");
                    output.WriteLine($"Tier       {properties.AccessTier}");
                    output.WriteLine($"Bytes      {properties.ContentLength}");
                    output.WriteLine($"Modified   {properties.LastModified:O}");
                    output.WriteLine($"SHA-256    {ReadDigest(properties)}");
                    if (properties.CopyStatus != default)
                        output.WriteLine($"Copy       {properties.CopyStatus}");
                    if (properties.ArchiveStatus is { } status)
                        output.WriteLine($"Archive    {status}");
                    break;
                case ["rehydrate", var source, var blob]:
                    await RehydrateAsync(GetBlob(source, blob), output, cancellationToken);
                    break;
                case ["download", var source, var blob, var file]:
                    await DownloadAsync(GetBlob(source, blob), file, cancellationToken);
                    output.WriteLine(Path.GetFullPath(file));
                    break;
                default:
                    PrintHelp(error);
                    return 2;
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception
            or System.Xml.XmlException or RequestFailedException or AuthenticationFailedException)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static async Task ArchiveSdAsync(
        BlockBlobClient blob, string mount, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var originalDevice = await ReadSdDeviceAsync(mount, cancellationToken);
        var blockIds = new List<string>();
        var buffer = new byte[BlockSize];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long length = 0;

        await ReadSdArchiveAsync(mount, async stream =>
        {
            int count;
            while ((count = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken)) > 0)
            {
                if (blockIds.Count == MaxCommittedBlocks)
                    throw new IOException("The SD archive exceeded the Azure block limit.");

                var id = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{blockIds.Count:D8}"));
                using var block = new MemoryStream(buffer, 0, count, writable: false);
                await blob.StageBlockAsync(id, block, new BlockBlobStageBlockOptions
                {
                    TransferValidation = new UploadTransferValidationOptions { ChecksumAlgorithm = StorageChecksumAlgorithm.StorageCrc64 }
                }, cancellationToken);
                blockIds.Add(id);
                hash.AppendData(buffer, 0, count);
                length += count;
            }
        }, error, cancellationToken);

        if (originalDevice != await ReadSdDeviceAsync(mount, cancellationToken))
            throw new IOException("The SD card changed while the snapshot was being created.");
        if (length == 0)
            throw new IOException("The SD archive is empty.");

        // Only commit after tar exits successfully and the source is still the same mounted device.
        var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
        await blob.CommitBlockListAsync(blockIds, new CommitBlockListOptions
        {
            AccessTier = AccessTier.Archive,
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/gzip" },
            Metadata = new Dictionary<string, string> { [DigestKey] = digest }
        }, cancellationToken);
        await VerifyArchiveAsync(blob, length, digest, output, cancellationToken);
    }

    private static string SdMount(string? mount)
    {
        if (!OperatingSystem.IsMacOS())
            throw new IOException("Run the SD card commands on the Mac with the mounted card.");

        var path = mount ?? Environment.GetEnvironmentVariable("ACE_BACKUP_SD_MOUNT") ?? "/Volumes/media01";
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static async Task CaptureSdAsync(
        string mount, string outputFile, TextWriter error, CancellationToken cancellationToken)
    {
        var originalDevice = await ReadSdDeviceAsync(mount, cancellationToken);

        // Check device numbers so a symlinked staging path cannot recurse into the card.
        var devices = await LocalCommandRunner.RunCaptureAsync(
            "stat", ["-Lf", "%d", mount, Path.GetDirectoryName(outputFile)!], cancellationToken);
        var deviceIds = devices.Stdout.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (devices.ExitCode != 0 || deviceIds.Length != 2)
            throw new IOException($"Cannot check the backup staging filesystem. {devices.Stderr.Trim()}");
        if (deviceIds[0] == deviceIds[1])
            throw new IOException("Choose a snapshot output outside the SD card.");

        await using var file = new FileStream(outputFile, FileMode.CreateNew, FileAccess.Write);
        await ReadSdArchiveAsync(mount, stream => stream.CopyToAsync(file, cancellationToken), error, cancellationToken);
        if (originalDevice != await ReadSdDeviceAsync(mount, cancellationToken))
            throw new IOException("The SD card changed while the snapshot was being created.");
        if (file.Length == 0)
            throw new IOException("The SD archive is empty.");
    }

    private static Task ReadSdArchiveAsync(
        string mount, Func<Stream, Task> read, TextWriter error, CancellationToken cancellationToken) =>
        BackupFiles.ReadCommandAsync("tar", ["-czf", "-", "-C", mount, "."], read, error, cancellationToken);

    private static async Task<(string Device, string Volume)> ReadSdDeviceAsync(string mount, CancellationToken cancellationToken)
    {
        var result = await LocalCommandRunner.RunCaptureAsync("diskutil", ["info", "-plist", mount], cancellationToken);
        if (result.ExitCode != 0)
            throw new IOException($"Cannot identify the mounted SD card at {mount}. {result.Stderr.Trim()}");
        var elements = XDocument.Parse(result.Stdout).Root?.Element("dict")?.Elements().ToArray() ?? [];
        XElement? Read(string key) => elements.FirstOrDefault(element => element.Name == "key" && element.Value == key)
            ?.ElementsAfterSelf().FirstOrDefault();

        if (Read("MountPoint")?.Value != mount || Read("RemovableMedia")?.Name != "true" ||
            Read("DeviceIdentifier") is not { Value.Length: > 0 } device)
            throw new IOException($"Expected a mounted removable volume at {mount}.");
        return (device.Value, Read("VolumeUUID")?.Value ?? "");
    }

    private static async Task UploadAsync(
        BlobContainerClient container, string file, TextWriter output, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(file);
        var length = stream.Length;
        if (length == 0)
            throw new IOException("The snapshot is empty.");

        var digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        stream.Position = 0;
        var blob = container.GetBlobClient($"{Prefix}{digest}.tar.gz");
        try
        {
            if (!(await blob.ExistsAsync(cancellationToken)).Value)
            {
                await blob.UploadAsync(stream, new BlobUploadOptions
                {
                    AccessTier = AccessTier.Archive,
                    Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
                    HttpHeaders = new BlobHttpHeaders { ContentType = "application/gzip" },
                    Metadata = new Dictionary<string, string> { [DigestKey] = digest },
                    TransferOptions = new StorageTransferOptions { MaximumTransferSize = BlockSize, MaximumConcurrency = 2 },
                    TransferValidation = new UploadTransferValidationOptions { ChecksumAlgorithm = StorageChecksumAlgorithm.StorageCrc64 }
                }, cancellationToken);
            }
        }
        catch (RequestFailedException ex) when (ex.ErrorCode is "BlobAlreadyExists" or "ConditionNotMet")
        {
            // A competing upload can have committed the same snapshot.
        }
        await VerifyArchiveAsync(blob, length, digest, output, cancellationToken);
    }

    private static async Task VerifyArchiveAsync(
        BlobBaseClient blob, long length, string digest, TextWriter output, CancellationToken cancellationToken)
    {
        BlobProperties stored = await blob.GetPropertiesAsync(cancellationToken: cancellationToken);
        if (stored.AccessTier != AccessTier.Archive || stored.ContentLength != length ||
            ReadDigest(stored) != digest)
            throw new IOException($"Azure could not verify the Archive tier, length, and SHA-256 metadata for {blob.Name}.");

        output.WriteLine($"Archived {blob.BlobContainerName}/{blob.Name} ({length} bytes)");
    }

    private static async Task RehydrateAsync(BlobClient blob, TextWriter output, CancellationToken cancellationToken)
    {
        BlobProperties source = await blob.GetPropertiesAsync(cancellationToken: cancellationToken);
        if (source.AccessTier != AccessTier.Archive)
            throw new IOException("Specify the original Archive-tier blob.");

        var destination = blob.GetParentBlobContainerClient().GetBlobClient(blob.Name + RehydratedSuffix);
        await destination.StartCopyFromUriAsync(blob.Uri, new BlobCopyFromUriOptions
        {
            AccessTier = AccessTier.Hot,
            RehydratePriority = RehydratePriority.Standard,
            SourceConditions = new BlobRequestConditions { IfMatch = source.ETag },
            DestinationConditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
        }, cancellationToken);
        output.WriteLine($"Rehydration requested. Check backup show for {destination.Name} before downloading.");
    }

    private static async Task DownloadAsync(BlobClient blob, string file, CancellationToken cancellationToken)
    {
        BlobProperties stored = await blob.GetPropertiesAsync(cancellationToken: cancellationToken);
        if (stored.AccessTier == AccessTier.Archive || (stored.CopyStatus != default && stored.CopyStatus != CopyStatus.Success))
            throw new IOException("The blob is offline or its copy has not succeeded. Rehydrate it and check the copy status.");
        var expected = ReadDigest(stored);
        if (expected is not null && !Regex.IsMatch(expected, @"\A[0-9a-f]{64}\z"))
            throw new IOException("The blob has invalid SHA-256 metadata.");

        await BackupFiles.WriteNewAsync(file, async path =>
        {
            await blob.DownloadToAsync(path, new BlobDownloadToOptions
            {
                Conditions = new BlobRequestConditions { IfMatch = stored.ETag }
            }, cancellationToken);
            await using var stream = File.OpenRead(path);
            if (stream.Length != stored.ContentLength)
                throw new IOException("Download failed length verification.");
            if (expected is not null)
            {
                var digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
                if (digest != expected)
                    throw new IOException("Download failed SHA-256 verification.");
            }
            else if (stored.ContentHash is { Length: 16 } md5)
            {
                var digest = await MD5.HashDataAsync(stream, cancellationToken);
                if (!md5.AsSpan().SequenceEqual(digest))
                    throw new IOException("Download failed legacy Content-MD5 verification.");
            }
        });
    }

    private static string? ReadDigest(BlobProperties properties) =>
        properties.Metadata.TryGetValue(DigestKey, out var digest) ? digest : null;

    private static BlobClient GetBlob(string source, string blob)
    {
        if (string.IsNullOrWhiteSpace(blob) || blob.Split('/').Any(segment => segment is "" or "." or "..") ||
            blob.Any(char.IsControl))
            throw new ArgumentException("Specify a blob name from backup list.");
        return Connect(source).GetBlobClient(blob);
    }

    private static BlobContainerClient Connect(string source)
    {
        var container = source switch
        {
            "mac-sd" => "media01",
            "nextcloud" => "nextcloud",
            _ => throw new ArgumentException("The backup source must be mac-sd or nextcloud.")
        };
        var account = Environment.GetEnvironmentVariable("ACE_BACKUP_STORAGE_ACCOUNT");
        if (account is null || !Regex.IsMatch(account, @"\A[a-z0-9]{3,24}\z"))
            throw new ArgumentException("Set ACE_BACKUP_STORAGE_ACCOUNT to the Azure storage account name.");

        var auth = Environment.GetEnvironmentVariable("ACE_BACKUP_AUTH") ?? "managed-identity";
        TokenCredential credential = auth switch
        {
            "managed-identity" => new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedResourceId(
                new ResourceIdentifier(Environment.GetEnvironmentVariable("ACE_BACKUP_IDENTITY_RESOURCE_ID") ??
                    throw new ArgumentException("Set ACE_BACKUP_IDENTITY_RESOURCE_ID to the user-assigned identity resource ID.")))),
            "workload-identity" => new WorkloadIdentityCredential(),
            "azure-cli" => new AzureCliCredential(),
            _ => throw new ArgumentException("ACE_BACKUP_AUTH must be managed-identity, workload-identity, or azure-cli.")
        };
        return new BlobContainerClient(new Uri($"https://{account}.blob.core.windows.net/{container}"), credential);
    }
}
