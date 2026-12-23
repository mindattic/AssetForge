using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace MindAttic.AssetForge.Library;

/// <summary>
/// The asset library's catalog (AF-T40): one SQLite file (<c>R:\Assets\library.db</c> by default) holding licences,
/// sources, packs, files and per-game usages, with an FTS5 index (<c>files_fts</c>) over each file's path words and
/// tags that triggers keep in step with <c>files</c>. There are no migrations: a catalog written by another schema
/// version is deleted and created afresh, and <see cref="RecreatedReason"/> says so. A database that is not a catalog is
/// refused.
/// </summary>
public sealed class LibraryDb : IDisposable
{
    /// <summary>The schema this code writes; any other version in an existing file recreates it.</summary>
    public const int SchemaVersion = 1;

    private const string FileColumns =
        "f.id, f.pack_id, f.rel_path, f.kind, f.format, f.bytes, f.mtime, f.sha256, f.duplicate_of, f.duration_s, " +
        "f.channels, f.sample_rate, f.width, f.height, f.tri_count, f.has_particle_system, f.tags, f.quarantined, " +
        "f.quarantine_reason";
    private const int FileColumnCount = 19;

    private const string PackColumns =
        "id, source_id, name, folder, url, version, licence_id, attribution_line, fetched_at, bytes";

    private const string LicenceColumns =
        "l.id, l.name, l.url, l.attribution_required, l.commercial_ok, l.redistribution_ok, l.verdict";

    // A file with its pack, source and the licence and credit line in force; read by ReadHit.
    private const string HitColumns =
        FileColumns + ", p.name, p.source_id, p.folder, COALESCE(p.attribution_line, s.attribution_line), " + LicenceColumns;
    private const int HitColumnCount = FileColumnCount + 4 + 7;
    private const string HitJoins =
        "JOIN packs p ON p.id = f.pack_id JOIN sources s ON s.id = p.source_id " +
        "LEFT JOIN licences l ON l.id = COALESCE(p.licence_id, s.licence_id)";

    private readonly SqliteConnection _connection;

    private LibraryDb(LibraryOptions options, SqliteConnection connection, string? recreatedReason)
    {
        Options = options;
        _connection = connection;
        RecreatedReason = recreatedReason;
    }

    /// <summary>Where the store and catalog live.</summary>
    public LibraryOptions Options { get; }

    /// <summary>Why an existing catalog was deleted and recreated on open, or null when it was not.</summary>
    public string? RecreatedReason { get; }

