using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Cli;

/// <summary>A parsed <c>assetforge library ...</c> command (AF-T46).</summary>
internal abstract record LibraryCommand(LibraryOptions Options);

internal sealed record IndexCommand(LibraryOptions Options, string? Pack) : LibraryCommand(Options);
internal sealed record SourcesCommand(LibraryOptions Options) : LibraryCommand(Options);
internal sealed record FetchCommand(LibraryOptions Options, string Source, string? From, string? Pack, bool DryRun, long? MaxBytes) : LibraryCommand(Options);
internal sealed record SearchCommand(LibraryOptions Options, string Words, LibrarySearch Filter) : LibraryCommand(Options);
internal sealed record ShowCommand(LibraryOptions Options, string File) : LibraryCommand(Options);
internal sealed record UseCommand(LibraryOptions Options, string Game, string File, string Cue) : LibraryCommand(Options);
internal sealed record CreditsCommand(LibraryOptions Options, string Game, string? Out, bool Markdown) : LibraryCommand(Options);
internal sealed record AuditCommand(LibraryOptions Options) : LibraryCommand(Options);

/// <summary>The <c>library</c> commands: arguments to a <see cref="LibraryCommand"/>, and running one. Each prints one
/// line of JSON.</summary>
internal static class LibraryCommands
{
    public const string Usage = """
          assetforge library index   [--pack <source>/<pack>]
          assetforge library sources
          assetforge library fetch   <source> [--from <zip|folder>] [--pack <pack>] [--max-gb 20] [--dry-run]
          assetforge library search  "<words>" [--kind sfx] [--max-seconds 2] [--licence cc0] [--limit 20] [--include-quarantined]
          assetforge library show    <file id|path>
          assetforge library use     <game> <file id|path> <cue>
          assetforge library credits <game> [--out credits.md] [--format md|txt]
          assetforge library audit
            (all take [--root R:\Assets] [--db <root>\library.db]; audit exits 1 when a game uses a file it may not,
            fetch when a pack failed or the run had to stop)
        """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>Reads the arguments after <c>library</c>; throws <see cref="ArgumentException"/> naming what is wrong.</summary>
    public static LibraryCommand Parse(string[] args)
    {
        if (args.Length == 0) throw new ArgumentException("library needs a command: index, sources, fetch, search, show, use, credits or audit");
        var line = new Arguments(args[1..]);
        var options = new LibraryOptions { Root = line.Take("--root") ?? LibraryOptions.DefaultRoot, CatalogPath = line.Take("--db") };
        LibraryCommand command = args[0] switch
        {
            "index" => new IndexCommand(options, line.Take("--pack")),
            "sources" => new SourcesCommand(options),
            "fetch" => new FetchCommand(options, line.Next("source"), line.Take("--from"), line.Take("--pack"), line.Flag("--dry-run"),
                line.Take("--max-gb") is { } gb ? (long)(ParseNumber("--max-gb", gb) * 1e9) : null),
            "search" => new SearchCommand(options, line.Next("words"), new LibrarySearch
            {
                Kind = line.Take("--kind") is { } kind ? ParseKind(kind) : null,
                MaxSeconds = line.Take("--max-seconds") is { } seconds ? ParseNumber("--max-seconds", seconds) : null,
                LicenceId = line.Take("--licence") is { } licence ? ParseLicence(licence) : null,
                Limit = line.Take("--limit") is { } limit ? (int)ParseNumber("--limit", limit) : 20,
                IncludeQuarantined = line.Flag("--include-quarantined"),
            }),
            "show" => new ShowCommand(options, line.Next("file")),
            "use" => new UseCommand(options, line.Next("game"), line.Next("file"), line.Next("cue")),
            "credits" => ParseCredits(options, line),
            "audit" => new AuditCommand(options),
            _ => throw new ArgumentException($"unknown library command \"{args[0]}\""),
        };
        line.End();
        return command;
    }

