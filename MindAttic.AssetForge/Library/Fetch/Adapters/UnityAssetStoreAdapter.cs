using System.Globalization;

namespace MindAttic.AssetForge.Library.Fetch.Adapters;

/// <summary>The Unity Asset Store packages Unity already downloaded on this PC (AF-T60). Each is a pack named
/// <c>publisher - package</c>; nothing is downloaded.</summary>
/// <param name="from">A package, or a folder of them; Unity's cache unless given.</param>
public sealed class UnityAssetStoreAdapter(string? from) : LocalArchiveAdapter(from ?? Cache)
{
    /// <summary>The source's id.</summary>
    public const string Id = "UnityAssetStore";

    // ASSETSTORE_CACHE_PATH is Unity's own setting for moving the cache.
    private static string Cache => Path.Combine(
        Environment.GetEnvironmentVariable("ASSETSTORE_CACHE_PATH") is { Length: > 0 } moved ? moved
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unity"), "Asset Store-5.x");

    /// <inheritdoc/>
    public override SourceRecord Source { get; } = new()
    {
        Id = Id,
        Name = "Unity Asset Store",
        Homepage = "https://assetstore.unity.com",
        LicenceId = "unity-asset-store-eula",
        LicenceUrl = LicencePolicy.Known["unity-asset-store-eula"].Url,
        CommercialOk = true,
        RedistributionOk = false,
        TermsNotes = "Packages the owner has on their account, under the Asset Store EULA: for use inside games, never passed on as assets.",
    };

    /// <inheritdoc/>
    protected override string Pattern => "*.unitypackage";

    /// <summary>The cache is <c>publisher\category\package.unitypackage</c>.</summary>
    protected override int Depth => 2;

    /// <inheritdoc/>
    protected override FetchPack? PackOf(string path)
    {
        if (!File.Exists(path) || !path.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase)) return null;
        var title = Path.GetFileNameWithoutExtension(path);
        var publisher = new FileInfo(path).Directory?.Parent?.Name;
        return new FetchPack
        {
            Name = publisher is null ? title : $"{publisher} - {title}",
            Title = title,
            Url = Source.Homepage,
            Version = File.GetLastWriteTimeUtc(path).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
    }
}
