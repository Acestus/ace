using System.Text;

namespace Ace.Tools.Cli;

internal static class QeepsakeMarkdownWriter
{
    private static readonly Dictionary<string, string> ChildFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Caroline"] = "caroline.md",
        ["Dominic"] = "dominic.md",
        ["Bartholomew"] = "bartholomew.md",
        ["Mary Ellen"] = "mary-ellen.md",
        ["William James"] = "william-james.md",
        ["Abigail"] = "abigail.md"
    };

    internal static IReadOnlyList<string> ChildNames => ChildFiles.Keys.ToArray();

    internal sealed record Plan(string Path, string Original, string Updated, string? PhotoSource, string? PhotoPath);

    internal static Plan Prepare(
        string repositoryRoot,
        string child,
        string questionId,
        string questionDate,
        string question,
        string response,
        DateOnly entryDate,
        string? title,
        string? photoSource)
    {
        if (!ChildFiles.TryGetValue(child, out var filename))
        {
            throw new InvalidOperationException($"No Markdown journal is configured for {child}.");
        }

        var path = Path.Combine(Path.GetFullPath(repositoryRoot), "qeepsake", filename);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Child's Markdown journal was not found.", path);
        }

        var original = File.ReadAllText(path);
        if (!original.StartsWith($"# {child}\n", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unexpected journal title in {path}.");
        }

        var marker = $"<!-- qeepsake-question-id: {questionId} -->";
        if (original.Contains(marker, StringComparison.Ordinal) ||
            (original.Contains(question, StringComparison.Ordinal) &&
             original.Contains($"Qeepsake question ({questionDate})", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("This question already appears in the Markdown journal.");
        }

        var heading = string.IsNullOrWhiteSpace(title) ? question : title.Trim();
        if (heading.Contains('\n') || heading.Contains('\r'))
        {
            throw new InvalidOperationException("The Markdown title must be one line.");
        }

        var entry = new StringBuilder()
            .Append("## ").Append(entryDate.ToString("yyyy-MM-dd")).Append(" — ").AppendLine(heading)
            .AppendLine()
            .AppendLine(marker)
            .Append("**Qeepsake question (").Append(questionDate).Append("):** ").AppendLine(question)
            .AppendLine()
            .AppendLine(response.Trim())
            .AppendLine();

        string? photoPath = null;
        if (!string.IsNullOrWhiteSpace(photoSource))
        {
            photoSource = Path.GetFullPath(photoSource);
            if (!File.Exists(photoSource) || new FileInfo(photoSource).Length == 0)
            {
                throw new FileNotFoundException("Photo is missing or empty.", photoSource);
            }
            var extension = Path.GetExtension(photoSource).ToLowerInvariant();
            if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".heic"))
            {
                throw new InvalidOperationException("Photo must be a JPEG, PNG, WebP, GIF, or HEIC image.");
            }
            var childSlug = Path.GetFileNameWithoutExtension(filename);
            var photoFilename = $"{entryDate:yyyy-MM-dd}-{questionId}{extension}";
            photoPath = Path.Combine(Path.GetDirectoryName(path)!, "photos", childSlug, photoFilename);
            if (File.Exists(photoPath))
            {
                throw new InvalidOperationException($"Photo destination already exists: {photoPath}.");
            }
            entry.Append("![Photo for ").Append(child).Append("](")
                .Append("photos/").Append(childSlug).Append('/').Append(photoFilename).AppendLine(")")
                .AppendLine();
        }

        var titleEnd = original.IndexOf('\n');
        var body = original[(titleEnd + 1)..].TrimStart('\r', '\n');
        var entryText = entry.ToString().TrimEnd('\r', '\n');
        var updated = original[..(titleEnd + 1)] + "\n" + entryText + "\n" +
            (body.Length == 0 ? "" : "\n" + body);
        return new Plan(path, original, updated, photoSource, photoPath);
    }

    internal static Plan PrepareReplacement(
        string repositoryRoot,
        string child,
        string questionId,
        string oldResponse,
        string newResponse)
    {
        if (!ChildFiles.TryGetValue(child, out var filename))
        {
            throw new InvalidOperationException($"No Markdown journal is configured for {child}.");
        }
        if (string.IsNullOrWhiteSpace(oldResponse) || string.IsNullOrWhiteSpace(newResponse) ||
            oldResponse == newResponse)
        {
            throw new InvalidOperationException("Old and new answers must be nonempty and different.");
        }
        var path = Path.Combine(Path.GetFullPath(repositoryRoot), "qeepsake", filename);
        var original = File.ReadAllText(path);
        var marker = $"<!-- qeepsake-question-id: {questionId} -->";
        var markerIndex = original.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0 || original.IndexOf(marker, markerIndex + marker.Length, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException("Expected exactly one matching Qeepsake question ID in Markdown.");
        }
        var nextHeading = original.IndexOf("\n## ", markerIndex + marker.Length, StringComparison.Ordinal);
        var end = nextHeading < 0 ? original.Length : nextHeading;
        var entry = original[markerIndex..end];
        var oldIndex = entry.IndexOf(oldResponse, StringComparison.Ordinal);
        if (oldIndex < 0 || entry.IndexOf(oldResponse, oldIndex + oldResponse.Length, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException("Expected exactly one copy of the old answer in the matching Markdown entry.");
        }
        var updated = original[..markerIndex] + entry[..oldIndex] + newResponse +
            entry[(oldIndex + oldResponse.Length)..] + original[end..];
        return new Plan(path, original, updated, null, null);
    }

    internal static void Save(Plan plan)
    {
        if (File.ReadAllText(plan.Path) != plan.Original)
        {
            throw new InvalidOperationException("The Markdown journal changed since preflight; no file was overwritten.");
        }

        var temp = plan.Path + ".tmp-" + Guid.NewGuid().ToString("N");
        var copiedPhoto = false;
        try
        {
            if (plan.PhotoSource is not null && plan.PhotoPath is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(plan.PhotoPath)!);
                File.Copy(plan.PhotoSource, plan.PhotoPath);
                copiedPhoto = true;
            }
            File.WriteAllText(temp, plan.Updated, new UTF8Encoding(false));
            File.Move(temp, plan.Path, overwrite: true);
        }
        catch
        {
            if (copiedPhoto && plan.PhotoPath is not null)
            {
                File.Delete(plan.PhotoPath);
            }
            throw;
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
