using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library;

/// <summary>
/// The licence gate (AF-T41): the licences the asset library knows, and which of them a commercial game may use.
/// Accepted are CC0 and the public domain, CC-BY, OFL, MIT, BSD and the royalty-free licences listed here; NC, ND, SA, GPL,
/// personal-use and all-rights-reserved material is rejected, and anything unrecognised stays unknown. Restrictions are
/// looked for before permissions, so a text holding both is never accepted.
/// </summary>
public static partial class LicencePolicy
{
    /// <summary>The id of the licence nothing could be told about; its files are quarantined.</summary>
    public const string UnknownId = "unknown";

    private static readonly string[] CcByVersions = ["1.0", "2.0", "2.5", "3.0", "4.0"];

    // Other spellings of a known id. CC-BY and CC0 variants are recognised by the text rules.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cc0"] = "cc0-1.0",
        ["kenney-cc0"] = "cc0-1.0",
        ["ofl"] = "ofl-1.1",
        ["sonniss"] = "sonniss-gdc",
        ["unity-asset-store"] = "unity-asset-store-eula",
    };

    /// <summary>Every licence the gate knows, by id.</summary>
    public static IReadOnlyDictionary<string, LicenceRecord> Known { get; } =
        BuildKnown().ToDictionary(l => l.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The known licence an id, or a licence text, stands for; <see cref="UnknownId"/>'s record when neither is
    /// recognised or the text names several different licences.
    /// </summary>
    public static LicenceRecord Classify(string? licenceIdOrText)
    {
        var text = licenceIdOrText?.Trim() ?? "";
        if (text.Length == 0) return Known[UnknownId];
        if (Known.TryGetValue(text, out var known)) return known;
        if (Aliases.TryGetValue(text, out var alias)) return Known[alias];
        return Known[ClassifyText(text)];
    }

    /// <summary>Whether the gate lets files under this licence be used.</summary>
    public static bool IsUsable(LicenceRecord? licence) =>
        licence is { CommercialOk: true, Verdict: LicenceVerdict.Accept or LicenceVerdict.AcceptAttribution };

    /// <summary>Writes every known licence into the catalog, so sources and packs can refer to them.</summary>
    public static void Seed(LibraryDb db)
    {
        using var transaction = db.BeginTransaction();
        foreach (var licence in Known.Values) db.UpsertLicence(licence);
        transaction.Commit();
    }

    private static string ClassifyText(string text)
    {
        // "Personal and commercial", "commercial or non-commercial": a permission, not a restriction.
        text = BothUses().Replace(text, " any use ");

        bool nc = NonCommercial().IsMatch(text), nd = NoDerivatives().IsMatch(text), sa = ShareAlike().IsMatch(text);
        if (nc && nd) return "cc-by-nc-nd";
        if (nc && sa) return "cc-by-nc-sa";
        if (nc) return "cc-by-nc";
        if (nd) return "cc-by-nd";
        if (sa) return "cc-by-sa";
        if (Gpl().IsMatch(text)) return "gpl";
        if (PersonalUse().IsMatch(text)) return "personal-use";
        if (NotFree().IsMatch(text)) return UnknownId;

        var found = new List<string>();
        // CC-BY's own legal text also mentions CC0 (its last paragraph), so CC-BY is looked for first.
        if (CcBy().IsMatch(text)) found.Add(CcById(text));
        else if (Cc0().IsMatch(text)) found.Add("cc0-1.0");
        else if (PublicDomain().IsMatch(text)) found.Add("public-domain");
        if (Ofl().IsMatch(text)) found.Add("ofl-1.1");
        if (Mit().IsMatch(text)) found.Add("mit");
        if (Bsd().IsMatch(text)) found.Add("bsd-3-clause");
        if (EgoAudio().IsMatch(text)) found.Add("ego-audio");
        if (Sonniss().IsMatch(text)) found.Add("sonniss-gdc");
        if (UnityAssetStore().IsMatch(text)) found.Add("unity-asset-store-eula");

        return found.Count switch
        {
            1 => found[0],
            // Several licences: which file is under which cannot be told from here.
            > 1 => UnknownId,
            _ => AllRightsReserved().IsMatch(text) ? "all-rights-reserved" : UnknownId,
        };
    }

    private static string CcById(string text)
    {
        var versions = CcByVersion().Matches(text)
            .Select(m => m.Groups["v"].Value).Where(CcByVersions.Contains).Distinct().ToList();
        return versions.Count == 1 ? $"cc-by-{versions[0]}" : "cc-by";
    }

    private static IEnumerable<LicenceRecord> BuildKnown()
    {
        yield return Free("cc0-1.0", "CC0 1.0", "https://creativecommons.org/publicdomain/zero/1.0/");
        yield return Free("public-domain", "Public domain", null);
        yield return Credited("cc-by", "CC BY (version not stated)", null);
        foreach (var version in CcByVersions)
            yield return Credited($"cc-by-{version}", $"CC BY {version}", $"https://creativecommons.org/licenses/by/{version}/");
        yield return Credited("ofl-1.1", "SIL Open Font License 1.1", "https://openfontlicense.org/");
        yield return Credited("mit", "MIT License", "https://opensource.org/license/mit");
        yield return Credited("bsd-3-clause", "BSD 3-Clause License", "https://opensource.org/license/bsd-3-clause");
        yield return Free("ego-audio", "Ego Audio Commercial Music License", "https://egoaudio.com") with { RedistributionOk = false };
        // Named by the source registry only: no text stands for them.
        yield return Free("store-licence", "Store licence (bought; use in games)", null) with { RedistributionOk = false };
        yield return Free("owner-made", "Made by MindAttic", null) with { RedistributionOk = false };
        yield return Free("sonniss-gdc", "Sonniss GDC Game Audio Bundle licence", "https://sonniss.com/gdc-bundle-license/")
            with { RedistributionOk = false };
        yield return Free("unity-asset-store-eula", "Unity Asset Store EULA", "https://unity.com/legal/as-terms")
            with { RedistributionOk = false };

        yield return Rejected("cc-by-nc", "CC BY-NC");
        yield return Rejected("cc-by-nd", "CC BY-ND");
        yield return Rejected("cc-by-sa", "CC BY-SA");
        yield return Rejected("cc-by-nc-nd", "CC BY-NC-ND");
        yield return Rejected("cc-by-nc-sa", "CC BY-NC-SA");
        yield return Rejected("non-commercial", "Non-commercial use only");
        yield return Rejected("gpl", "GNU General Public License");
        yield return Rejected("personal-use", "Personal use only");
        yield return Rejected("all-rights-reserved", "All rights reserved");
        yield return new LicenceRecord { Id = UnknownId, Name = "Unknown licence" };
    }

    private static LicenceRecord Free(string id, string name, string? url) => new()
    {
        Id = id, Name = name, Url = url, CommercialOk = true, RedistributionOk = true, Verdict = LicenceVerdict.Accept,
    };

    private static LicenceRecord Credited(string id, string name, string? url) =>
        Free(id, name, url) with { AttributionRequired = true, Verdict = LicenceVerdict.AcceptAttribution };

    private static LicenceRecord Rejected(string id, string name) =>
        new() { Id = id, Name = name, Verdict = LicenceVerdict.Reject };

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\b(non[-\s]?commercial|personal)\s*(and|or|&|/|,)\s*commercial\b|\bcommercial\s*(and|or|&|/|,)\s*(non[-\s]?commercial|personal)\b", Options)]
    private static partial Regex BothUses();

    [GeneratedRegex(@"\bby-nc\b|\bnon[-\s]?commercial|\b(no|not for|not permitted for) commercial\b", Options)]
    private static partial Regex NonCommercial();

    [GeneratedRegex(@"\bby-(nc-)?nd\b|\bno[-\s]?deriv", Options)]
    private static partial Regex NoDerivatives();

    [GeneratedRegex(@"\bby-(nc-)?sa\b|\bshare[-\s]?alike", Options)]
    private static partial Regex ShareAlike();

    [GeneratedRegex(@"\b[al]?gpl(v?\d)?\b|\bgeneral public licen[sc]e", Options)]
    private static partial Regex Gpl();

    [GeneratedRegex(@"\b(personal|private|editorial|educational)[-\s]use\b(?!\s*(and|or|&|/|,)\s*commercial)", Options)]
    private static partial Regex PersonalUse();

    [GeneratedRegex(@"\bnot\s+((released|licen[sc]ed|available)\s+)?(in|under)?\s*(the\s+)?(cc[-\s]?0|cc[-\s]by|public domain|creative commons)\b", Options)]
    private static partial Regex NotFree();

    [GeneratedRegex(@"\bcc[-\s]by\b|creativecommons\.org/licenses/by/|\bcreative commons[-\s,:(]+attribution\b|\battribution \d\.\d (international|unported|generic)\b", Options)]
    private static partial Regex CcBy();

    [GeneratedRegex(@"(\bcc[-\s]by[-\s]?v?|/licenses/by/|\battribution[-\s]v?)(?<v>\d\.\d)", Options)]
    private static partial Regex CcByVersion();

    [GeneratedRegex(@"\bcc[-\s]?0\b|\bcreative commons zero\b|/publicdomain/zero/", Options)]
    private static partial Regex Cc0();

    [GeneratedRegex(@"\bpublic[-\s]domain\b|/publicdomain/mark/", Options)]
    private static partial Regex PublicDomain();

    [GeneratedRegex(@"\bopen font licen[sc]e\b|\bofl(-1\.1)?\b", Options)]
    private static partial Regex Ofl();

    [GeneratedRegex(@"\bmit licen[sc]e\b|\bpermission is hereby granted, free of charge\b", Options)]
    private static partial Regex Mit();

    [GeneratedRegex(@"\bbsd[-\s]3|\bredistribution and use in source and binary forms\b[\s\S]*\bneither the name\b", Options)]
    private static partial Regex Bsd();

    [GeneratedRegex(@"\bego audio commercial music licen[sc]e\b", Options)]
    private static partial Regex EgoAudio();

    [GeneratedRegex(@"\bsonniss\b[\s\S]*\b(gdc|royalty[-\s]free)\b|\b(gdc|royalty[-\s]free)\b[\s\S]*\bsonniss\b", Options)]
    private static partial Regex Sonniss();

    [GeneratedRegex(@"\basset store\s+(eula|terms|end[-\s]user|licen[sc]e)", Options)]
    private static partial Regex UnityAssetStore();

    [GeneratedRegex(@"\ball rights reserved\b", Options)]
    private static partial Regex AllRightsReserved();
}