    /// <summary>Opens the catalog, creating it (and its folder) when missing and recreating it when its schema
    /// version is not <see cref="SchemaVersion"/>.</summary>
    public static LibraryDb Open(LibraryOptions? options = null)
    {
        options ??= new LibraryOptions();
        var path = Path.GetFullPath(options.ResolvedCatalogPath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        string? recreatedReason = null;
        // Asked before connecting: that alone creates the file and writes its header.
        var existed = File.Exists(path) && new FileInfo(path).Length > 0;
        if (existed) RequireCatalog(path);
        var connection = Connect(path);
        if (existed)
        {
            var found = Convert.ToInt32(Scalar(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);
            if (found != SchemaVersion)
            {
                connection.Dispose();
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                    if (File.Exists(path + suffix)) File.Delete(path + suffix);
                recreatedReason = $"{path} had schema version {found}, this build writes {SchemaVersion}: deleted and recreated empty";
                connection = Connect(path);
            }
        }

        if (Convert.ToInt32(Scalar(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture) != SchemaVersion)
            CreateSchema(connection);
        return new LibraryDb(options, connection, recreatedReason);
    }

    // Another version's catalog is deleted and recreated, so a database that is not a catalog at all must be refused.
    private static void RequireCatalog(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString());
        connection.Open();
        // An empty database is a catalog whose creation was cut short.
        var isCatalog = Convert.ToInt32(Scalar(connection, """
            SELECT COUNT(*) = 0 OR SUM(type = 'table' AND name IN ('licences', 'sources', 'packs', 'files', 'usages')) = 5
            FROM sqlite_master
            """), CultureInfo.InvariantCulture);
        if (isCatalog == 0) throw new InvalidDataException($"{path} is not an asset library catalog: left untouched");
    }

    /// <inheritdoc />
    public void Dispose() => _connection.Dispose();

    // ---- licences ----

    /// <summary>Inserts or replaces a licence.</summary>
    public void UpsertLicence(LicenceRecord licence)
    {
        Execute("""
            INSERT INTO licences (id, name, url, attribution_required, commercial_ok, redistribution_ok, verdict)
            VALUES ($id, $name, $url, $attr, $commercial, $redist, $verdict)
            ON CONFLICT(id) DO UPDATE SET name = excluded.name, url = excluded.url,
                attribution_required = excluded.attribution_required, commercial_ok = excluded.commercial_ok,
                redistribution_ok = excluded.redistribution_ok, verdict = excluded.verdict
            """,
            ("$id", licence.Id), ("$name", licence.Name), ("$url", licence.Url),
            ("$attr", licence.AttributionRequired), ("$commercial", licence.CommercialOk),
            ("$redist", licence.RedistributionOk), ("$verdict", ToKebab(licence.Verdict)));
    }

    /// <summary>The licence with this id, or null.</summary>
    public LicenceRecord? GetLicence(string id) =>
        QuerySingle($"SELECT {LicenceColumns} FROM licences l WHERE l.id = $id", r => ReadLicence(r, 0), ("$id", id));

    /// <summary>Every licence, by id.</summary>
    public IReadOnlyList<LicenceRecord> GetLicences() =>
        Query($"SELECT {LicenceColumns} FROM licences l ORDER BY l.id", r => ReadLicence(r, 0));

    // ---- sources ----

    /// <summary>Inserts or replaces a source. Its licence must already be in the catalog.</summary>
    public void UpsertSource(SourceRecord source)
    {
        Execute("""
            INSERT INTO sources (id, name, homepage, licence_id, licence_url, attribution_required, attribution_line,
                commercial_ok, redistribution_ok, fetched_at, terms_notes)
            VALUES ($id, $name, $homepage, $licence, $licenceUrl, $attr, $attrLine, $commercial, $redist, $fetched, $notes)
            ON CONFLICT(id) DO UPDATE SET name = excluded.name, homepage = excluded.homepage,
                licence_id = excluded.licence_id, licence_url = excluded.licence_url,
                attribution_required = excluded.attribution_required, attribution_line = excluded.attribution_line,
                commercial_ok = excluded.commercial_ok, redistribution_ok = excluded.redistribution_ok,
                fetched_at = excluded.fetched_at, terms_notes = excluded.terms_notes
            """,
            ("$id", source.Id), ("$name", source.Name), ("$homepage", source.Homepage), ("$licence", source.LicenceId),
            ("$licenceUrl", source.LicenceUrl), ("$attr", source.AttributionRequired),
            ("$attrLine", source.AttributionLine), ("$commercial", source.CommercialOk),
            ("$redist", source.RedistributionOk), ("$fetched", ToText(source.FetchedAt)), ("$notes", source.TermsNotes));
    }

    /// <summary>The source with this id, or null.</summary>
    public SourceRecord? GetSource(string id) =>
        QuerySingle("""
            SELECT id, name, homepage, licence_id, licence_url, attribution_required, attribution_line, commercial_ok,
                redistribution_ok, fetched_at, terms_notes
            FROM sources WHERE id = $id
            """,
            r => new SourceRecord
            {
                Id = r.GetString(0),
                Name = r.GetString(1),
                Homepage = NullableString(r, 2),
                LicenceId = r.GetString(3),
                LicenceUrl = NullableString(r, 4),
                AttributionRequired = r.GetBoolean(5),
                AttributionLine = NullableString(r, 6),
                CommercialOk = r.GetBoolean(7),
                RedistributionOk = r.GetBoolean(8),
                FetchedAt = NullableDate(r, 9),
                TermsNotes = NullableString(r, 10),
            },
            ("$id", id));

    // ---- packs ----

    /// <summary>Inserts or replaces a pack. Its source (and licence override, if any) must already be in the catalog.</summary>
    public void UpsertPack(PackRecord pack)
    {
        Execute("""
            INSERT INTO packs (id, source_id, name, folder, url, version, licence_id, attribution_line, fetched_at, bytes)
            VALUES ($id, $source, $name, $folder, $url, $version, $licence, $attrLine, $fetched, $bytes)
            ON CONFLICT(id) DO UPDATE SET source_id = excluded.source_id, name = excluded.name,
                folder = excluded.folder, url = excluded.url, version = excluded.version,
                licence_id = excluded.licence_id, attribution_line = excluded.attribution_line,
                fetched_at = excluded.fetched_at, bytes = excluded.bytes
            """,
            ("$id", pack.Id), ("$source", pack.SourceId), ("$name", pack.Name), ("$folder", pack.Folder),
            ("$url", pack.Url), ("$version", pack.Version), ("$licence", pack.LicenceId),
            ("$attrLine", pack.AttributionLine), ("$fetched", ToText(pack.FetchedAt)), ("$bytes", pack.Bytes));
    }

    /// <summary>The pack with this id, or null.</summary>
    public PackRecord? GetPack(string id) =>
        QuerySingle($"SELECT {PackColumns} FROM packs WHERE id = $id", ReadPack, ("$id", id));

    /// <summary>The pack in this folder (relative to the store root, any case), or null.</summary>
    public PackRecord? GetPackByFolder(string folder) =>
        QuerySingle($"SELECT {PackColumns} FROM packs WHERE replace(folder, '/', '\\') = $folder COLLATE NOCASE ORDER BY id",
            ReadPack, ("$folder", folder.Replace('/', '\\')));

    /// <summary>Every pack, by id.</summary>
    public IReadOnlyList<PackRecord> GetPacks() => Query($"SELECT {PackColumns} FROM packs ORDER BY id", ReadPack);

    // ---- files ----

    /// <summary>Inserts a file, or updates the one already at its pack and path, and returns its id.</summary>
    public long UpsertFile(FileRecord file)
    {
        var relPath = NormalizeRelPath(file.RelPath);
        using var command = Command("""
            INSERT INTO files (pack_id, rel_path, kind, format, bytes, mtime, sha256, duplicate_of, duration_s, channels,
                sample_rate, width, height, tri_count, has_particle_system, tags, quarantined, quarantine_reason, words)
            VALUES ($pack, $path, $kind, $format, $bytes, $mtime, $sha, $dup, $duration, $channels, $rate, $width,
                $height, $tris, $particles, $tags, $quarantined, $reason, $words)
            ON CONFLICT(pack_id, rel_path) DO UPDATE SET kind = excluded.kind, format = excluded.format,
                bytes = excluded.bytes, mtime = excluded.mtime, sha256 = excluded.sha256,
                duplicate_of = excluded.duplicate_of, duration_s = excluded.duration_s, channels = excluded.channels,
                sample_rate = excluded.sample_rate, width = excluded.width, height = excluded.height,
                tri_count = excluded.tri_count, has_particle_system = excluded.has_particle_system,
                tags = excluded.tags, quarantined = excluded.quarantined,
                quarantine_reason = excluded.quarantine_reason, words = excluded.words
            RETURNING id
            """,
            ("$pack", file.PackId), ("$path", relPath), ("$kind", ToKebab(file.Kind)), ("$format", file.Format),
            ("$bytes", file.Bytes), ("$mtime", ToText(file.Mtime)), ("$sha", file.Sha256), ("$dup", file.DuplicateOf),
            ("$duration", file.DurationSeconds), ("$channels", file.Channels), ("$rate", file.SampleRate),
            ("$width", file.Width), ("$height", file.Height), ("$tris", file.TriCount),
            ("$particles", file.HasParticleSystem), ("$tags", string.Join(' ', file.Tags)),
            ("$quarantined", file.Quarantined), ("$reason", file.QuarantineReason),
            ("$words", string.Join(' ', PathWords(relPath))));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>The file with this id, or null.</summary>
    public FileRecord? GetFile(long id) =>
        QuerySingle($"SELECT {FileColumns} FROM files f WHERE f.id = $id", r => ReadFile(r, 0), ("$id", id));

    /// <summary>The file at this path in this pack, or null.</summary>
    public FileRecord? GetFile(string packId, string relPath) =>
        QuerySingle($"SELECT {FileColumns} FROM files f WHERE f.pack_id = $pack AND f.rel_path = $path",
            r => ReadFile(r, 0), ("$pack", packId), ("$path", NormalizeRelPath(relPath)));

    /// <summary>Every file in a pack, by path.</summary>
    public IReadOnlyList<FileRecord> GetFiles(string packId) =>
        Query($"SELECT {FileColumns} FROM files f WHERE f.pack_id = $pack ORDER BY f.rel_path", r => ReadFile(r, 0), ("$pack", packId));

    /// <summary>Drops a file from the catalog, never from disk. A file a game uses is kept, and false returned.</summary>
    public bool DeleteFile(long id)
    {
        using var command = Command(
            "DELETE FROM files WHERE id = $id AND NOT EXISTS (SELECT 1 FROM usages WHERE file_id = $id)", ("$id", id));
        return command.ExecuteNonQuery() > 0;
    }

    /// <summary>Points every file at the first one catalogued with the same content, and clears that link where there
    /// is none (any more).</summary>
    /// <param name="packs">Only the files of these packs, and those like them; every file when null.</param>
    public void LinkDuplicates(IEnumerable<string>? packs = null)
    {
        const string All = """
            SELECT id, first FROM (SELECT f.id, f.duplicate_of,
                (SELECT MIN(o.id) FROM files o WHERE o.sha256 = f.sha256 AND o.id < f.id) AS first FROM files f)
            WHERE duplicate_of IS NOT first
            """;
        const string Like = " AND id IN (SELECT o.id FROM files p JOIN files o ON o.sha256 = p.sha256 WHERE p.pack_id = $pack)";
        static (long Id, long? First) Read(SqliteDataReader r) => (r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1));
        // Looking through every file takes a while, so that is a plain read: only the changes lock the catalog.
        var changes = packs is null ? Query(All, Read)
            : packs.SelectMany(pack => Query(All + Like, Read, ("$pack", pack))).Distinct().ToList();
        if (changes.Count == 0) return;
        using var transaction = BeginTransaction();
        // Another program may have dropped the first file since; then the next index links it.
        foreach (var (id, first) in changes)
            Execute("UPDATE files SET duplicate_of = (SELECT id FROM files WHERE id = $first) WHERE id = $id", ("$first", first), ("$id", id));
        transaction.Commit();
    }

    /// <summary>How many of a pack's files are quarantined, and how many duplicate another.</summary>
    public (int Quarantined, int Duplicates) CountHeldBack(string packId)
    {
        using var command = Command(
            "SELECT COALESCE(SUM(quarantined), 0), COUNT(duplicate_of) FROM files WHERE pack_id = $pack", ("$pack", packId));
        using var reader = command.ExecuteReader();
        reader.Read();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    /// <summary>Groups the writes that follow until it is committed.</summary>
    internal SqliteTransaction BeginTransaction() => _connection.BeginTransaction();

    // ---- usages ----

    /// <summary>Records that a game uses a file for a cue, replacing whatever file that cue used before.</summary>
    public void UpsertUsage(UsageRecord usage)
    {
        var addedAt = usage.AddedAt == default ? DateTimeOffset.UtcNow : usage.AddedAt;
        Execute("""
            INSERT INTO usages (game, file_id, cue_id, added_at) VALUES ($game, $file, $cue, $added)
            ON CONFLICT(game, cue_id) DO UPDATE SET file_id = excluded.file_id, added_at = excluded.added_at
            """,
            ("$game", usage.Game), ("$file", usage.FileId), ("$cue", usage.CueId), ("$added", ToText(addedAt)));
    }

    /// <summary>Every usage a game has recorded, by cue.</summary>
    public IReadOnlyList<UsageRecord> GetUsages(string game) =>
        Query("SELECT game, file_id, cue_id, added_at FROM usages WHERE game = $game ORDER BY cue_id",
            ReadUsage,
            ("$game", game));

    /// <summary>
    /// Records that a game uses a file (by id or path) for a cue, and returns the file. Refused, with the reason, when
    /// the file is not in the catalog, is quarantined, or its licence does not allow use.
    /// </summary>
    public LibraryHit Use(string game, string fileIdOrPath, string cue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(cue);
        var hit = FindHit(fileIdOrPath)
            ?? throw new InvalidOperationException($"\"{fileIdOrPath}\" is not in the catalog");
        if (hit.File.Quarantined)
            throw new InvalidOperationException($"{hit.FullPath} is quarantined: {hit.File.QuarantineReason}");
        if (!LicencePolicy.IsUsable(hit.Licence))
            throw new InvalidOperationException($"{hit.FullPath} has no accepted licence ({hit.Licence?.Name ?? "none"})");
        UpsertUsage(new UsageRecord { Game = game, FileId = hit.File.Id, CueId = cue });
        return hit;
    }

    /// <summary>Every game with a recorded usage.</summary>
    public IReadOnlyList<string> GetGames() =>
        Query("SELECT DISTINCT game FROM usages ORDER BY game", r => r.GetString(0));

    /// <summary>Every usage of a file, by game and cue.</summary>
    public IReadOnlyList<UsageRecord> GetUsagesOf(long fileId) =>
        Query("SELECT game, file_id, cue_id, added_at FROM usages WHERE file_id = $file ORDER BY game, cue_id",
            ReadUsage, ("$file", fileId));

    // ---- search ----

    /// <summary>
    /// Files matching every word (as a prefix of a path word or tag), best bm25 rank first, filtered by
    /// <paramref name="filter"/>; quarantined files are left out unless it asks for them. With no words, every file
    /// passing the filters is returned in path order.
    /// </summary>
    public IReadOnlyList<LibraryHit> Search(string? words, LibrarySearch? filter = null)
    {
        filter ??= new LibrarySearch();
        var terms = SplitRuns(words ?? "").Select(MatchTerm).ToList();
        var parameters = new List<(string, object?)> { ("$limit", filter.Limit) };
        var where = new List<string>();
        string from, rank, order;
        if (terms.Count > 0)
        {
            from = "files_fts JOIN files f ON f.id = files_fts.rowid";
            rank = "bm25(files_fts)";
            order = "rank, f.rel_path";
            where.Add("files_fts MATCH $match");
            parameters.Add(("$match", string.Join(" AND ", terms)));
        }
        else
        {
            from = "files f";
            rank = "0.0";
            order = "p.id, f.rel_path";
        }

        if (!filter.IncludeQuarantined) where.Add("f.quarantined = 0");
        if (filter.Kind is { } kind)
        {
            where.Add("f.kind = $kind");
            parameters.Add(("$kind", ToKebab(kind)));
        }
        if (filter.MaxSeconds is { } maxSeconds)
        {
            where.Add("f.duration_s IS NOT NULL AND f.duration_s <= $maxSeconds");
            parameters.Add(("$maxSeconds", maxSeconds));
        }
        if (filter.LicenceId is { } licenceId)
        {
            where.Add("COALESCE(p.licence_id, s.licence_id) = $licence");
            parameters.Add(("$licence", licenceId));
        }

        return Query($"""
            SELECT {HitColumns}, {rank} AS rank
            FROM {from} {HitJoins}
            {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")}
            ORDER BY {order}
            LIMIT $limit
            """, r => ReadHit(r) with { Rank = r.GetDouble(HitColumnCount) }, parameters.ToArray());
    }

    /// <summary>The file with this id, with its pack, source and licence, or null.</summary>
    public LibraryHit? GetHit(long id) =>
        QuerySingle($"SELECT {HitColumns} FROM files f {HitJoins} WHERE f.id = $id", ReadHit, ("$id", id));

    /// <summary>The file with this id or path (full, or relative to the store root), or null.</summary>
    public LibraryHit? FindHit(string idOrPath)
    {
        if (long.TryParse(idOrPath, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return GetHit(id);
        var root = Path.GetFullPath(Options.Root);
        var path = Path.GetRelativePath(root, Path.GetFullPath(idOrPath, root)).Replace('\\', '/');
        return QuerySingle($"""
            SELECT {HitColumns} FROM files f {HitJoins}
            WHERE replace(p.folder, '\', '/') || '/' || f.rel_path = $path COLLATE NOCASE
            """, ReadHit, ("$path", path));
    }

    /// <summary>The other files with the same content as this one.</summary>
    public IReadOnlyList<LibraryHit> GetDuplicates(FileRecord file) =>
        Query($"SELECT {HitColumns} FROM files f {HitJoins} WHERE f.sha256 = $sha AND f.id <> $id ORDER BY f.id",
            ReadHit, ("$sha", file.Sha256), ("$id", file.Id));

    /// <summary>Quarantined files counted by pack and reason.</summary>
    public IReadOnlyList<QuarantinedFiles> GetQuarantined() =>
        Query("""
            SELECT pack_id, COALESCE(quarantine_reason, ''), COUNT(*) FROM files WHERE quarantined = 1
            GROUP BY pack_id, quarantine_reason ORDER BY pack_id, quarantine_reason
            """,
            r => new QuarantinedFiles(r.GetString(0), r.GetString(1), r.GetInt32(2)));

    // "SwordSwing" matches both words or the joined one ("4k" is a tag, but splits into "4" and "k"); a plural also
    // finds the singular, whose prefix it is searched by.
    private static string MatchTerm(string run)
    {
        var parts = SplitCase(run).Select(part => $"\"{Tagger.Singular(part)}\"*").ToList();
        return parts.Count == 1 ? parts[0] : $"(({string.Join(" AND ", parts)}) OR \"{run.ToLowerInvariant()}\"*)";
    }

    /// <summary>
    /// The lower-case words a path or query is indexed and searched by: split on anything not a letter or digit, and
    /// on camelCase and letter-digit boundaries (<c>SwordSwing01</c> gives <c>sword swing 01</c>), plus the whole
    /// run when it split (<c>swordswing01</c>) so either spelling matches.
    /// </summary>
    internal static IEnumerable<string> PathWords(string text, bool includeJoined = true)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var run in SplitRuns(text))
        {
            var parts = SplitCase(run).ToList();
            foreach (var part in parts)
                if (seen.Add(part)) yield return part;
            var joined = run.ToLowerInvariant();
            if (includeJoined && parts.Count > 1 && seen.Add(joined)) yield return joined;
        }
    }

    private static IEnumerable<string> SplitRuns(string text)
    {
        var current = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch)) current.Append(ch);
            else if (current.Length > 0)
            {
                yield return current.ToString();
                current.Clear();
            }
        }
        if (current.Length > 0) yield return current.ToString();
    }

