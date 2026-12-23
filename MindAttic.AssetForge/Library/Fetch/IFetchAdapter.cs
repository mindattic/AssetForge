using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>One file of a pack: a download, or an archive or folder already on disk.</summary>
public sealed record FetchFile
{
    /// <summary>Where to download it; null for a local file.</summary>
    public Uri? Url { get; init; }
    /// <summary>Where it already is; it is read and left there.</summary>
    public string? LocalPath { get; init; }
    /// <summary>Its file name. A <c>.zip</c> is unpacked into the pack's folder, what a local folder holds is copied there,
    /// anything else is put there as it is.</summary>
    public required string Name { get; init; }
    /// <summary>The subfolder of the pack a download belongs in, with forward slashes; empty for the pack's own folder.</summary>
    public string Folder { get; init; } = "";
}

/// <summary>A pack a source offers.</summary>
public sealed record FetchPack
{
    /// <summary>Its folder name under the source's.</summary>
    public required string Name { get; init; }
    /// <summary>Its display name; <see cref="Name"/> unless set.</summary>
    public string? Title { get; init; }
    /// <summary>Its page.</summary>
    public string? Url { get; init; }
    /// <summary>Its version, when the source gives one.</summary>
    public string? Version { get; init; }
    /// <summary>A licence that overrides the source's.</summary>
    public string? LicenceId { get; init; }
    /// <summary>A credit line that overrides the source's.</summary>
    public string? AttributionLine { get; init; }
    /// <summary>Its download size, when the source tells.</summary>
    public long? Bytes { get; init; }
    /// <summary>What the source says is in it, for searching.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
    /// <summary>Its licence and credit are on a page of its own that has not been read: <see cref="IFetchAdapter.ReadPack"/>
    /// reads it once the pack turns out to be missing from the store.</summary>
    public bool Unread { get; init; }
}

/// <summary>A site or collection packs can be fetched from. It only lists: <see cref="FetchRunner"/> does the work.</summary>
public interface IFetchAdapter
{
    /// <summary>The source, with its licence and terms.</summary>
    SourceRecord Source { get; }

    /// <summary>The least time between two requests to one host.</summary>
    TimeSpan RequestInterval => HostThrottle.DefaultInterval;

    /// <summary>The hosts this source's own published terms let programs download from. A robots.txt such a host has is
    /// obeyed like any other; only one it cannot serve does not stop the run.</summary>
    IReadOnlyCollection<string> PermittedHosts => [];

    /// <summary>The packs on offer.</summary>
    Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel);

    /// <summary>An <see cref="FetchPack.Unread"/> pack with everything its page says.</summary>
    Task<FetchPack> ReadPack(FetchPack pack, Downloader downloader, CancellationToken cancel) => Task.FromResult(pack);

    /// <summary>The files of one pack.</summary>
    Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel);
}

/// <summary>A source whose zips or unpacked folders are already on disk: each becomes a pack and is left where it is.</summary>
/// <param name="from">A zip, a pack's folder, or a folder of either; listing without it is refused.</param>
public abstract class LocalArchiveAdapter(string? from) : IFetchAdapter
{
    /// <inheritdoc/>
    public abstract SourceRecord Source { get; }

    /// <summary>The pack this zip or folder holds, or null when it is not one of this source's.</summary>
    protected abstract FetchPack? PackOf(string path);

    /// <summary>What this source's archives are called.</summary>
    protected virtual string Pattern => "*.zip";

    /// <summary>How many folders below <c>--from</c> a pack's folder can be.</summary>
    protected virtual int Depth => 1;

    /// <inheritdoc/>
    public Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<FetchPack>>([.. Found().Select(a => a.Pack)]);

    /// <inheritdoc/>
    public Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<FetchFile>>([.. Found().Where(a => a.Pack.Name == pack.Name)
            .Select(a => new FetchFile { LocalPath = a.Path, Name = Path.GetFileName(a.Path) })]);

    // A browser saves a second download as "name (1).zip": the first of a name is taken.
    private List<(string Path, FetchPack Pack)> Found()
    {
        if (from is null) throw new ArgumentException($"{Source.Id} is imported from disk: say where with --from <zip or folder>");
        var start = Path.GetFullPath(from);
        if (!File.Exists(start) && !Directory.Exists(start)) throw new FileNotFoundException($"{from} does not exist");
        return [.. Under(start, Depth).DistinctBy(found => found.Pack.Name, StringComparer.OrdinalIgnoreCase)];
    }

    // A folder that is a pack is not searched for more.
    private IEnumerable<(string Path, FetchPack Pack)> Under(string path, int depth)
    {
        if (PackOf(path) is { } pack) return [(path, pack with { Bytes = LocalFolder.Size(path) })];
        if (depth < 0 || !Directory.Exists(path)) return [];
        return Directory.EnumerateFiles(path, Pattern).Concat(depth == 0 ? [] : Directory.EnumerateDirectories(path).Where(LocalFolder.IsPlain))
            .Order(StringComparer.OrdinalIgnoreCase).SelectMany(child => Under(child, depth - 1));
    }
}

/// <summary>The sources <c>assetforge library fetch</c> knows, by id.</summary>
/// <remarks>Each is made from what <c>--from</c> named, or null.</remarks>
public static class FetchAdapters
{
    /// <summary>Every registered source. Each adapter adds its line here (AF-T50 onward).</summary>
    public static IReadOnlyDictionary<string, Func<string?, IFetchAdapter>> All { get; } =
        new Dictionary<string, Func<string?, IFetchAdapter>>(StringComparer.OrdinalIgnoreCase)
        {
            [AmbientCgAdapter.Id] = _ => new AmbientCgAdapter(),
            [GitHubVfxAdapter.Id] = _ => new GitHubVfxAdapter(),
            [KenneyAdapter.Id] = from => new KenneyAdapter(from),
            [OpenGameArtAdapter.Id] = from => new OpenGameArtAdapter(from),
            [PolyHavenAdapter.Id] = _ => new PolyHavenAdapter(),
            [SonnissAdapter.Id] = from => new SonnissAdapter(from),
            [UnityAssetStoreAdapter.Id] = from => new UnityAssetStoreAdapter(from),
        };
}

/// <summary>One pack could not be fetched; the others still can.</summary>
public class FetchException(string message) : Exception(message);

/// <summary>The run must stop: the drive or the budget is full, or the site does not want it.</summary>
public sealed class FetchStoppedException(string message) : FetchException(message);
