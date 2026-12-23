namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>Reads a pack's folder outside the store (AF-T50). Links in it are not followed, so nothing outside it is copied.</summary>
internal static class LocalFolder
{
    // What qBittorrent and browsers call a file that is still being downloaded.
    private static readonly string[] Unfinished = [".!qb", ".parts", ".part", ".crdownload"];

    private static readonly EnumerationOptions AllFiles = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    /// <summary>Whether this is a folder of its own, not a link to another.</summary>
    public static bool IsPlain(string folder) => !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);

    /// <summary>The bytes in a file, or in everything under a folder.</summary>
    public static long Size(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", AllFiles).Sum(f => f.Length) : new FileInfo(path).Length;

    /// <summary>Copies everything under <paramref name="from"/> into <paramref name="to"/>; a folder still being
    /// downloaded is refused.</summary>
    public static void Copy(string from, string to, FreeSpaceGuard guard)
    {
        var files = Directory.EnumerateFiles(from, "*", AllFiles).ToList();
        if (files.Find(f => Unfinished.Contains(Path.GetExtension(f).ToLowerInvariant())) is { } partial)
            throw new FetchException($"{from}: still being downloaded ({Path.GetFileName(partial)})");
        guard.CheckSpace(Size(from));
        foreach (var file in files)
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
