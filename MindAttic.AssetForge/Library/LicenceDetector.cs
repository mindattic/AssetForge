using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library;

/// <summary>What a pack's own files say about its licence.</summary>
/// <param name="Licence">The licence found, or the unknown one.</param>
/// <param name="AttributionLine">The author's credit line, when a text gives one.</param>
/// <param name="EvidenceFile">The file that decided it, or null when no file said anything.</param>
public sealed record LicenceDetection(LicenceRecord Licence, string? AttributionLine, string? EvidenceFile);

/// <summary>
/// Reads a pack's licence from its licence, readme, credits and SOURCE files (AF-T41). It never infers a free licence from
/// silence: no text, or texts that disagree, is unknown, and one text that rejects use rejects the pack.
/// </summary>
public static partial class LicenceDetector
{
    private const int MaxTextLength = 256 * 1024;

    private static readonly HashSet<string> TextExtensions =
        new(["", ".txt", ".md", ".rst", ".htm", ".html"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a file, by its name, is one that states a licence.</summary>
    public static bool IsLicenceFile(string path)
    {
        // "LICENSE.Kenney" has no real extension: only a known text extension, or a bare licence name, counts.
        var name = Path.GetFileName(path);
        return LicenceName().IsMatch(name) && TextExtensions.Contains(Path.GetExtension(name));
    }

    /// <summary>
    /// The licence stated at the top of a pack. A folder that only wraps another one (a zip's single top folder) is
    /// stepped into; a licence deeper than that covers its own subfolder, not the pack.
    /// </summary>
    public static LicenceDetection Detect(string packFolder)
    {
        var folder = packFolder;
        while (Directory.Exists(folder) && !Directory.EnumerateFiles(folder).Any()
               && Directory.EnumerateDirectories(folder).Take(2).ToList() is [var only])
            folder = only;
        if (!Directory.Exists(folder)) return Unknown();

        var found = Directory.EnumerateFiles(folder).Where(IsLicenceFile)
            .Order(StringComparer.OrdinalIgnoreCase).Select(DetectFile)
            .Where(d => d.Licence.Id != LicencePolicy.UnknownId).ToList();
        if (found.Count == 0) return Unknown();
        if (found.Find(d => d.Licence.Verdict == LicenceVerdict.Reject) is { } rejected) return rejected;
        if (found.Select(d => d.Licence.Id).Distinct().Count() > 1) return Unknown();
        return found.Find(d => d.AttributionLine is not null) ?? found[0];
    }

    /// <summary>The licence one text file states; unknown when it cannot be read.</summary>
    public static LicenceDetection DetectFile(string path)
    {
        string text;
        try
        {
            using var reader = new StreamReader(path);
            var buffer = new char[MaxTextLength];
            text = new string(buffer, 0, reader.ReadBlock(buffer));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Unknown();
        }

        var licence = LicencePolicy.Classify(text);
        return new LicenceDetection(licence, licence.AttributionRequired ? FindAttribution(text) : null, path);
    }

    private static LicenceDetection Unknown() => new(LicencePolicy.Classify(null), null, null);

    /// <summary>The first line that names an author: a labelled credit first, then a copyright line.</summary>
    internal static string? FindAttribution(string text)
    {
        foreach (var pattern in new[] { LabelledCredit(), ByLine(), CopyrightLine() })
            if (pattern.Match(text) is { Success: true } match)
                return match.Groups["who"].Value.Trim().Trim('*', '_', '"').Trim();
        return null;
    }

    private const RegexOptions Options =
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline;

    [GeneratedRegex(@"^(un)?licen[sc]e|licen[sc]e(\.\w+)?$|^(copying|ofl|eula|terms|read[-_ ]?me|credits?|attribution|source)\b", Options)]
    private static partial Regex LicenceName();

    [GeneratedRegex(@"^[ \t*#>-]*(attribution|credits?|author|artist|created by|made by)[ \t]*[:=][ \t]*(?<who>[^\r\n]{2,200})", Options)]
    private static partial Regex LabelledCredit();

    [GeneratedRegex(@"^[ \t*#>-]*(?<who>[^\r\n]{1,120}?[ \t]by[ \t][^\r\n]{2,80}?)[ \t]*(,|\(|is|are|-)?[ \t]*(licen[sc]ed|released)?[ \t]*(under)?[ \t]*(a |the )?(cc[- ]by|creative commons)", Options)]
    private static partial Regex ByLine();

    [GeneratedRegex(@"^[ \t*#>-]*(?<who>(copyright|\(c\)|©)[^\r\n]*\d{4}[^\r\n]{2,160})", Options)]
    private static partial Regex CopyrightLine();
}