    /// <summary>Runs a command and returns the exit code.</summary>
    public static int Run(LibraryCommand command, TextWriter output, TextWriter log)
    {
        if (command is SourcesCommand)
        {
            var sources = FetchAdapters.All.Values.Select(make => make(null).Source)
                .Select(s => new { id = s.Id, name = s.Name, homepage = s.Homepage, licence = s.LicenceId, terms = s.TermsNotes });
            output.WriteLine(JsonSerializer.Serialize(sources, Json));
            return 0;
        }
        // Opening creates what is missing, so a wrong --root must be caught first.
        if (!Directory.Exists(command.Options.Root)) throw new DirectoryNotFoundException($"{command.Options.Root} does not exist");
        if (command is not (IndexCommand or FetchCommand) && !File.Exists(command.Options.ResolvedCatalogPath))
            throw new FileNotFoundException($"no catalog at {command.Options.ResolvedCatalogPath}: run \"assetforge library index\" first");

        using var db = LibraryDb.Open(command.Options);
        if (db.RecreatedReason is { } reason) log.WriteLine($"assetforge: {reason}");
        object result = command switch
        {
            IndexCommand index => Index(db, index, log),
            FetchCommand fetch => Fetch(db, fetch, log),
            SearchCommand search => Search(db, search),
            ShowCommand show => Show(db, show.File),
            UseCommand use => Use(db, use),
            CreditsCommand credits => WriteCredits(db, credits),
            AuditCommand => Audit.Run(db),
            _ => throw new ArgumentException("unknown library command"),
        };
        output.WriteLine(JsonSerializer.Serialize(result, result.GetType(), Json));
        return result is Audit { Ok: false } or FetchReport { Stopped: not null }
            || (result is FetchReport report && report.Packs.Any(p => p.Status == FetchStatus.Failed)) ? 1 : 0;
    }

    private static IndexCounts Index(LibraryDb db, IndexCommand index, TextWriter log)
    {
        using var worker = new MeshWorker(StartWorker, onFailure: failure => log.WriteLine($"assetforge: {failure}"));
        return new LibraryIndexer(db, worker.Count).Index(index.Pack, pack => log.WriteLine($"indexing {pack}"));
    }

    private static FetchReport Fetch(LibraryDb db, FetchCommand fetch, TextWriter log)
    {
        if (!FetchAdapters.All.TryGetValue(fetch.Source, out var make))
            throw new ArgumentException($"unknown source \"{fetch.Source}\": \"assetforge library sources\" lists them");
        var adapter = make(fetch.From);
        var guard = FreeSpaceGuard.For(db.Options.Root, fetch.MaxBytes);
        using var worker = new MeshWorker(StartWorker, onFailure: failure => log.WriteLine($"assetforge: {failure}"));
        using var downloader = new Downloader(new SocketsHttpHandler(), new HostThrottle(adapter.RequestInterval), guard,
            permittedHosts: adapter.PermittedHosts);
        var indexer = new LibraryIndexer(db, worker.Count);
        return new FetchRunner(db, downloader, guard, folder => indexer.Index(folder))
            .Run(adapter, fetch.Pack, fetch.DryRun, log.WriteLine).GetAwaiter().GetResult();
    }

