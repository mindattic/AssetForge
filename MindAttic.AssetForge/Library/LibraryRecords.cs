namespace MindAttic.AssetForge.Library;

/// <summary>Where the asset library lives: the raw, unzipped store and its SQLite catalog.</summary>
public sealed record LibraryOptions
{
    /// <summary>The store's default root on the owner's machine.</summary>
    public const string DefaultRoot = @"R:\Assets";

    /// <summary>The store root: packs land in <c>&lt;Root&gt;\&lt;source&gt;\&lt;pack&gt;\...</c>.</summary>
    public string Root { get; init; } = DefaultRoot;

    /// <summary>The catalog file; <c>&lt;Root&gt;\library.db</c> unless set.</summary>
    public string? CatalogPath { get; init; }

    /// <summary>The catalog file this resolves to.</summary>
    public string ResolvedCatalogPath => CatalogPath ?? Path.Combine(Root, "library.db");
}

/// <summary>What a catalogued file is, stored as its kebab-case name (<c>vfx-prefab</c>).</summary>
public enum AssetKind
{
    /// <summary>A sound effect.</summary>
    Sfx,
    /// <summary>A music track.</summary>
    Music,
    /// <summary>A prefab holding a particle system.</summary>
    VfxPrefab,
    /// <summary>A texture or flipbook a particle system draws.</summary>
    VfxTexture,
    /// <summary>A 2D sprite or sprite sheet.</summary>
    Sprite,
    /// <summary>A 3D model.</summary>
    Mesh,
    /// <summary>A surface texture.</summary>
    Texture,
    /// <summary>A material definition.</summary>
    Material,
    /// <summary>A font.</summary>
    Font,
    /// <summary>A UI icon.</summary>
    Icon,
    /// <summary>A shader.</summary>
    Shader,
    /// <summary>An animation clip.</summary>
    Anim,
    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>The licence gate's verdict on a licence, stored as its kebab-case name (<c>accept-attribution</c>).</summary>
public enum LicenceVerdict
{
    /// <summary>Not yet judged: its files are never used.</summary>
    Unknown,
    /// <summary>Usable with no attribution (CC0, public domain).</summary>
    Accept,
    /// <summary>Usable when credited (CC-BY, OFL).</summary>
    AcceptAttribution,
    /// <summary>Not usable (NC, ND, SA for art, copyrighted).</summary>
    Reject,
}

/// <summary>A licence the catalog knows (<c>cc0</c>, <c>cc-by-4.0</c>, <c>sonniss-gdc</c>...).</summary>
public sealed record LicenceRecord
{
    /// <summary>The licence's id, e.g. <c>cc-by-4.0</c>.</summary>
    public required string Id { get; init; }
    /// <summary>Its display name.</summary>
    public required string Name { get; init; }
    /// <summary>Where its text lives.</summary>
    public string? Url { get; init; }
    /// <summary>Whether a user must credit the author.</summary>
    public bool AttributionRequired { get; init; }
    /// <summary>Whether a commercial game may use it.</summary>
    public bool CommercialOk { get; init; }
    /// <summary>Whether the files themselves may be redistributed (a public repo); false keeps them private.</summary>
    public bool RedistributionOk { get; init; }
    /// <summary>The licence gate's verdict.</summary>
    public LicenceVerdict Verdict { get; init; } = LicenceVerdict.Unknown;
}

/// <summary>A site or publisher assets are fetched from (Kenney, Poly Haven...).</summary>
public sealed record SourceRecord
{
    /// <summary>The source's id, also its folder under the store root.</summary>
    public required string Id { get; init; }
    /// <summary>Its display name.</summary>
    public required string Name { get; init; }
    /// <summary>Its home page.</summary>
    public string? Homepage { get; init; }
    /// <summary>The licence its packs carry unless a pack says otherwise.</summary>
    public required string LicenceId { get; init; }
    /// <summary>Where the source states its terms.</summary>
    public string? LicenceUrl { get; init; }
    /// <summary>Whether its assets must be credited.</summary>
    public bool AttributionRequired { get; init; }
    /// <summary>The credit line to print, when one is required.</summary>
    public string? AttributionLine { get; init; }
    /// <summary>Whether a commercial game may use its assets.</summary>
    public bool CommercialOk { get; init; }
    /// <summary>Whether its files may be redistributed.</summary>
    public bool RedistributionOk { get; init; }
    /// <summary>When it was last fetched.</summary>
    public DateTimeOffset? FetchedAt { get; init; }
    /// <summary>Anything the terms say that the flags do not.</summary>
    public string? TermsNotes { get; init; }
}

/// <summary>One downloaded bundle of a source, unzipped into its own folder.</summary>
public sealed record PackRecord
{
    /// <summary>The pack's id, e.g. <c>kenney/ui-pack</c>.</summary>
    public required string Id { get; init; }
    /// <summary>The source it came from.</summary>
    public required string SourceId { get; init; }
    /// <summary>Its display name.</summary>
    public required string Name { get; init; }
    /// <summary>Its folder, relative to the store root.</summary>
    public required string Folder { get; init; }
    /// <summary>Where it was downloaded from.</summary>
    public string? Url { get; init; }
    /// <summary>Its version or ETag, to tell whether a refetch is needed.</summary>
    public string? Version { get; init; }
    /// <summary>A licence that overrides the source's.</summary>
    public string? LicenceId { get; init; }
    /// <summary>A credit line that overrides the source's.</summary>
    public string? AttributionLine { get; init; }
    /// <summary>When it was fetched.</summary>
    public DateTimeOffset? FetchedAt { get; init; }
    /// <summary>Its downloaded size.</summary>
    public long Bytes { get; init; }
}

/// <summary>One file in a pack, with what the probes measured.</summary>
public sealed record FileRecord
{
    /// <summary>The catalog's id; 0 before the file is first upserted.</summary>
    public long Id { get; init; }
    /// <summary>The pack holding it.</summary>
    public required string PackId { get; init; }
    /// <summary>Its path inside the pack's folder, with forward slashes.</summary>
    public required string RelPath { get; init; }
    /// <summary>What it is.</summary>
    public AssetKind Kind { get; init; } = AssetKind.Other;
    /// <summary>Its format, usually the lower-case extension without the dot.</summary>
    public string? Format { get; init; }
    /// <summary>Its size.</summary>
    public long Bytes { get; init; }
    /// <summary>Its last write time.</summary>
    public DateTimeOffset? Mtime { get; init; }
    /// <summary>Its content hash, lower-case hex.</summary>
    public string? Sha256 { get; init; }
    /// <summary>The file it duplicates byte for byte, if any.</summary>
    public long? DuplicateOf { get; init; }
    /// <summary>Audio length.</summary>
    public double? DurationSeconds { get; init; }
    /// <summary>Audio channels.</summary>
    public int? Channels { get; init; }
    /// <summary>Audio sample rate.</summary>
    public int? SampleRate { get; init; }
    /// <summary>Image width.</summary>
    public int? Width { get; init; }
    /// <summary>Image height.</summary>
    public int? Height { get; init; }
    /// <summary>Mesh triangle count.</summary>
    public int? TriCount { get; init; }
    /// <summary>Whether a prefab holds a particle system.</summary>
    public bool? HasParticleSystem { get; init; }
    /// <summary>Search tags from names, folders and metadata.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
    /// <summary>Whether the file is held back from use (unknown licence and the like).</summary>
    public bool Quarantined { get; init; }
    /// <summary>Why it is quarantined.</summary>
    public string? QuarantineReason { get; init; }
}

/// <summary>A game using a file for one of its cues, so its credits list what it actually ships.</summary>
public sealed record UsageRecord
{
    /// <summary>The game's id.</summary>
    public required string Game { get; init; }
    /// <summary>The file used.</summary>
    public required long FileId { get; init; }
    /// <summary>The game's cue or asset id; one file per game and cue.</summary>
    public required string CueId { get; init; }
    /// <summary>When the usage was recorded.</summary>
    public DateTimeOffset AddedAt { get; init; }
}

/// <summary>One search result: the file, where it came from and the licence it is under.</summary>
public sealed record LibraryHit
{
    /// <summary>The file.</summary>
    public required FileRecord File { get; init; }
    /// <summary>Its pack.</summary>
    public required string PackName { get; init; }
    /// <summary>Its source.</summary>
    public required string SourceId { get; init; }
    /// <summary>The licence in force: the pack's override, else the source's.</summary>
    public LicenceRecord? Licence { get; init; }
    /// <summary>The credit line in force: the pack's override, else the source's.</summary>
    public string? AttributionLine { get; init; }
    /// <summary>The full path on disk: store root, pack folder, relative path.</summary>
    public required string FullPath { get; init; }
    /// <summary>FTS5 bm25 rank; lower is better, 0 when no words were given.</summary>
    public double Rank { get; init; }
}

/// <summary>How many of a pack's files are quarantined for one reason.</summary>
public sealed record QuarantinedFiles(string PackId, string Reason, int Files);

/// <summary>The filters <see cref="LibraryDb.Search"/> takes beside its words.</summary>
public sealed record LibrarySearch
{
    /// <summary>Only files of this kind.</summary>
    public AssetKind? Kind { get; init; }
    /// <summary>Only files at most this long; files with no measured length are left out.</summary>
    public double? MaxSeconds { get; init; }
    /// <summary>Only files under this licence id (the pack's override, else the source's).</summary>
    public string? LicenceId { get; init; }
    /// <summary>Include quarantined files.</summary>
    public bool IncludeQuarantined { get; init; }
    /// <summary>The most rows to return.</summary>
    public int Limit { get; init; } = 50;
}
