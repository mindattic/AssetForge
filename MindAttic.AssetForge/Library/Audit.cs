namespace MindAttic.AssetForge.Library;

/// <summary>A usage an audit has something to say about.</summary>
public sealed record AuditedUsage(string Game, string Cue, string Path, string Note);

/// <summary>What is wrong, or worth knowing, about the library and what games use from it (AF-T45).</summary>
public sealed record Audit
{
    /// <summary>Files with no known licence.</summary>
    public required int UnknownLicence { get; init; }
    /// <summary>Files held back for any other reason: a rejected licence, or a missing credit line.</summary>
    public required int Rejected { get; init; }
    /// <summary>Both, by pack and reason.</summary>
    public required IReadOnlyList<QuarantinedFiles> Quarantined { get; init; }
    /// <summary>Usages of quarantined files, or of files whose licence no longer allows use: a game must not ship these.</summary>
    public required IReadOnlyList<AuditedUsage> UsedNotAllowed { get; init; }
    /// <summary>Usages of files that must stay out of public repos (they belong in MindAttic.Assets).</summary>
    public required IReadOnlyList<AuditedUsage> UsedNotRedistributable { get; init; }
    /// <summary>Usages of files no longer on disk.</summary>
    public required IReadOnlyList<AuditedUsage> UsedMissing { get; init; }
    /// <summary>Usages sharing the same content with another cue of the same game.</summary>
    public required IReadOnlyList<AuditedUsage> UsedTwice { get; init; }

    /// <summary>False when a game uses a file it may not.</summary>
    public bool Ok => UsedNotAllowed.Count == 0;

    /// <summary>Audits the whole catalog and every game's usages.</summary>
    public static Audit Run(LibraryDb db)
    {
        var quarantined = db.GetQuarantined();
        var used = db.GetGames().SelectMany(db.GetUsages).Select(usage => (Usage: usage, Hit: db.GetHit(usage.FileId)!)).ToList();
        var unknown = quarantined.Where(q => q.Reason == LibraryIndexer.NoKnownLicence).Sum(q => q.Files);
        return new Audit
        {
            UnknownLicence = unknown,
            Rejected = quarantined.Sum(q => q.Files) - unknown,
            Quarantined = quarantined,
            UsedNotAllowed = used.Where(u => u.Hit.File.Quarantined || !LicencePolicy.IsUsable(u.Hit.Licence))
                .Select(u => Note(u, u.Hit.File.QuarantineReason ?? $"licence not accepted: {u.Hit.Licence?.Name ?? "none"}")).ToList(),
            UsedNotRedistributable = used.Where(u => u.Hit.Licence is { RedistributionOk: false } && LicencePolicy.IsUsable(u.Hit.Licence))
                .Select(u => Note(u, $"{u.Hit.Licence!.Name}: keep the file in a private repo")).ToList(),
            UsedMissing = used.Where(u => !OnDisk(u.Hit.FullPath)).Select(u => Note(u, "not on disk")).ToList(),
            UsedTwice = used.GroupBy(u => (u.Usage.Game, Content: u.Hit.File.DuplicateOf ?? u.Hit.File.Id))
                .Where(group => group.Count() > 1)
                .SelectMany(group => group.Select(u => Note(u, $"same content as {string.Join(", ", group.Where(o => o != u).Select(o => o.Usage.CueId))}")))
                .ToList(),
        };
    }

    private static AuditedUsage Note((UsageRecord Usage, LibraryHit Hit) used, string note) =>
        new(used.Usage.Game, used.Usage.CueId, used.Hit.FullPath, note);

    // An asset inside a .unitypackage is on disk when the package is.
    private static bool OnDisk(string path)
    {
        const string package = ".unitypackage";
        var inside = path.IndexOf(package + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return File.Exists(inside < 0 ? path : path[..(inside + package.Length)]);
    }
}
