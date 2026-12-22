using System.Text.Json;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>ambientCG's materials, decals and HDRIs, through its public API (AF-T54). Each asset is a pack, in one
/// resolution.</summary>
public sealed class AmbientCgAdapter : IFetchAdapter
{
    /// <summary>The source's id.</summary>
    public const string Id = "ambientCG";

    /// <summary>The downloads taken, best first: materials offer the first, HDRIs the second.</summary>
    private static readonly string[] Attributes = ["2K-JPG", "2K"];

    private const int PageSize = 250;

    private readonly Dictionary<string, FetchFile> _files = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = Id,
        Homepage = "https://ambientcg.com",
        LicenceId = "cc0-1.0",
        LicenceUrl = "https://docs.ambientcg.com/license/",
        CommercialOk = true,
        RedistributionOk = true,
        TermsNotes = "\"All ambientCG assets are provided under the Creative Commons CC0 1.0 Universal License.\" The API is "
            + "public, for searching and downloading from code (docs.ambientcg.com/api), and run by one person for hobbyists "
            + "and educators: fetch what is needed, slowly.",
    };

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel)
    {
        var packs = new List<FetchPack>();
        for (var offset = 0; ; offset += PageSize)
        {
            var url = new Uri("https://ambientcg.com/api/v2/full_json?type=Material,Decal,HDRI&sort=Alphabet&include=downloadData,tagData"
                + FormattableString.Invariant($"&limit={PageSize}&offset={offset}"));
            var count = 0;
            try
            {
                using var page = JsonDocument.Parse(await downloader.GetText(url, cancel));
                foreach (var asset in page.RootElement.GetProperty("foundAssets").EnumerateArray())
                {
                    count++;
                    if (Read(asset) is { } pack) packs.Add(pack);
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                throw new FetchException($"{url}: not the answer expected ({ex.Message})");
            }
            if (count < PageSize) return packs;
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<FetchFile>>([_files[pack.Name]]);

    // An asset offered in none of the resolutions, or listed on two pages, is passed over.
    private FetchPack? Read(JsonElement asset)
    {
        var id = asset.GetProperty("assetId").GetString()!;
        var downloads = Objects(asset.GetProperty("downloadFolders"))
            .SelectMany(folder => Objects(folder.GetProperty("downloadFiletypeCategories")))
            .SelectMany(type => type.GetProperty("downloads").EnumerateArray())
            .Where(d => d.GetProperty("filetype").GetString() == "zip").ToList();
        var chosen = Attributes.Select(name => downloads.Find(d => d.GetProperty("attribute").GetString() == name))
            .FirstOrDefault(d => d.ValueKind == JsonValueKind.Object);
        if (chosen.ValueKind != JsonValueKind.Object) return null;

        var file = new FetchFile
        {
            Name = chosen.GetProperty("fileName").GetString()!,
            Url = new Uri(chosen.GetProperty("downloadLink").GetString()!),
        };
        if (!_files.TryAdd(id, file)) return null;
        return new FetchPack
        {
            Name = id,
            Title = asset.GetProperty("displayName").GetString(),
            Url = "https://ambientcg.com/a/" + id,
            Bytes = chosen.GetProperty("size").GetInt64(),
            Tags = [.. asset.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!)],
        };
    }

    // Where there is nothing to list, the API writes [] instead of {}.
    private static IEnumerable<JsonElement> Objects(JsonElement parent) =>
        parent.ValueKind == JsonValueKind.Object ? parent.EnumerateObject().Select(p => p.Value) : [];
}
