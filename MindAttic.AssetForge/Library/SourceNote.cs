namespace MindAttic.AssetForge.Library;

/// <summary>
/// The <c>SOURCE.txt</c> at the top of a pack: where it came from, its licence and its tags. The catalog can be rebuilt
/// from the store alone because of it (<see cref="LicenceDetector"/> reads the licence).
/// </summary>
public static class SourceNote
{
    /// <summary>The note's file name.</summary>
    public const string FileName = "SOURCE.txt";

    private const string TagsLabel = "Tags:";

    /// <summary>Writes the note, unless the pack brings a file of that name.</summary>
    public static void Write(string packFolder, string title, LicenceRecord licence, string? attribution, string? page, IEnumerable<string> tags)
    {
        var path = Path.Combine(packFolder, FileName);
        if (File.Exists(path)) return;
        var lines = new List<string> { $"Title: {OneLine(title)}" };
        if (attribution is not null) lines.Add($"Attribution: {OneLine(attribution)}");
        lines.Add($"Licence: {licence.Name}");
        if (page is not null) lines.Add($"Page: {page}");
        lines.Add(FormattableString.Invariant($"Collected: {DateTime.UtcNow:yyyy-MM-dd}"));
        if (string.Join(", ", tags.Select(OneLine)) is { Length: > 0 } joined) lines.Add($"{TagsLabel} {joined}");
        File.WriteAllLines(path, lines);
    }

    /// <summary>The tags a pack's note gives, or none.</summary>
    public static IReadOnlyList<string> Tags(string packFolder)
    {
        var path = Path.Combine(packFolder, FileName);
        try
        {
            return File.Exists(path) && File.ReadLines(path).Take(50).FirstOrDefault(l => l.StartsWith(TagsLabel, StringComparison.Ordinal)) is { } line
                ? line[TagsLabel.Length..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string OneLine(string text) => text.ReplaceLineEndings(" ").Trim();
}