    private static IEnumerable<string> SplitCase(string run)
    {
        var start = 0;
        for (var i = 1; i < run.Length; i++)
        {
            char previous = run[i - 1], ch = run[i];
            var boundary = (char.IsLower(previous) && char.IsUpper(ch))
                || (char.IsDigit(previous) != char.IsDigit(ch))
                || (char.IsUpper(previous) && char.IsUpper(ch) && i + 1 < run.Length && char.IsLower(run[i + 1]));
            if (!boundary) continue;
            yield return run[start..i].ToLowerInvariant();
            start = i;
        }
        yield return run[start..].ToLowerInvariant();
    }

    // ---- schema ----

    private static void CreateSchema(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = $"""
                CREATE TABLE licences (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    url TEXT,
                    attribution_required INTEGER NOT NULL DEFAULT 0,
                    commercial_ok INTEGER NOT NULL DEFAULT 0,
                    redistribution_ok INTEGER NOT NULL DEFAULT 0,
                    verdict TEXT NOT NULL DEFAULT 'unknown'
                        CHECK (verdict IN ('accept', 'accept-attribution', 'reject', 'unknown')));

                CREATE TABLE sources (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    homepage TEXT,
                    licence_id TEXT NOT NULL REFERENCES licences(id),
                    licence_url TEXT,
                    attribution_required INTEGER NOT NULL DEFAULT 0,
                    attribution_line TEXT,
                    commercial_ok INTEGER NOT NULL DEFAULT 0,
                    redistribution_ok INTEGER NOT NULL DEFAULT 0,
                    fetched_at TEXT,
                    terms_notes TEXT);

                CREATE TABLE packs (
                    id TEXT PRIMARY KEY,
                    source_id TEXT NOT NULL REFERENCES sources(id),
                    name TEXT NOT NULL,
                    folder TEXT NOT NULL,
                    url TEXT,
                    version TEXT,
                    licence_id TEXT REFERENCES licences(id),
                    attribution_line TEXT,
                    fetched_at TEXT,
                    bytes INTEGER NOT NULL DEFAULT 0);

                CREATE TABLE files (
                    id INTEGER PRIMARY KEY,
                    pack_id TEXT NOT NULL REFERENCES packs(id) ON DELETE CASCADE,
                    rel_path TEXT NOT NULL,
                    kind TEXT NOT NULL,
                    format TEXT,
                    bytes INTEGER NOT NULL DEFAULT 0,
                    mtime TEXT,
                    sha256 TEXT,
                    duplicate_of INTEGER REFERENCES files(id) ON DELETE SET NULL,
                    duration_s REAL,
                    channels INTEGER,
                    sample_rate INTEGER,
                    width INTEGER,
                    height INTEGER,
                    tri_count INTEGER,
                    has_particle_system INTEGER,
                    tags TEXT NOT NULL DEFAULT '',
                    quarantined INTEGER NOT NULL DEFAULT 0,
                    quarantine_reason TEXT,
                    words TEXT NOT NULL DEFAULT '',
                    UNIQUE (pack_id, rel_path));
                CREATE INDEX files_kind ON files(kind);
                CREATE INDEX files_sha256 ON files(sha256);

                CREATE TABLE usages (
                    game TEXT NOT NULL,
                    file_id INTEGER NOT NULL REFERENCES files(id),
                    cue_id TEXT NOT NULL,
                    added_at TEXT NOT NULL,
                    UNIQUE (game, cue_id));
                CREATE INDEX usages_file ON usages(file_id);

                CREATE VIRTUAL TABLE files_fts USING fts5(words, tags, content='files', content_rowid='id');
                CREATE TRIGGER files_ai AFTER INSERT ON files BEGIN
                    INSERT INTO files_fts(rowid, words, tags) VALUES (new.id, new.words, new.tags);
                END;
                CREATE TRIGGER files_ad AFTER DELETE ON files BEGIN
                    INSERT INTO files_fts(files_fts, rowid, words, tags) VALUES ('delete', old.id, old.words, old.tags);
                END;
                CREATE TRIGGER files_au AFTER UPDATE ON files BEGIN
                    INSERT INTO files_fts(files_fts, rowid, words, tags) VALUES ('delete', old.id, old.words, old.tags);
                    INSERT INTO files_fts(rowid, words, tags) VALUES (new.id, new.words, new.tags);
                END;

                PRAGMA user_version = {SchemaVersion};
                """;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            // Another command may be writing on a slow, busy disk: wait minutes for it rather than fail.
            DefaultTimeout = 300,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; "
            + "PRAGMA cache_size = -65536;"; // 64 MB: the catalog is read again and again, often from a slow disk.
        command.ExecuteNonQuery();
        return connection;
    }

