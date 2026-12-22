using System.Formats.Tar;
using System.IO.Compression;

namespace MindAttic.AssetForge.Library.Probes;

/// <summary>One asset in a <c>.unitypackage</c>.</summary>
/// <param name="Path">Its project path, e.g. <c>Assets/Fx/Fire.prefab</c>.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="Kind">What it is.</param>
/// <param name="HasParticleSystem">For a prefab, whether it holds a particle system; else null.</param>
public sealed record UnityPackageEntry(string Path, long Bytes, AssetKind Kind, bool? HasParticleSystem);

/// <summary>What a <c>.unitypackage</c> holds.</summary>
/// <param name="Entries">Its assets, in path order.</param>
/// <param name="RejectedPaths">Path names that point outside the project, left out of <paramref name="Entries"/>.</param>
public sealed record UnityPackageContents(IReadOnlyList<UnityPackageEntry> Entries, IReadOnlyList<string> RejectedPaths);

/// <summary>
/// Reads a <c>.unitypackage</c> (AF-T43): a gzipped tar with one folder per asset GUID, holding the asset's content
/// (<c>asset</c>) and its project path (<c>pathname</c>). A folder has no <c>asset</c>.
/// </summary>
public static class UnityPackageProbe
{
    /// <summary>The most <see cref="Extract"/> writes unless told otherwise.</summary>
    public const long DefaultMaxBytes = 20L * 1024 * 1024 * 1024;

    private const int MaxPathnameBytes = 4096;
    private static readonly char[] ForbiddenInNames = ['<', '>', ':', '"', '|', '?', '*'];

    /// <summary>The package's assets, without writing any to disk; null when the file is not a readable package.</summary>
    public static UnityPackageContents? Probe(string packagePath)
    {
        try
        {
            using var stream = File.OpenRead(packagePath);
            return Read(stream);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    /// <summary>The same, over a stream; throws when it is not a gzipped tar.</summary>
    public static UnityPackageContents Read(Stream package)
    {
        var assets = new Dictionary<string, (long Bytes, PrefabInfo Prefab)>(StringComparer.Ordinal);
        var paths = ReadPaths(package, (guid, entry) =>
            // An asset usually comes before its path name, so its content is looked at before its type is known.
            assets[guid] = (entry.Length, entry.DataStream is { } data ? PrefabProbe.Inspect(data) : new PrefabInfo(false, 0, 0, 0)));

        var entries = new List<UnityPackageEntry>();
        var rejected = new List<string>();
        foreach (var (guid, path) in paths)
        {
            if (!assets.TryGetValue(guid, out var asset)) continue;
            if (!IsSafe(path))
            {
                rejected.Add(path);
                continue;
            }
            var isPrefab = KindClassifier.FormatOf(path) == "prefab";
            entries.Add(new UnityPackageEntry(path, asset.Bytes,
                isPrefab ? asset.Prefab.Kind : KindClassifier.Classify(path),
                isPrefab ? asset.Prefab.HasParticleSystem : null));
        }
        return new UnityPackageContents(entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToList(), rejected);
    }

    /// <summary>
    /// Writes the package's assets under <paramref name="destination"/> at their project paths and returns the files
    /// written. The folder must be new or empty. Paths that would leave it are skipped; more than
    /// <paramref name="maxBytes"/> of content is refused before that asset is written.
    /// </summary>
    public static IReadOnlyList<string> Extract(string packagePath, string destination, long maxBytes = DefaultMaxBytes)
    {
        var root = Path.GetFullPath(destination);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new IOException($"{root} is not empty: a package is only extracted into a new folder");

        Dictionary<string, string> paths;
        using (var stream = File.OpenRead(packagePath)) paths = ReadPaths(stream);

        var written = new List<string>();
        long total = 0;
        using var package = File.OpenRead(packagePath);
        ReadPaths(package, (guid, entry) =>
        {
            if (!paths.TryGetValue(guid, out var path) || !IsSafe(path) || entry.DataStream is null) return;
            var target = Path.GetFullPath(Path.Combine(root, path));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(target)) return; // Two GUIDs with one path: the first wins.
            total += entry.Length;
            if (total > maxBytes) throw new InvalidDataException($"{packagePath} holds more than {maxBytes} bytes");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var file = new FileStream(target, FileMode.CreateNew);
            entry.DataStream.CopyTo(file);
            written.Add(target);
        });
        return written;
    }

    /// <summary>Whether a path name stays inside the folder it is extracted to, on any system.</summary>
    internal static bool IsSafe(string path) =>
        path.Length > 0
        && path.IndexOfAny(ForbiddenInNames) < 0
        && !path.Any(char.IsControl)
        && path.Split('/', '\\').All(part => part.Length > 0 && part.Trim(' ', '.').Length > 0);

    private static bool IsUnreadable(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException;

    private static Dictionary<string, string> ReadPaths(Stream package, Action<string, TarEntry>? onAsset = null)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        using var gzip = new GZipStream(package, CompressionMode.Decompress, leaveOpen: true);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
            var parts = entry.Name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var guid = parts[^2];
            if (parts[^1] == "asset") onAsset?.Invoke(guid, entry);
            else if (parts[^1] == "pathname" && entry.DataStream is { } data)
            {
                var buffer = new byte[MaxPathnameBytes];
                var read = data.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                // Older packages follow the path with a second line ("00").
                paths[guid] = System.Text.Encoding.UTF8.GetString(buffer, 0, read).Split('\n')[0].TrimEnd('\r');
            }
        }
        return paths;
    }
}
