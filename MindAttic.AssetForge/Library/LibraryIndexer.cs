using System.Diagnostics;
using System.Security.Cryptography;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Library;

/// <summary>What one index run did.</summary>
public sealed record IndexCounts
{
    /// <summary>Packs looked at.</summary>
    public int Packs { get; init; }
    /// <summary>Files new to the catalog.</summary>
    public int Added { get; init; }
    /// <summary>Files whose content, or whose standing with the licence gate, changed.</summary>
    public int Updated { get; init; }
    /// <summary>Files left as they were.</summary>
    public int Unchanged { get; init; }
    /// <summary>Catalog rows dropped because the file is gone from disk.</summary>
    public int Removed { get; init; }
    /// <summary>Files gone from disk whose row is kept because a game uses them; <c>audit</c> lists them.</summary>
    public int MissingInUse { get; init; }
    /// <summary>Files that could not be read this time.</summary>
    public int Unreadable { get; init; }
    /// <summary>Quarantined files now in the packs looked at.</summary>
    public int Quarantined { get; init; }
    /// <summary>Files now in those packs that repeat an earlier file byte for byte.</summary>
    public int Duplicates { get; init; }
}

/// <summary>
/// Brings the catalog in line with the store (AF-T44): <c>&lt;root&gt;\&lt;source&gt;\&lt;pack&gt;\...</c>, a source's loose
/// files being its pack <c>_root</c>, except where <see cref="KnownSources"/> says otherwise. Only the catalog is written; nothing on disk is ever changed.
/// </summary>
/// <param name="db">The catalog.</param>
/// <param name="countTriangles">Counts a model's triangles; <see cref="MeshProbe.Probe"/> unless given. That one runs in
/// this process, which some damaged models end: pass <see cref="MeshWorker.Count"/> to index files of any origin.</param>
/// <param name="sources">Where the store's folders came from; <see cref="KnownSources.Default"/> unless given.</param>
public sealed class LibraryIndexer(LibraryDb db, Func<string, int?>? countTriangles = null, KnownSources? sources = null)
{
    /// <summary>The pack holding a source folder's own loose files.</summary>
    public const string RootPack = "_root";

    private readonly KnownSources _sources = sources ?? KnownSources.Default;

    /// <summary>The quarantine reason of files no licence was found for.</summary>
    public const string NoKnownLicence = "no known licence";

    private const int FilesPerTransaction = 500;

    /// <summary>Hashing reads this much at once: on a hard disk others are using, small reads were ten times slower.</summary>
    private const int HashBuffer = 4 * 1024 * 1024;

    /// <summary>Large files are slow to read, so work is also saved this often: a stopped run loses little.</summary>
    private static readonly TimeSpan TimePerTransaction = TimeSpan.FromSeconds(10);

