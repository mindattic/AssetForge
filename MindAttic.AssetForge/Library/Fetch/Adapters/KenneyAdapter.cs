using System.IO.Compression;
using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>Kenney packs a person downloaded (AF-T51): kenney.nl's robots.txt bars every program from its asset and download
/// pages, so this one never opens the site. It takes <c>kenney_*.zip</c> files, and the pack folders of the unpacked
/// All-in-1 bundle.</summary>
/// <param name="from">A pack's zip or folder, or a folder of them; the user's Downloads folder unless given.</param>
public sealed partial class KenneyAdapter(string? from) : LocalArchiveAdapter(from ?? Downloads)
{
    /// <summary>The source's id.</summary>
    public const string Id = "Kenney";

    private static string Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <inheritdoc/>
    public override SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = Id,
        Homepage = "https://kenney.nl",
        LicenceId = "cc0-1.0",
        LicenceUrl = LicencePolicy.Known["cc0-1.0"].Url,
        CommercialOk = true,
        RedistributionOk = true,
        TermsNotes = "Each pack's License.txt says CC0; one that says otherwise is quarantined. kenney.nl/robots.txt disallows "
            + "/assets/ and /download/ for every program: the packs are downloaded by a person and imported from disk.",
    };

    /// <summary>The bundle is sorted into <c>2D assets\&lt;pack&gt;</c>, <c>3D assets\&lt;pack&gt;</c> and so on.</summary>
    protected override int Depth => 3;

    /// <inheritdoc/>
    protected override FetchPack? PackOf(string path)
    {
        var isFolder = Directory.Exists(path);
        string name;
        if (isFolder)
        {
            // Any pack can have a License.txt: a folder is Kenney's only when that file names Kenney.
            var licence = Path.Combine(path, "License.txt");
            if (!File.Exists(licence) || !File.ReadAllText(licence).Contains("kenney", StringComparison.OrdinalIgnoreCase)) return null;
            name = Path.GetFileName(path);
        }
        else
        {
            if (ZipName().Match(Path.GetFileName(path)) is not { Success: true } zip || !HasLicence(path)) return null;
            name = zip.Groups["name"].Value;
        }
        var slug = Separators().Replace(name, "-").Trim('-').ToLowerInvariant();
        return slug.Length == 0 ? null : new FetchPack { Name = slug, Title = slug.Replace('-', ' '), Url = Source.Homepage };
    }

    private static bool HasLicence(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return zip.Entries.Any(e => e.Name.Equals("License.txt", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return false; // Damaged, or still being downloaded.
        }
    }

    // "kenney_particle-pack.zip", "kenney_platformer-kit_4.1.zip", and a browser's second copy "... (1).zip".
    [GeneratedRegex(@"^kenney[_-](?<name>.+?)(_v?\d+(\.\d+)*)?( \(\d+\))?\.zip\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ZipName();

    [GeneratedRegex(@"[^A-Za-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();
}
