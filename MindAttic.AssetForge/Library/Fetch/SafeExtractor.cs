using System.IO.Compression;
using System.Text.RegularExpressions;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>Unpacks an untrusted zip. An entry that points outside the folder refuses the whole archive; nothing in it is
/// ever run, and links in it come out as plain files.</summary>
public static partial class SafeExtractor
{
    private static readonly string[] OtherArchives = [".7z", ".rar", ".gz", ".tgz", ".tar", ".bz2", ".xz"];

    /// <summary>Whether this is an archive to unpack; throws for a kind that is not supported.</summary>
    public static bool IsArchive(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (OtherArchives.Contains(extension)) throw new FetchException($"{name}: only .zip archives can be unpacked");
        return extension == ".zip";
    }

    /// <summary>Unpacks into <paramref name="folder"/> and returns the bytes written. <paramref name="guard"/> checks the
    /// space first.</summary>
    public static long Extract(string archivePath, string folder, FreeSpaceGuard guard)
    {
        var root = Path.GetFullPath(folder);
        try
        {
            using var zip = ZipFile.OpenRead(archivePath);
            var entries = zip.Entries.Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')).ToList();
            foreach (var entry in entries)
                if (!IsSafe(entry.FullName))
                    throw new FetchException($"{Path.GetFileName(archivePath)}: refused, it has an unsafe entry \"{entry.FullName}\"");

            var stated = entries.Sum(e => e.Length);
            guard.CheckSpace(stated);
            long written = 0;
            var buffer = new byte[1024 * 1024];
            foreach (var entry in entries)
            {
                var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('\\', '/')));
                if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new FetchException($"{Path.GetFileName(archivePath)}: refused, \"{entry.FullName}\" leaves the folder");
                if (File.Exists(target)) continue; // Two entries with one name: the first wins.
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var source = entry.Open();
                using var file = new FileStream(target, FileMode.CreateNew);
                for (int read; (read = source.Read(buffer)) > 0;)
                {
                    written += read;
                    if (written > stated) throw new FetchException($"{Path.GetFileName(archivePath)}: refused, it unpacks to more than it states");
                    file.Write(buffer, 0, read);
                }
            }
            return written;
        }
        catch (InvalidDataException ex)
        {
            throw new FetchException($"{Path.GetFileName(archivePath)}: {ex.Message}");
        }
    }

    /// <summary>Whether a name is a plain relative path Windows can hold.</summary>
    internal static bool IsSafe(string path) =>
        UnityPackageProbe.IsSafe(path) && !path.Split('/', '\\').Any(part => Device().IsMatch(part));

    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Device();
}
