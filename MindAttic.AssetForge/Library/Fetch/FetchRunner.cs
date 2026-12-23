using System.Text.RegularExpressions;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>What happened to a pack in a run.</summary>
public enum FetchStatus
{
    /// <summary>A dry run: it would be fetched.</summary>
    Available,
    /// <summary>It was fetched and indexed.</summary>
    Fetched,
    /// <summary>It was fetched before.</summary>
    AlreadyFetched,
    /// <summary>The source has another version than the one in the store, which is left alone.</summary>
    NewVersion,
    /// <summary>Its licence does not allow use.</summary>
    Refused,
    /// <summary>It could not be fetched.</summary>
    Failed,
}

/// <summary>One pack of a run's report.</summary>
public sealed record FetchResult(string Pack, FetchStatus Status, string Licence, long? Bytes = null, string? Detail = null);

/// <summary>What a run did.</summary>
/// <param name="Source">The source's id.</param>
/// <param name="Packs">Every pack it came to.</param>
/// <param name="Stopped">Why it stopped before the end, or null.</param>
public sealed record FetchReport(string Source, IReadOnlyList<FetchResult> Packs, string? Stopped);

/// <summary>
/// Fetches a source's packs one by one: download, unpack beside the store's own folders, move into place, record licence
/// and credit, index. Only new folders are ever made in the store: nothing in it is replaced or removed.
/// </summary>
/// <param name="db">The catalog.</param>
/// <param name="downloader">The downloader.</param>
/// <param name="guard">The guard <paramref name="downloader"/> also uses.</param>
/// <param name="index">Indexes one pack, named by its folder in the store.</param>
/// <param name="known">The registry of what the store already holds; the shipped one unless given.</param>
public sealed partial class FetchRunner(LibraryDb db, Downloader downloader, FreeSpaceGuard guard, Action<string> index, KnownSources? known = null)
{
    // The indexer passes over names that start with a dot.
    private const string WorkFolder = ".fetch";

    /// <summary>Fetches every pack, or only <paramref name="only"/>. A dry run lists them and changes nothing.
    /// <paramref name="progress"/> hears of each pack as it starts, and of each one that fails.</summary>
    public async Task<FetchReport> Run(IFetchAdapter adapter, string? only = null, bool dryRun = false,
        Action<string>? progress = null, CancellationToken cancel = default)
    {
        var source = adapter.Source;
        CheckName(source.Id);
        var results = new List<FetchResult>();
        try
        {
            var packs = await adapter.ListPacks(downloader, cancel);
            if (only is not null)
            {
                packs = [.. packs.Where(p => p.Name.Equals(only, StringComparison.OrdinalIgnoreCase))];
                if (packs.Count == 0) throw new ArgumentException($"{source.Id} has no pack \"{only}\"");
            }
            if (!dryRun)
            {
                LicencePolicy.Seed(db);
                db.UpsertSource(source with { FetchedAt = DateTimeOffset.UtcNow });
            }
            foreach (var listed in packs)
            {
                var pack = listed;
                var licence = pack.LicenceId ?? source.LicenceId;
                try
                {
                    if (pack.Unread)
                    {
                        CheckName(pack.Name);
                        var held = Stored(source, pack, new FetchResult(pack.Name, FetchStatus.Available, licence));
                        // Reading every page would make a dry run as slow as the fetch.
                        if (held.Status == FetchStatus.Available && dryRun && only is null) held = held with { Detail = "its page tells its licence, read when it is fetched" };
                        else if (held.Status == FetchStatus.Available)
                        {
                            pack = await adapter.ReadPack(pack, downloader, cancel);
                            licence = pack.LicenceId ?? source.LicenceId;
                            held = null;
                        }
                        if (held is not null)
                        {
                            results.Add(held);
                            continue;
                        }
                    }
                    var result = Check(source, pack, licence);
                    if (result.Status == FetchStatus.Available && !dryRun)
                    {
                        progress?.Invoke($"fetching {source.Id}/{pack.Name}");
                        result = result with { Status = FetchStatus.Fetched, Bytes = await Fetch(adapter, pack, cancel) };
                    }
                    results.Add(result);
                }
                catch (Exception ex) when (ex is not FetchStoppedException and (FetchException or IOException or InvalidDataException or UnauthorizedAccessException))
                {
                    results.Add(new FetchResult(pack.Name, FetchStatus.Failed, licence, Detail: ex.Message));
                    progress?.Invoke($"{source.Id}/{pack.Name} failed: {ex.Message}");
                }
            }
        }
        catch (FetchStoppedException ex)
        {
            return new FetchReport(source.Id, results, ex.Message);
        }
        return new FetchReport(source.Id, results, null);
    }

    private FetchResult Check(SourceRecord source, FetchPack pack, string licence)
    {
        CheckName(pack.Name);
        var result = new FetchResult(pack.Name, FetchStatus.Available, licence, pack.Bytes);
        if (!LicencePolicy.Known.TryGetValue(licence, out var terms) || !LicencePolicy.IsUsable(terms))
            return result with { Status = FetchStatus.Refused, Detail = "its licence does not allow use" };
        if (terms.AttributionRequired && string.IsNullOrWhiteSpace(pack.AttributionLine ?? source.AttributionLine))
            return result with { Status = FetchStatus.Refused, Detail = "its licence needs a credit line and none is known" };
        return Stored(source, pack, result);
    }