    private static readonly EnumerationOptions AllFiles = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        // A link could lead out of the store, or round in a circle.
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
    };

    /// <summary>Indexes every pack, or only <paramref name="packFilter"/> (<c>source/pack</c>). A file whose size and
    /// write time are unchanged is not read again.</summary>
    public IndexCounts Index(string? packFilter = null, Action<string>? progress = null)
    {
        var root = Path.GetFullPath(db.Options.Root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"{root} does not exist");
        packFilter = packFilter?.Replace('\\', '/').Trim('/');
        LicencePolicy.Seed(db);

        var folders = (OnePack(root, packFilter) ?? FindPacks(root)).Where(p => Matches($"{p.Source}/{p.Pack}", packFilter) || Matches(p.Folder, packFilter))
            // What may be used comes first: a refused repo can hold tens of thousands of files.
            .OrderBy(p => p.Known?.Licence is { } licence && !LicencePolicy.IsUsable(LicencePolicy.Known[licence])).ToList();
        var counts = new IndexCounts();
        var indexed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var location in folders)
        {
            var pack = EnsurePack(root, location);
            indexed.Add(pack.Id);
            progress?.Invoke(pack.Id);
            counts = IndexPack(root, pack, counts);
        }
        // Packs whose folder is gone still have rows to drop.
        foreach (var pack in db.GetPacks().Where(p => !indexed.Contains(p.Id) && (Matches(p.Id, packFilter) || Matches(p.Folder, packFilter))))
        {
            if (Directory.Exists(Path.Combine(root, pack.Folder)) && !IsRootPack(pack)) continue;
            indexed.Add(pack.Id);
            counts = Drop(db.GetFiles(pack.Id), counts);
        }
        if (packFilter is not null && indexed.Count == 0)
            throw new ArgumentException($"no pack \"{packFilter}\" under {root}");

        // A dropped file may have been the one others duplicated: then all are looked at.
        db.LinkDuplicates(packFilter is null || counts.Removed > 0 ? null : indexed);
        foreach (var id in indexed)
        {
            var (quarantined, duplicates) = db.CountHeldBack(id);
            counts = counts with { Quarantined = counts.Quarantined + quarantined, Duplicates = counts.Duplicates + duplicates };
        }
        return counts with { Packs = indexed.Count };
    }

    private static bool Matches(string id, string? filter) =>
        filter is null || id.Replace('\\', '/').Equals(filter, StringComparison.OrdinalIgnoreCase);

    private static bool IsRootPack(PackRecord pack) => pack.Id.EndsWith("/" + RootPack, StringComparison.Ordinal);

    /// <summary>A pack's place in the store.</summary>
    private sealed record PackLocation(string Source, string Pack, string Folder, KnownFolder? Known);

    // A pack the catalog has under exactly this folder needs no walk through the store, which takes minutes on a busy disk (AF-T76).
    private IReadOnlyList<PackLocation>? OnePack(string root, string? filter)
    {
        if (filter?.Split('/') is not [var source, var name] || name == RootPack || IsHousekeeping(name)
            || _sources.Find(source) is not null || _sources.IsGroup(source)) return null;
        var folder = Path.Combine(source, name);
        return db.GetPackByFolder(folder) is { } pack && pack.Id == filter && Directory.Exists(Path.Combine(root, folder))
            ? [new PackLocation(source, name, folder, null)]
            : null;
    }

    private IEnumerable<PackLocation> FindPacks(string root) =>
        Folders(root).SelectMany(folder => FindPacks(root, Path.GetFileName(folder)));

    private IEnumerable<PackLocation> FindPacks(string root, string folder)
    {
        var known = _sources.Find(folder);
        var name = Path.GetFileName(folder);
        if (known is { Whole: true })
        {
            yield return new PackLocation(known.Source, name, folder, known);
            yield break;
        }

        // A folder like Free only groups registered sources: each of its folders is a source.
        var groups = known is null && _sources.IsGroup(folder);
        var source = known?.Source ?? name;
        var packsIn = known?.PacksIn is { } inner ? Path.Combine(folder, inner) : folder;
        var path = Path.Combine(root, packsIn);
        if (!Directory.Exists(path)) yield break;
        if (Directory.EnumerateFiles(path).Any()) yield return new PackLocation(source, RootPack, packsIn, known);
        foreach (var child in Folders(path).Select(child => Path.Combine(packsIn, Path.GetFileName(child))))
        {
            if (!groups) yield return new PackLocation(source, Path.GetFileName(child), child, known);
            else foreach (var pack in FindPacks(root, child)) yield return pack;
        }
    }

    private static IEnumerable<string> Folders(string folder) =>
        Directory.EnumerateDirectories(folder, "*", new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden,
        }).Where(path => !IsHousekeeping(Path.GetFileName(path))).Order(StringComparer.OrdinalIgnoreCase);

    // .git, .DS_Store, and the folder macOS adds to its zips: never assets, and a .git can outweigh its pack.
    private static bool IsHousekeeping(string name) => name.StartsWith('.') || name == "__MACOSX";

    // ---- licences ----

    /// <summary>
    /// The pack's record, with its licence: what a fetch adapter recorded stays. Otherwise a registered licence that
    /// does not allow use stands; then what the pack's own files say; then the registered licence; then unknown.
    /// </summary>
    private PackRecord EnsurePack(string root, PackLocation location)
    {
        var id = $"{location.Source}/{location.Pack}";
        var existing = location.Pack == RootPack ? db.GetPack(id) : db.GetPackByFolder(location.Folder);
        var sourceId = existing?.SourceId ?? location.Source;
        if (db.GetSource(sourceId) is not { } source)
        {
            var known = _sources.Source(sourceId);
            source = new SourceRecord
            {
                Id = sourceId, Name = known?.Name ?? sourceId, Homepage = known?.Homepage, LicenceId = LicencePolicy.UnknownId,
            };
            db.UpsertSource(source);
        }

        if (existing?.FetchedAt is not null && (existing.LicenceId ?? source.LicenceId) != LicencePolicy.UnknownId) return existing;

        var (licence, attribution) = Licence(Path.Combine(root, location.Folder), location.Known);
        var pack = (existing ?? new PackRecord { Id = id, SourceId = sourceId, Name = location.Pack, Folder = location.Folder }) with
        {
            LicenceId = licence, AttributionLine = attribution,
        };
        db.UpsertPack(pack);
        return pack;
    }

    private static (string? LicenceId, string? Attribution) Licence(string folder, KnownFolder? known)
    {
        // A repo's MIT file often covers only its code: when the registry refuses a folder, no file in it can allow it.
        if (known?.Licence is { } stated && !LicencePolicy.IsUsable(LicencePolicy.Known[stated])) return (stated, null);
        var detected = LicenceDetector.Detect(folder);
        return detected.Licence.Id != LicencePolicy.UnknownId
            ? (detected.Licence.Id, detected.AttributionLine ?? known?.Attribution)
            : (known?.Licence, known?.Attribution);
    }

    /// <summary>Why the pack's files may not be used, or null when they may.</summary>
    private string? QuarantineReason(PackRecord pack)
    {
        var source = db.GetSource(pack.SourceId)!;
        var licence = db.GetLicence(pack.LicenceId ?? source.LicenceId);
        if (licence is null || licence.Verdict == LicenceVerdict.Unknown) return NoKnownLicence;
        if (!LicencePolicy.IsUsable(licence)) return $"licence not accepted: {licence.Name}";
        return licence.AttributionRequired && string.IsNullOrWhiteSpace(pack.AttributionLine ?? source.AttributionLine)
            ? $"{licence.Name} needs a credit line and none is known"
            : null;
    }

    /// <summary>Subfolders whose own licence file rejects use, with the reason: their files are held back even in an
    /// accepted pack.</summary>
    private static List<(string Prefix, string Reason)> RejectedSubfolders(string folder, IEnumerable<string> relPaths) =>
        relPaths.Where(path => path.Contains('/') && LicenceDetector.IsLicenceFile(path))
            .Select(path => (Path: path, LicenceDetector.DetectFile(Path.Combine(folder, path)).Licence))
            .Where(found => found.Licence.Verdict == LicenceVerdict.Reject)
            .Select(found => (found.Path[..(found.Path.LastIndexOf('/') + 1)], $"licence not accepted: {found.Licence.Name} ({found.Path})"))
            .ToList();

    // ---- files ----

    private void Save(List<FileRecord> files)
    {
        if (files.Count == 0) return;
        using var transaction = db.BeginTransaction();
        foreach (var file in files) db.UpsertFile(file);
        transaction.Commit();
        files.Clear();
    }

    private IndexCounts IndexPack(string root, PackRecord pack, IndexCounts counts)
    {
        var folder = Path.Combine(root, pack.Folder);
        var files = (IsRootPack(pack) ? Directory.EnumerateFiles(folder) : Directory.EnumerateFiles(folder, "*", AllFiles))
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(IsHousekeeping))
            .Order(StringComparer.Ordinal).ToList();
        var packReason = QuarantineReason(pack);
        var rejected = RejectedSubfolders(folder, files);
        var given = SourceNote.Tags(folder);
        var known = db.GetFiles(pack.Id).ToDictionary(f => f.RelPath, StringComparer.Ordinal);

        // Reading can take minutes and a transaction locks the catalog for every other program: read first, then write.
        var pending = new List<FileRecord>();
        var clock = Stopwatch.StartNew();
        foreach (var relPath in files)
        {
            if (pending.Count >= FilesPerTransaction || clock.Elapsed >= TimePerTransaction)
            {
                Save(pending);
                clock.Restart();
            }
            var reason = packReason ?? rejected.Find(r => relPath.StartsWith(r.Prefix, StringComparison.Ordinal)).Reason;
            known.Remove(relPath, out var before);
            // A package's entries are rows under its own path; they live and die with it.
            var entriesBefore = KindClassifier.FormatOf(relPath) == "unitypackage"
                ? known.Values.Where(f => f.RelPath.StartsWith(relPath + "/", StringComparison.Ordinal)).ToList()
                : [];

            var info = new FileInfo(Path.Combine(folder, relPath));
            DateTimeOffset modified = info.LastWriteTimeUtc;
            if (before is not null && info.Exists && before.Bytes == info.Length && before.Mtime == modified)
            {
                foreach (var entry in entriesBefore) known.Remove(entry.RelPath);
                var changed = 0;
                foreach (var row in entriesBefore.Prepend(before))
                {
                    // Telling sounds from music needs no reading, so a better rule corrects what is already here.
                    var kind = ReferenceEquals(row, before) && KindClassifier.IsAudio(row.Format)
                        ? KindClassifier.Classify($"{pack.Id}/{row.RelPath}", row.DurationSeconds)
                        : row.Kind;
                    if (row.QuarantineReason == reason && row.Kind == kind) continue;
                    var now = row with { Kind = kind, Quarantined = reason is not null, QuarantineReason = reason };
                    pending.Add(now with { Tags = kind == row.Kind ? row.Tags : Tagger.Tags(now, given) });
                    changed++;
                }
                counts = counts with { Updated = counts.Updated + changed, Unchanged = counts.Unchanged + 1 + entriesBefore.Count - changed };
                continue;
            }

            if (Read(pack, relPath, info, modified) is not { } record)
            {
                foreach (var entry in entriesBefore) known.Remove(entry.RelPath);
                counts = counts with { Unreadable = counts.Unreadable + 1 };
                continue;
            }
            foreach (var row in PackageEntries(record, info.FullName).Prepend(record))
            {
                var existed = ReferenceEquals(row, record) ? before is not null : known.Remove(row.RelPath);
                pending.Add(row with { Tags = Tagger.Tags(row, given), Quarantined = reason is not null, QuarantineReason = reason });
                counts = existed ? counts with { Updated = counts.Updated + 1 } : counts with { Added = counts.Added + 1 };
            }
        }
        Save(pending);
        return Drop(known.Values, counts);
    }

    private FileRecord? Read(PackRecord pack, string relPath, FileInfo info, DateTimeOffset modified)
    {
        try
        {
            string hash;
            using (var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                (int)Math.Clamp(info.Length, 1, HashBuffer), FileOptions.SequentialScan)) hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            var timedOut = false;
            var record = FileProbe.Fill(new FileRecord
            {
                PackId = pack.Id, RelPath = relPath, Bytes = info.Length, Mtime = modified, Sha256 = hash,
            }, info.FullName, CountTriangles);
            // Without a time the file never looks unchanged, so the next run tries it again (AF-T75).
            if (timedOut) record = record with { Mtime = null };
            return record.Format == "prefab" && PrefabProbe.Probe(info.FullName) is { } prefab
                ? record with { Kind = prefab.Kind, HasParticleSystem = prefab.HasParticleSystem }
                : record;

            int? CountTriangles(string path)
            {
                try
                {
                    return (countTriangles ?? MeshProbe.Probe)(path);
                }
                catch (TimeoutException)
                {
                    timedOut = true;
                    return null;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IEnumerable<FileRecord> PackageEntries(FileRecord package, string fullPath)
    {
        if (package.Format != "unitypackage" || UnityPackageProbe.Probe(fullPath) is not { } contents) return [];
        return contents.Entries.DistinctBy(entry => entry.Path).Select(entry => new FileRecord
        {
            PackId = package.PackId,
            RelPath = $"{package.RelPath}/{entry.Path}",
            Kind = entry.Kind,
            Format = KindClassifier.FormatOf(entry.Path),
            Bytes = entry.Bytes,
            Mtime = package.Mtime,
            HasParticleSystem = entry.HasParticleSystem,
        });
    }

    private IndexCounts Drop(IEnumerable<FileRecord> gone, IndexCounts counts)
    {
        using var transaction = db.BeginTransaction();
        foreach (var file in gone)
            counts = db.DeleteFile(file.Id)
                ? counts with { Removed = counts.Removed + 1 }
                : counts with { MissingInUse = counts.MissingInUse + 1 };
        transaction.Commit();
        return counts;
    }
}
