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
/// files being its pack <c>_root</c>. Only the catalog is written; nothing on disk is ever changed.
/// </summary>
/// <param name="db">The catalog.</param>
/// <param name="countTriangles">Counts a model's triangles; <see cref="MeshProbe.Probe"/> unless given. That one runs in
/// this process, which some damaged models end: pass <see cref="MeshWorker.Count"/> to index files of any origin.</param>
public sealed class LibraryIndexer(LibraryDb db, Func<string, int?>? countTriangles = null)
{
    /// <summary>The pack holding a source folder's own loose files.</summary>
    public const string RootPack = "_root";

    /// <summary>The quarantine reason of files no licence was found for.</summary>
    public const string NoKnownLicence = "no known licence";

    private const int FilesPerTransaction = 500;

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

        var folders = FindPacks(root).Where(p => Matches(p.Source + "/" + p.Pack, packFilter)).ToList();
        var counts = new IndexCounts();
        var indexed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (source, name) in folders)
        {
            var pack = EnsurePack(root, source, name);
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

        db.LinkDuplicates();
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

    private static IEnumerable<(string Source, string Pack)> FindPacks(string root)
    {
        foreach (var source in Folders(root))
        {
            var name = Path.GetFileName(source);
            if (Directory.EnumerateFiles(source).Any()) yield return (name, RootPack);
            foreach (var pack in Folders(source)) yield return (name, Path.GetFileName(pack));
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
    /// The pack's record, with its licence: what a fetch adapter recorded stays; otherwise what the pack's own files
    /// say, else its source's licence, else unknown.
    /// </summary>
    private PackRecord EnsurePack(string root, string source, string name)
    {
        var folder = name == RootPack ? source : Path.Combine(source, name);
        var existing = name == RootPack ? db.GetPack($"{source}/{RootPack}") : db.GetPackByFolder(folder);
        var sourceId = existing?.SourceId ?? source;
        if (db.GetSource(sourceId) is not { } sourceRecord)
        {
            sourceRecord = new SourceRecord { Id = sourceId, Name = source, LicenceId = LicencePolicy.UnknownId };
            db.UpsertSource(sourceRecord);
        }

        var recorded = existing?.LicenceId ?? sourceRecord.LicenceId;
        if (existing?.FetchedAt is not null && recorded != LicencePolicy.UnknownId) return existing;

        var detected = LicenceDetector.Detect(Path.Combine(root, folder));
        var known = detected.Licence.Id != LicencePolicy.UnknownId;
        var pack = (existing ?? new PackRecord { Id = $"{source}/{name}", SourceId = sourceId, Name = name, Folder = folder }) with
        {
            LicenceId = known ? detected.Licence.Id : null,
            AttributionLine = known ? detected.AttributionLine : null,
        };
        db.UpsertPack(pack);
        return pack;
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

    private IndexCounts IndexPack(string root, PackRecord pack, IndexCounts counts)
    {
        var folder = Path.Combine(root, pack.Folder);
        var files = (IsRootPack(pack) ? Directory.EnumerateFiles(folder) : Directory.EnumerateFiles(folder, "*", AllFiles))
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(IsHousekeeping))
            .Order(StringComparer.Ordinal).ToList();
        var packReason = QuarantineReason(pack);
        var rejected = RejectedSubfolders(folder, files);
        var known = db.GetFiles(pack.Id).ToDictionary(f => f.RelPath, StringComparer.Ordinal);

        foreach (var batch in files.Chunk(FilesPerTransaction))
        {
            using var transaction = db.BeginTransaction();
            foreach (var relPath in batch)
            {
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
                    foreach (var row in entriesBefore.Prepend(before).Where(row => row.QuarantineReason != reason))
                    {
                        db.UpsertFile(row with { Quarantined = reason is not null, QuarantineReason = reason });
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
                    db.UpsertFile(row with { Tags = Tagger.Tags(row), Quarantined = reason is not null, QuarantineReason = reason });
                    counts = existed ? counts with { Updated = counts.Updated + 1 } : counts with { Added = counts.Added + 1 };
                }
            }
            transaction.Commit();
        }
        return Drop(known.Values, counts);
    }

    private FileRecord? Read(PackRecord pack, string relPath, FileInfo info, DateTimeOffset modified)
    {
        try
        {
            string hash;
            using (var stream = info.OpenRead()) hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            var record = FileProbe.Fill(new FileRecord
            {
                PackId = pack.Id, RelPath = relPath, Bytes = info.Length, Mtime = modified, Sha256 = hash,
            }, info.FullName, countTriangles);
            return record.Format == "prefab" && PrefabProbe.Probe(info.FullName) is { } prefab
                ? record with { Kind = prefab.Kind, HasParticleSystem = prefab.HasParticleSystem }
                : record;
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