    // This program again, as its own worker. Under "dotnet assetforge.dll" the process is dotnet, so the dll goes first.
    private static ProcessStartInfo StartWorker()
    {
        var program = Environment.ProcessPath ?? throw new InvalidOperationException("this program's path is unknown");
        var start = new ProcessStartInfo(program);
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Path.GetFullPath(Environment.GetCommandLineArgs()[0]));
        start.ArgumentList.Add(MeshWorker.Argument);
        return start;
    }

    private static object Search(LibraryDb db, SearchCommand search)
    {
        var hits = db.Search(search.Words, search.Filter);
        return new { count = hits.Count, hits = hits.Select(Brief).ToList() };
    }

    private static object Brief(LibraryHit hit) => new
    {
        id = hit.File.Id,
        path = hit.FullPath,
        kind = hit.File.Kind,
        seconds = hit.File.DurationSeconds,
        width = hit.File.Width,
        height = hit.File.Height,
        triangles = hit.File.TriCount,
        licence = hit.Licence?.Id,
        quarantined = hit.File.Quarantined ? hit.File.QuarantineReason : null,
    };

    private static object Show(LibraryDb db, string file)
    {
        var hit = db.FindHit(file) ?? throw new ArgumentException($"\"{file}\" is not in the catalog");
        return new
        {
            path = hit.FullPath,
            file = hit.File,
            pack = hit.PackName,
            source = hit.SourceId,
            licence = hit.Licence,
            attribution = hit.AttributionLine,
            usages = db.GetUsagesOf(hit.File.Id).Select(u => new { game = u.Game, cue = u.CueId, addedAt = u.AddedAt }).ToList(),
            duplicates = db.GetDuplicates(hit.File).Select(d => new { id = d.File.Id, path = d.FullPath }).ToList(),
        };
    }

    private static object Use(LibraryDb db, UseCommand use)
    {
        var hit = db.Use(use.Game, use.File, use.Cue);
        return new
        {
            game = use.Game,
            cue = use.Cue,
            id = hit.File.Id,
            path = hit.FullPath,
            licence = hit.Licence!.Id,
            warning = hit.Licence.RedistributionOk ? null : $"{hit.Licence.Name}: keep the file in a private repo (MindAttic.Assets)",
        };
    }

    private static object WriteCredits(LibraryDb db, CreditsCommand command)
    {
        var credits = Credits.For(db, command.Game);
        if (credits.Required.Count + credits.Thanks.Count == 0)
            throw new ArgumentException($"no usages recorded for \"{command.Game}\"");
        var text = command.Markdown ? credits.ToMarkdown() : credits.ToText();
        if (command.Out is { } path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, text);
        }
        return new
        {
            game = command.Game,
            required = credits.Required.Count,
            thanks = credits.Thanks.Count,
            outputPath = command.Out,
            text = command.Out is null ? text : null,
        };
    }

    private static CreditsCommand ParseCredits(LibraryOptions options, Arguments line)
    {
        var game = line.Next("game");
        var path = line.Take("--out");
        var format = line.Take("--format") ?? (Path.GetExtension(path) is ".txt" ? "txt" : "md");
        return format is "md" or "txt"
            ? new CreditsCommand(options, game, path, format == "md")
            : throw new ArgumentException($"--format is md or txt, not \"{format}\"");
    }

    private static AssetKind ParseKind(string text) =>
        // Enum.TryParse also takes numbers, which are no kind's name.
        !text.Any(char.IsDigit) && Enum.TryParse<AssetKind>(text.Replace("-", ""), ignoreCase: true, out var kind)
            ? kind
            : throw new ArgumentException($"unknown kind \"{text}\"");

    private static string ParseLicence(string text)
    {
        var id = LicencePolicy.Classify(text).Id;
        return id != LicencePolicy.UnknownId || text == LicencePolicy.UnknownId
            ? id
            : throw new ArgumentException($"unknown licence \"{text}\"");
    }

    private static double ParseNumber(string flag, string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number is >= 0 and <= int.MaxValue
            ? number
            : throw new ArgumentException($"{flag} needs a number, not \"{text}\"");

    /// <summary>The words of a command line, taken one by one; <see cref="End"/> refuses what is left.</summary>
    private sealed class Arguments(string[] args)
    {
        private readonly List<string> _left = [.. args];

        public string? Take(string flag)
        {
            var at = _left.IndexOf(flag);
            if (at < 0) return null;
            if (at + 1 >= _left.Count || _left[at + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"{flag} needs a value");
            var value = _left[at + 1];
            _left.RemoveRange(at, 2);
            return value;
        }

        public bool Flag(string flag) => _left.Remove(flag);

        public string Next(string name)
        {
            // Flags and their values may come first: the first word not a flag's value is the one asked for.
            for (var i = 0; i < _left.Count; i++)
            {
                if (_left[i].StartsWith("--", StringComparison.Ordinal))
                {
                    if (_left[i] is not ("--include-quarantined" or "--dry-run")) i++;
                    continue;
                }
                var value = _left[i];
                _left.RemoveAt(i);
                return value;
            }
            throw new ArgumentException($"missing <{name}>");
        }

        public void End()
        {
            if (_left.Count > 0) throw new ArgumentException($"unexpected \"{_left[0]}\"");
        }
    }
}