    // ---- plumbing ----

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private SqliteCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(sql, parameters);
        command.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(sql, parameters);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    private T? QuerySingle<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
        where T : class =>
        Query(sql, read, parameters).FirstOrDefault();

    private static FileRecord ReadFile(SqliteDataReader r, int c) => new()
    {
        Id = r.GetInt64(c),
        PackId = r.GetString(c + 1),
        RelPath = r.GetString(c + 2),
        Kind = FromKebab<AssetKind>(r.GetString(c + 3)),
        Format = NullableString(r, c + 4),
        Bytes = r.GetInt64(c + 5),
        Mtime = NullableDate(r, c + 6),
        Sha256 = NullableString(r, c + 7),
        DuplicateOf = r.IsDBNull(c + 8) ? null : r.GetInt64(c + 8),
        DurationSeconds = r.IsDBNull(c + 9) ? null : r.GetDouble(c + 9),
        Channels = r.IsDBNull(c + 10) ? null : r.GetInt32(c + 10),
        SampleRate = r.IsDBNull(c + 11) ? null : r.GetInt32(c + 11),
        Width = r.IsDBNull(c + 12) ? null : r.GetInt32(c + 12),
        Height = r.IsDBNull(c + 13) ? null : r.GetInt32(c + 13),
        TriCount = r.IsDBNull(c + 14) ? null : r.GetInt32(c + 14),
        HasParticleSystem = r.IsDBNull(c + 15) ? null : r.GetBoolean(c + 15),
        Tags = r.GetString(c + 16).Split(' ', StringSplitOptions.RemoveEmptyEntries),
        Quarantined = r.GetBoolean(c + 17),
        QuarantineReason = NullableString(r, c + 18),
    };

