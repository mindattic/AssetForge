using System.Text;

namespace MindAttic.AssetForge.Library;

/// <summary>One pack a game's credits name.</summary>
/// <param name="Title">The pack's name.</param>
/// <param name="SourceName">The site or publisher it came from.</param>
/// <param name="AttributionLine">The author's credit line, when one is known.</param>
/// <param name="Licence">Its licence.</param>
/// <param name="Url">Where it came from.</param>
public sealed record CreditedPack(string Title, string SourceName, string? AttributionLine, LicenceRecord Licence, string? Url);

/// <summary>
/// A game's credits, made from the files it actually uses (AF-T45): the packs whose licence requires a credit, and the
/// others, thanked as a courtesy. One entry per pack and licence, in a fixed order.
/// </summary>
/// <param name="Game">The game's id.</param>
/// <param name="Required">Packs that must be credited.</param>
/// <param name="Thanks">Packs that need no credit.</param>
public sealed record Credits(string Game, IReadOnlyList<CreditedPack> Required, IReadOnlyList<CreditedPack> Thanks)
{
    /// <summary>Collects the credits for a game's recorded usages.</summary>
    public static Credits For(LibraryDb db, string game)
    {
        var packs = db.GetUsages(game).Select(usage => db.GetHit(usage.FileId)!).DistinctBy(hit => hit.File.PackId)
            .Select(hit =>
            {
                var pack = db.GetPack(hit.File.PackId)!;
                var source = db.GetSource(hit.SourceId)!;
                return new CreditedPack(pack.Name == LibraryIndexer.RootPack ? source.Name : pack.Name, source.Name,
                    hit.AttributionLine, hit.Licence ?? LicencePolicy.Known[LicencePolicy.UnknownId], pack.Url ?? source.Homepage);
            })
            .OrderBy(p => p.SourceName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new Credits(game, packs.Where(p => p.Licence.AttributionRequired).ToList(),
            packs.Where(p => !p.Licence.AttributionRequired).ToList());
    }

    /// <summary>The credits as Markdown.</summary>
    public string ToMarkdown() => Write("# ", "## ", "- ", (name, url) => url is null ? name : $"[{name}]({url})");

    /// <summary>The credits as plain text.</summary>
    public string ToText() => Write("", "", "", (name, url) => url is null ? name : $"{name} ({url})");

    private string Write(string title, string heading, string bullet, Func<string, string?, string> link)
    {
        var text = new StringBuilder().Append(title).Append(Game).Append(": asset credits\n");
        if (Required.Count > 0) text.Append('\n').Append(heading).Append("Assets used under licence\n\n");
        foreach (var pack in Required)
        {
            text.Append(bullet).Append(link(pack.Title, pack.Url));
            if (pack.AttributionLine is { } line) text.Append(": ").Append(line);
            text.Append(". Licence: ").Append(link(pack.Licence.Name, pack.Licence.Url)).Append('\n');
        }
        if (Thanks.Count > 0) text.Append('\n').Append(heading).Append("With thanks to\n\n");
        foreach (var pack in Thanks)
        {
            text.Append(bullet).Append(link(pack.Title, pack.Url));
            if (pack.SourceName != pack.Title) text.Append(", ").Append(pack.SourceName);
            text.Append('\n');
        }
        return text.ToString();
    }
}