    // The result as it was given, unless the store has the pack or something else in its place.
    private FetchResult Stored(SourceRecord source, FetchPack pack, FetchResult result)
    {
        var folder = Path.Combine(source.Id, pack.Name);
        var exists = Directory.Exists(Path.Combine(db.Options.Root, folder));
        if (db.GetPackByFolder(folder) is { FetchedAt: not null } fetched && exists)
            return pack.Version is null || pack.Version == fetched.Version
                ? result with { Status = FetchStatus.AlreadyFetched }
                : result with { Status = FetchStatus.NewVersion, Detail = $"the store has {fetched.Version ?? "an unknown version"}, the source {pack.Version}" };
        // Collected before there was an adapter, under another folder.
        if ((known ?? KnownSources.Default).Folders.FirstOrDefault(f => !f.Whole && f.Source.Equals(source.Id, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(Path.Combine(db.Options.Root, f.Folder, f.PacksIn ?? "", pack.Name))) is { } before)
            return result with { Status = FetchStatus.AlreadyFetched, Detail = $"in {before.Folder}" };
        return exists
            ? result with { Status = FetchStatus.Failed, Detail = $"{folder} is already in the store and did not come from a fetch" }
            : result;
    }

    private async Task<long> Fetch(IFetchAdapter adapter, FetchPack pack, CancellationToken cancel)
    {
        var source = adapter.Source;
        var root = Path.GetFullPath(db.Options.Root);
        var folder = Path.Combine(source.Id, pack.Name);
        var work = Path.Combine(root, source.Id, WorkFolder, pack.Name);
        var downloads = Path.Combine(work, "downloads");
        var unpacked = Path.Combine(work, "unpacked");
        // Left by a run that was stopped while unpacking; the downloads beside it are kept and resumed.
        if (Directory.Exists(unpacked)) Directory.Delete(unpacked, recursive: true);
        Directory.CreateDirectory(unpacked);

        long bytes = 0;
        var versions = new List<string>();
        var files = await adapter.GetFiles(pack, downloader, cancel);
        if (files.Count == 0) throw new FetchException($"{pack.Name}: the source lists no files for it");
        var paths = new List<(FetchFile File, string Path)>();
        foreach (var file in files)
        {
            CheckName(file.Name);
            if (file.Folder.Length > 0 && !SafeExtractor.IsSafe(file.Folder)) throw new FetchException($"\"{file.Folder}\" cannot be a folder in the store");
            if (file.LocalPath is null) SafeExtractor.IsArchive(file.Name); // Refuses an unsupported archive before downloading it.
            var path = file.LocalPath ?? Path.Combine(downloads, file.Folder, file.Name);
            if (file.LocalPath is null && !File.Exists(path))
            {
                var downloaded = await downloader.Download(file.Url ?? throw new FetchException($"{file.Name}: no address"), path, cancel);
                if (downloaded.Version is { } version) versions.Add(version);
            }
            bytes += LocalFolder.Size(path);
            paths.Add((file, path));
        }
        // Only now, so that a stopped run keeps every finished download.
        foreach (var (file, path) in paths)
        {
            if (Directory.Exists(file.LocalPath)) LocalFolder.Copy(path, unpacked, guard);
            else if (IsUnityPackage(file.Name))
            {
                guard.CheckSpace(LocalFolder.Size(path) * 4); // Its unpacked size is not stated; it is a gzip.
                UnityPackageProbe.Extract(path, unpacked);
            }
            else if (SafeExtractor.IsArchive(file.Name)) SafeExtractor.Extract(path, unpacked, guard);
            else if (file.LocalPath is null)
            {
                Directory.CreateDirectory(Path.Combine(unpacked, file.Folder));
                File.Move(path, Path.Combine(unpacked, file.Folder, file.Name));
            }
            else
            {
                guard.CheckSpace(new FileInfo(path).Length);
                File.Copy(path, Path.Combine(unpacked, file.Name));
            }
        }

        SourceNote.Write(unpacked, pack.Title ?? pack.Name, LicencePolicy.Known[pack.LicenceId ?? source.LicenceId],
            pack.AttributionLine ?? source.AttributionLine, pack.Url, pack.Tags);
        // Recorded before the move: stopped in between, the pack has no folder and is simply fetched again.
        db.UpsertPack(new PackRecord
        {
            Id = $"{source.Id}/{pack.Name}",
            SourceId = source.Id,
            Name = pack.Title ?? pack.Name,
            Folder = folder,
            Url = pack.Url,
            Version = pack.Version ?? (versions.Count == 1 && files.Count == 1 ? versions[0] : null),
            LicenceId = pack.LicenceId,
            AttributionLine = pack.AttributionLine,
            FetchedAt = DateTimeOffset.UtcNow,
            Bytes = bytes,
        });
        Directory.Move(unpacked, Path.Combine(root, folder));
        Directory.Delete(work, recursive: true);
        index(folder);
        return bytes;
    }

    private static bool IsUnityPackage(string name) => name.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase);

    private static void CheckName(string name)
    {
        if (!PlainName().IsMatch(name) || !SafeExtractor.IsSafe(name))
            throw new FetchException($"\"{name}\" cannot be a folder or file name in the store");
    }

    [GeneratedRegex(@"^[^./\\][^/\\]*(?<![. ])\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