    private LibraryHit ReadHit(SqliteDataReader r)
    {
        var file = ReadFile(r, 0);
        const int c = FileColumnCount;
        return new LibraryHit
        {
            File = file,
            PackName = r.GetString(c),
            SourceId = r.GetString(c + 1),
            FullPath = Path.Combine(Options.Root, r.GetString(c + 2), file.RelPath.Replace('/', Path.DirectorySeparatorChar)),
            AttributionLine = NullableString(r, c + 3),
            Licence = r.IsDBNull(c + 4) ? null : ReadLicence(r, c + 4),
        };
    }

    private static UsageRecord ReadUsage(SqliteDataReader r) => new()
    {
        Game = r.GetString(0),
        FileId = r.GetInt64(1),
        CueId = r.GetString(2),
        AddedAt = NullableDate(r, 3) ?? default,
    };

    private static PackRecord ReadPack(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        SourceId = r.GetString(1),
        Name = r.GetString(2),
        Folder = r.GetString(3),
        Url = NullableString(r, 4),
        Version = NullableString(r, 5),
        LicenceId = NullableString(r, 6),
        AttributionLine = NullableString(r, 7),
        FetchedAt = NullableDate(r, 8),
        Bytes = r.GetInt64(9),
    };

    private static LicenceRecord ReadLicence(SqliteDataReader r, int c) => new()
    {
        Id = r.GetString(c),
        Name = r.GetString(c + 1),
        Url = NullableString(r, c + 2),
        AttributionRequired = r.GetBoolean(c + 3),
        CommercialOk = r.GetBoolean(c + 4),
        RedistributionOk = r.GetBoolean(c + 5),
        Verdict = FromKebab<LicenceVerdict>(r.GetString(c + 6)),
    };

    private static string? NullableString(SqliteDataReader r, int c) => r.IsDBNull(c) ? null : r.GetString(c);

    private static DateTimeOffset? NullableDate(SqliteDataReader r, int c) =>
        r.IsDBNull(c) ? null : DateTimeOffset.Parse(r.GetString(c), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string? ToText(DateTimeOffset? value) => value?.ToString("O", CultureInfo.InvariantCulture);

    private static string NormalizeRelPath(string relPath) => relPath.Replace('\\', '/').TrimStart('/');

    /// <summary><c>VfxPrefab</c> as <c>vfx-prefab</c>.</summary>
    internal static string ToKebab<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) builder.Append('-');
            builder.Append(char.ToLowerInvariant(name[i]));
        }
        return builder.ToString();
    }

    /// <summary><c>vfx-prefab</c> as <c>VfxPrefab</c>.</summary>
    internal static T FromKebab<T>(string value) where T : struct, Enum =>
        Enum.Parse<T>(value.Replace("-", ""), ignoreCase: true);
}
