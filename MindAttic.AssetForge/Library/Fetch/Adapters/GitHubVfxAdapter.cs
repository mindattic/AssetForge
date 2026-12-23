using System.Text.Json;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>
/// Visual effect repositories on GitHub (AF-T56): the ones in <c>github-vfx-repos.json</c>, each checked by hand for whose
/// art it holds and pinned to the commit that was checked. Each repository is a pack.
/// </summary>
public sealed class GitHubVfxAdapter : IFetchAdapter
{
    /// <summary>The source's id.</summary>
    public const string Id = "GitHubVfx";

    private const string Api = "https://api.github.com/repos/";

    // GitHub's name for a licence, and the library's.
    private static readonly Dictionary<string, string> Licences = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MIT"] = "mit",
        ["CC0-1.0"] = "cc0-1.0",
        ["CC-BY-4.0"] = "cc-by-4.0",
        ["Unlicense"] = "public-domain", // "free and unencumbered software released into the public domain".
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Entry> _entries = Load().ToDictionary(e => NameOf(e.Repo), StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = "GitHub visual effects",
        Homepage = "https://github.com",
        LicenceId = LicencePolicy.UnknownId, // Every repository has its own.
        TermsNotes = "Downloaded as zipballs through GitHub's public REST API (60 requests an hour without a key; neither API nor "
            + "download host has a robots.txt). A repository is listed only when its licence covers art its author made: "
            + "re-uploaded store packs and ones with other people's pictures, fonts or models are left out.",
    };

    /// <inheritdoc/>
    public Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<FetchPack>>([.. _entries.Select(e => new FetchPack
        {
            Name = e.Key,
            Title = e.Value.Repo.Split('/')[1],
            Url = "https://github.com/" + e.Value.Repo,
            Version = e.Value.Commit,
            LicenceId = Licences[e.Value.Licence],
            AttributionLine = $"{e.Value.Repo.Split('/')[1]} by {e.Value.Repo.Split('/')[0]} (https://github.com/{e.Value.Repo})",
            Tags = ["vfx", .. e.Value.Tags],
        })]);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel)
    {
        var entry = _entries[pack.Name];
        var url = new Uri($"{Api}{entry.Repo}/license?ref={entry.Commit}");
        string? stated;
        try
        {
            using var answer = JsonDocument.Parse(await downloader.GetText(url, cancel));
            stated = answer.RootElement.GetProperty("license").GetProperty("spdx_id").GetString();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FetchException($"{url}: not the answer expected ({ex.Message})");
        }
        if (!entry.Licence.Equals(stated, StringComparison.OrdinalIgnoreCase))
            throw new FetchException($"{entry.Repo}: GitHub reads its licence as {stated}, the list says {entry.Licence}: check it by hand");
        return [new FetchFile { Name = pack.Name + ".zip", Url = new Uri($"{Api}{entry.Repo}/zipball/{entry.Commit}") }];
    }

    private static string NameOf(string repo) => repo.Replace('/', '-');

    private static List<Entry> Load()
    {
        using var list = typeof(GitHubVfxAdapter).Assembly.GetManifestResourceStream("github-vfx-repos.json")!;
        return JsonSerializer.Deserialize<List<Entry>>(list, Json)!;
    }

    // Evidence says why the licence covers the art.
    private sealed record Entry(string Repo, string Commit, string Licence, string Evidence, string[] Tags);
}
