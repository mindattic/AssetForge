using System.Text.Json;

namespace MindAttic.AssetForge.Library;

/// <summary>A source the registry names.</summary>
public sealed record KnownSource
{
    /// <summary>Its id in the catalog.</summary>
    public required string Id { get; init; }
    /// <summary>Its display name.</summary>
    public required string Name { get; init; }
    /// <summary>Its home page.</summary>
    public string? Homepage { get; init; }
}

/// <summary>What is known of one folder of the store.</summary>
public sealed record KnownFolder
{
    /// <summary>The folder, relative to the store root, with forward slashes.</summary>
    public required string Folder { get; init; }
    /// <summary>The id of the source it came from.</summary>
    public required string Source { get; init; }
    /// <summary>Its licence id. One that does not allow use holds whatever the folder's own files say; <c>unknown</c>
    /// means it was looked at and is not settled. Left out, each pack's own files decide.</summary>
    public string? Licence { get; init; }
    /// <summary>The credit line, when the licence needs one and the packs do not give their own.</summary>
    public string? Attribution { get; init; }
    /// <summary>Whether the whole folder is one pack, rather than a folder of packs.</summary>
    public bool Whole { get; init; }
    /// <summary>The subfolder holding the packs, when they are not at the top; nothing else in the folder is indexed.</summary>
    public string? PacksIn { get; init; }
    /// <summary>Where the licence was read, and anything else worth knowing.</summary>
    public string? Notes { get; init; }
}

/// <summary>
/// The registry of what is in the store that did not come through a fetch adapter (AF-T48): which source each folder is
/// from and under which licence. The shipped one is <c>Library/Data/known-sources.json</c>.
/// </summary>
public sealed class KnownSources
{
    private static readonly Lazy<KnownSources> Shipped = new(() =>
    {
        using var stream = typeof(KnownSources).Assembly.GetManifestResourceStream("known-sources.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    private readonly Dictionary<string, KnownSource> _sources;
    private readonly Dictionary<string, KnownFolder> _folders;

    private KnownSources(IEnumerable<KnownSource> sources, IEnumerable<KnownFolder> folders)
    {
        _sources = sources.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        _folders = folders.ToDictionary(f => f.Folder, StringComparer.OrdinalIgnoreCase);
        foreach (var folder in _folders.Values)
        {
            if (!_sources.ContainsKey(folder.Source))
                throw new InvalidDataException($"{folder.Folder}: source \"{folder.Source}\" is not registered");
            if (folder.Licence is { } licence && !LicencePolicy.Known.ContainsKey(licence))
                throw new InvalidDataException($"{folder.Folder}: unknown licence id \"{licence}\"");
        }
    }

    /// <summary>The shipped registry.</summary>
    public static KnownSources Default => Shipped.Value;

    /// <summary>Every registered folder.</summary>
    public IReadOnlyCollection<KnownFolder> Folders => _folders.Values;

    /// <summary>Reads a registry; throws when it names a source or licence that does not exist.</summary>
    public static KnownSources Parse(string json)
    {
        var file = JsonSerializer.Deserialize<RegistryFile>(json, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("the source registry is empty");
        return new KnownSources(file.Sources, file.Folders);
    }

    /// <summary>What is known of this folder (relative to the store root), or null.</summary>
    public KnownFolder? Find(string folder) => _folders.GetValueOrDefault(Normalize(folder));

    /// <summary>Whether registered folders lie inside this one.</summary>
    public bool IsGroup(string folder)
    {
        var prefix = Normalize(folder) + "/";
        return _folders.Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The registered source with this id, or null.</summary>
    public KnownSource? Source(string id) => _sources.GetValueOrDefault(id);

    private static string Normalize(string folder) => folder.Replace('\\', '/').Trim('/');

    private sealed record RegistryFile(IReadOnlyList<KnownSource> Sources, IReadOnlyList<KnownFolder> Folders);
}
