namespace MindAttic.AssetForge.Library;

/// <summary>Derives a file's search tags from its pack, folders, name and measurements (AF-T44).</summary>
public static class Tagger
{
    /// <summary>Audio up to this long is tagged <c>short</c>.</summary>
    public const double ShortSeconds = 2;

    /// <summary>Audio at least this long is tagged <c>long</c>.</summary>
    public const double LongSeconds = 30;

    // Words that say nothing about what a file is.
    private static readonly HashSet<string> Noise = new(
        ("a an and of the with for to in final copy new old version ver vol volume edition file files asset assets " +
         "pack packs package bundle collection free sample samples demo root unitypackage").Split(' '),
        StringComparer.Ordinal);

    /// <summary>Lower-case tags without repeats, path words first, then what the probes measured.</summary>
    public static IReadOnlyList<string> Tags(FileRecord file)
    {
        var tags = new List<string>();
        void Add(string tag)
        {
            if (!tags.Contains(tag)) tags.Add(tag);
        }

        var path = $"{file.PackId}/{Path.ChangeExtension(file.RelPath, null)}";
        foreach (var word in LibraryDb.PathWords(path, includeJoined: false))
            if (word.Length > 1 && !Noise.Contains(word) && !word.All(char.IsDigit))
                Add(Singular(word));

        if (file.DurationSeconds is <= ShortSeconds) Add("short");
        if (file.DurationSeconds is >= LongSeconds) Add("long");
        if (file.Channels is 1) Add("mono");
        if (file.Channels is 2) Add("stereo");
        if (file.HasParticleSystem is true) Add("particle");
        if (Math.Max(file.Width ?? 0, file.Height ?? 0) is >= 1024 and var side)
            Add(side switch { >= 8192 => "8k", >= 4096 => "4k", >= 2048 => "2k", _ => "1k" });
        return tags;
    }

    /// <summary>A simple English plural as its singular (<c>swords</c>, <c>boxes</c>, <c>bodies</c>); other words as they are.</summary>
    internal static string Singular(string word)
    {
        if (word.Length <= 3 || word[^1] != 's') return word;
        if (word.EndsWith("ies", StringComparison.Ordinal) && word.Length > 4) return word[..^3] + "y";
        if (word.EndsWith("sses", StringComparison.Ordinal) || word.EndsWith("xes", StringComparison.Ordinal)
            || word.EndsWith("ches", StringComparison.Ordinal) || word.EndsWith("shes", StringComparison.Ordinal))
            return word[..^2];
        return word[^2] is 's' or 'u' or 'i' ? word : word[..^1];
    }
}
