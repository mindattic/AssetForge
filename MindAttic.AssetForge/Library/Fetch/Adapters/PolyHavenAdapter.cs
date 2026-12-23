using System.Text.Json;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>Poly Haven's textures, HDRIs and models in 2K, through its public API (AF-T53). Each asset is a pack.</summary>
public sealed class PolyHavenAdapter : IFetchAdapter
{
    /// <summary>The source's id.</summary>
    public const string Id = "PolyHaven";

    private const string Api = "https://api.polyhaven.com";
    private const string Resolution = "2k";

    // The DirectX normals and the packed maps repeat what the other maps hold; the rest are whole scenes.
    private static readonly string[] LeftOut = ["nor_dx", "arm", "rough_ao", "blend", "gltf", "usd", "fbx", "mtlx"];

    private readonly Dictionary<string, string> _types = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = "Poly Haven",
        Homepage = "https://polyhaven.com",
        LicenceId = "cc0-1.0",
        LicenceUrl = "https://polyhaven.com/license",
        CommercialOk = true,
        RedistributionOk = true,
        TermsNotes = "The assets are CC0. The API's terms (github.com/Poly-Haven/Public-API, ToS.md) allow any use, commercial too, "
            + "with a User-Agent that names the program and a \"Powered by Poly Haven\" credit where the live API is used.",
    };

    /// <summary>Where the API's download links point. The API's terms (2.2) allow programs to obtain the assets through it,
    /// but this host answers 521 for its robots.txt.</summary>
    public IReadOnlyCollection<string> PermittedHosts { get; } = ["dl.polyhaven.org"];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel)
    {
        var packs = new List<FetchPack>();
        foreach (var type in new[] { "textures", "hdris", "models" })
        {
            var url = new Uri($"{Api}/assets?t={type}");
            await Read(url, downloader, cancel, assets =>
            {
                foreach (var asset in assets.EnumerateObject())
                {
                    if (!_types.TryAdd(asset.Name, type)) continue;
                    packs.Add(new FetchPack
                    {
                        Name = asset.Name,
                        Title = asset.Value.GetProperty("name").GetString(),
                        Url = "https://polyhaven.com/a/" + asset.Name,
                        Tags = [.. Texts(asset.Value, "categories").Concat(Texts(asset.Value, "tags")).Distinct(StringComparer.OrdinalIgnoreCase)],
                    });
                }
            });
        }
        return packs;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel)
    {
        var files = new List<FetchFile>();
        await Read(new Uri($"{Api}/files/{pack.Name}"), downloader, cancel, asset =>
        {
            switch (_types[pack.Name])
            {
                case "textures":
                    foreach (var map in asset.EnumerateObject().Where(m => !LeftOut.Contains(m.Name)))
                        if (Get(map.Value, Resolution) is { } sizes && (Get(sizes, "jpg") ?? Get(sizes, "png")) is { } image)
                            files.Add(FileOf(image));
                    break;
                case "hdris":
                    if (Get(asset, "hdri", Resolution, "hdr") is { } hdri) files.Add(FileOf(hdri));
                    break;
                default:
                    if (Get(asset, "gltf", Resolution, "gltf") is not { } model) break;
                    files.Add(FileOf(model));
                    if (Get(model, "include") is { } parts)
                        // The model names its parts by these paths.
                        files.AddRange(parts.EnumerateObject().Select(p => FileOf(p.Value, p.Name)));
                    break;
            }
        });
        return files;
    }

    private static async Task Read(Uri url, Downloader downloader, CancellationToken cancel, Action<JsonElement> read)
    {
        try
        {
            using var answer = JsonDocument.Parse(await downloader.GetText(url, cancel));
            read(answer.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new FetchException($"{url}: not the answer expected ({ex.Message})");
        }
    }

    private static FetchFile FileOf(JsonElement file, string? path = null)
    {
        var url = new Uri(file.GetProperty("url").GetString()!);
        path ??= Uri.UnescapeDataString(url.Segments[^1]);
        var cut = path.LastIndexOf('/');
        return new FetchFile { Url = url, Name = path[(cut + 1)..], Folder = cut < 0 ? "" : path[..cut] };
    }

    private static JsonElement? Get(JsonElement parent, params string[] names)
    {
        foreach (var name in names)
            if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out parent)) return null;
        return parent;
    }

    private static IEnumerable<string> Texts(JsonElement asset, string name) =>
        Get(asset, name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().Select(t => t.GetString()!) : [];
}
