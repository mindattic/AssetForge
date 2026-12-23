using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>
/// The entries of OpenGameArt collections (AF-T55). Each entry is a pack under the licence its own page states: CC0 and
/// CC-BY ones are taken, whatever the collection calls itself. The site has no API and bars some clients by name,
/// Claude's among them, so a person starts this one. It was written without opening the site: when the first pages are
/// not laid out as expected, the run stops.
/// </summary>
/// <param name="from">A collection's or entry's address, or a text file of them, one a line; the shipped list unless given.</param>
public sealed partial class OpenGameArtAdapter(string? from = null) : IFetchAdapter
{
    /// <summary>The source's id.</summary>
    public const string Id = "OpenGameArt";

    private const string Site = "https://opengameart.org";
    private const int MaxListPages = 200;
    // This many entry pages without one licence among them: the layout is not the one this was written for.
    private const int PagesToJudgeTheLayout = 5;

    private static readonly string[] OtherArchives = [".7z", ".rar", ".gz", ".tgz", ".tar", ".bz2", ".xz"];

    private readonly Dictionary<string, List<FetchFile>> _files = new(StringComparer.OrdinalIgnoreCase);
    private int _read;
    private bool _layoutKnown;

    /// <inheritdoc/>
    public SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = Id,
        Homepage = Site,
        LicenceId = LicencePolicy.UnknownId, // Every entry has its own.
        TermsNotes = "No API. robots.txt (read 2026-12-22) asks for 10 s between requests, keeps programs out of /search/ and "
            + "account pages, and bars Claude's clients by name: a person starts this fetch, and the site's terms were not read by "
            + "Claude. Each entry's page states its own licence and credit.",
    };

    /// <inheritdoc/>
    public TimeSpan RequestInterval => TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel)
    {
        var packs = new Dictionary<string, FetchPack>(StringComparer.OrdinalIgnoreCase);
        foreach (var start in Starts())
        {
            var own = SlugOf(start.AbsolutePath);
            for (var page = 0; page < MaxListPages; page++)
            {
                string html;
                try
                {
                    html = await downloader.GetText(page == 0 ? start : new Uri($"{start.GetLeftPart(UriPartial.Path)}?page={page}"), cancel);
                }
                catch (FetchException ex) when (ex is not FetchStoppedException)
                {
                    break; // A collection that is gone does not cost the others.
                }
                if (page == 0 && own is not null && Field(html, "field-art-licenses") is not null)
                {
                    packs.TryAdd(own, PackOf(own)); // An entry, not a collection.
                    break;
                }
                // Asked for a page past its last, a collection repeats what it had or shows nothing.
                var added = 0;
                foreach (var slug in Entries(html))
                    if (!slug.Equals(own, StringComparison.OrdinalIgnoreCase) && packs.TryAdd(slug, PackOf(slug))) added++;
                if (added == 0) break;
            }
        }
        if (packs.Count == 0) throw new FetchException($"{Site}: no entries found; its pages may be laid out in a new way");
        return [.. packs.Values];
    }

    /// <inheritdoc/>
    public async Task<FetchPack> ReadPack(FetchPack pack, Downloader downloader, CancellationToken cancel)
    {
        var html = await downloader.GetText(new Uri(pack.Url!), cancel);
        _read++;
        if (Field(html, "field-art-licenses") is not { } licences)
        {
            if (!_layoutKnown && _read >= PagesToJudgeTheLayout)
                throw new FetchStoppedException($"none of the first {_read} pages states a licence where one is expected: the site's layout has changed");
            throw new FetchException($"{pack.Url}: no licence on the page; it is not an entry");
        }
        _layoutKnown = true;

        var names = LicenceName().Matches(licences).Select(m => Plain(m.Groups["name"].Value)).ToList();
        // Offered under several licences, any one of them may be chosen: one that asks for no credit, else the newest CC-BY.
        var licence = names.Select(LicencePolicy.Classify).Where(LicencePolicy.IsUsable)
            .OrderBy(l => l.AttributionRequired).ThenByDescending(l => l.Id, StringComparer.Ordinal).FirstOrDefault();
        var title = Heading().Match(Field(html, "field-name-title") ?? "") is { Success: true } heading ? Plain(heading.Groups["text"].Value)
            : PageTitle().Match(html) is { Success: true } head ? Plain(head.Groups["text"].Value) : pack.Name;
        var author = AuthorLink().Match(Field(html, "field-name-author-submitter") ?? "") is { Success: true } link ? Plain(link.Groups["text"].Value) : null;
        var notice = Plain(Label().Replace(Field(html, "field-art-attribution") ?? "", ""));
        _files[pack.Name] = Files(Field(html, "field-art-files") ?? "");
        return pack with
        {
            Unread = false,
            Title = title,
            LicenceId = licence?.Id ?? names.Select(n => LicencePolicy.Classify(n).Id).FirstOrDefault() ?? LicencePolicy.UnknownId,
            AttributionLine = author is null && notice.Length == 0 ? null
                : string.Join(" - ", new[] { author is null ? title : $"{title} by {author}", notice, pack.Url }.Where(part => part!.Length > 0)),
            Tags = [.. AnyLink().Matches(Field(html, "field-art-tags") ?? "").Select(m => Plain(m.Groups["text"].Value)).Where(t => t.Length > 0)],
        };
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel)
    {
        var files = _files[pack.Name];
        // The same art is often offered as a .zip and a .7z. Alone, the .7z is reported as what cannot be unpacked.
        var usable = files.Where(f => !OtherArchives.Contains(Path.GetExtension(f.Name).ToLowerInvariant())).ToList();
        return Task.FromResult<IReadOnlyList<FetchFile>>(usable.Count > 0 ? usable : files);
    }

    private IEnumerable<Uri> Starts()
    {
        IEnumerable<string> addresses;
        if (from is null)
        {
            using var list = typeof(OpenGameArtAdapter).Assembly.GetManifestResourceStream("opengameart-collections.json")!;
            addresses = JsonSerializer.Deserialize<string[]>(list)!;
        }
        else if (from.StartsWith("http", StringComparison.OrdinalIgnoreCase)) addresses = [from];
        else addresses = File.ReadAllLines(from).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#');
        foreach (var address in addresses)
            yield return Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == "https" && IsSite(url)
                ? url : throw new ArgumentException($"\"{address}\" is not an address on {Site}");
    }

    private static bool IsSite(Uri url) => url.Host is "opengameart.org" or "www.opengameart.org";

    private static FetchPack PackOf(string slug) => new() { Name = slug, Url = $"{Site}/content/{slug}", LicenceId = LicencePolicy.UnknownId, Unread = true };

    // An entry's preview has its title in a span of its own; without any, every content link is a candidate.
    private static IEnumerable<string> Entries(string html)
    {
        var previews = PreviewTitle().Matches(html).Select(m => m.Value).ToList();
        return (previews.Count > 0 ? previews : [html]).SelectMany(part => AnyLink().Matches(part))
            .Select(m => Uri.TryCreate(new Uri(Site), WebUtility.HtmlDecode(m.Groups["href"].Value), out var url) && IsSite(url) ? SlugOf(url.AbsolutePath) : null)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string? SlugOf(string path) => Slug().Match(path) is { Success: true } found ? found.Groups["slug"].Value : null;

    private static List<FetchFile> Files(string field)
    {
        var files = new List<FetchFile>();
        foreach (Match link in AnyLink().Matches(field))
        {
            if (!Uri.TryCreate(new Uri(Site), WebUtility.HtmlDecode(link.Groups["href"].Value), out var url) || !IsSite(url)
                || !url.AbsolutePath.StartsWith("/sites/default/files/", StringComparison.Ordinal)) continue;
            var name = BadInName().Replace(Uri.UnescapeDataString(url.Segments[^1]), "_").Trim(' ', '.');
            if (name.Length > 0 && files.TrueForAll(f => !f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                files.Add(new FetchFile { Url = url, Name = name });
        }
        return files;
    }

    // From the field's own tag to the next field's.
    private static string? Field(string html, string name)
    {
        var start = html.IndexOf(name, StringComparison.Ordinal);
        if (start < 0) return null;
        start = html.IndexOf('>', start);
        if (start < 0) return null;
        var end = html.IndexOf("class=\"field field-name-", start, StringComparison.Ordinal);
        return end < 0 ? html[(start + 1)..] : html[(start + 1)..html.LastIndexOf('<', end)];
    }

    private static string Plain(string html) => Spaces().Replace(WebUtility.HtmlDecode(Tag().Replace(html, " ")), " ").Trim();

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    [GeneratedRegex("""class=["'][^"']*\blicense-name\b[^"']*["'][^>]*>(?<name>[^<]+)<""", Options)]
    private static partial Regex LicenceName();

    [GeneratedRegex("""<span[^>]*\bart-preview-title\b.*?</span>""", Options)]
    private static partial Regex PreviewTitle();

    [GeneratedRegex("""<a\b[^>]*?\bhref=["'](?<href>[^"']+)["'][^>]*>(?<text>.*?)</a>""", Options)]
    private static partial Regex AnyLink();

    [GeneratedRegex("""<a\b[^>]*?\bhref=["'][^"']*/users?/[^"']+["'][^>]*>(?<text>[^<]+)</a>""", Options)]
    private static partial Regex AuthorLink();

    [GeneratedRegex("<h[12][^>]*>(?<text>.*?)</h[12]>", Options)]
    private static partial Regex Heading();

    [GeneratedRegex(@"<title>(?<text>.*?)(\s*\|\s*OpenGameArt[^<]*)?</title>", Options)]
    private static partial Regex PageTitle();

    [GeneratedRegex("""<div[^>]*\bfield-label\b[^>]*>.*?</div>""", Options)]
    private static partial Regex Label();

    [GeneratedRegex(@"^/content/(?<slug>[\w-]+)/?$", Options)]
    private static partial Regex Slug();

    [GeneratedRegex("<[^>]*>", Options)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+", Options)]
    private static partial Regex Spaces();

    [GeneratedRegex("""[\x00-\x1f<>:"/\\|?*]""", Options)]
    private static partial Regex BadInName();
}
