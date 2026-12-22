using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>Sonniss GDC Game Audio Bundles already downloaded (AF-T49). Each part is a pack, <c>2026-1of5</c>; the
/// publishers are the folders inside it.</summary>
/// <param name="from">A bundle zip, or a folder of them.</param>
public sealed partial class SonnissAdapter(string? from) : LocalArchiveAdapter(from)
{
    /// <summary>The source's id.</summary>
    public const string Id = "Sonniss";

    /// <inheritdoc/>
    public override SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = "Sonniss GDC Game Audio Bundles",
        Homepage = "https://sonniss.com/gameaudiogdc",
        LicenceId = "sonniss-gdc",
        LicenceUrl = LicencePolicy.Known["sonniss-gdc"].Url,
        CommercialOk = true,
        RedistributionOk = false,
        TermsNotes = "\"Licensee may use and modify the licensed sound effects for personal and commercial projects without "
            + "attribution to the original creator.\" \"Licensee may not sell any of the sound effects as they come.\" "
            + "The sounds may not be used to train or develop AI. (License - GDC Game Audio.pdf, in the 2026 bundle)",
    };

    /// <inheritdoc/>
    protected override FetchPack? PackOf(string archivePath) =>
        BundleName().Match(Path.GetFileName(archivePath)) is { Success: true } name
            ? new FetchPack
            {
                Name = $"{name.Groups["year"].Value}-{name.Groups["part"].Value}of{name.Groups["parts"].Value}",
                Title = $"GDC {name.Groups["year"].Value} Game Audio Bundle, part {name.Groups["part"].Value} of {name.Groups["parts"].Value}",
                Url = Source.Homepage,
            }
            : null;

    [GeneratedRegex(@"^Sonniss\.com-GDC(?<year>\d{4})-GameAudioBundle(?<part>\d+)of(?<parts>\d+)\.zip\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BundleName();
}
