using Microsoft.Data.Sqlite;
using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class LibraryDbTests
{
    private string _root = "";

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "assetforge-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private LibraryDb OpenDb() => LibraryDb.Open(new LibraryOptions { Root = _root });

    // Two sources (CC0 and CC-BY) and three packs, one of them overriding its source's licence.
    private static void Seed(LibraryDb db)
    {
        db.UpsertLicence(new LicenceRecord
        {
            Id = "cc0", Name = "CC0 1.0", CommercialOk = true, RedistributionOk = true, Verdict = LicenceVerdict.Accept,
        });
        db.UpsertLicence(new LicenceRecord
        {
            Id = "cc-by-4.0", Name = "CC BY 4.0", AttributionRequired = true, CommercialOk = true,
            RedistributionOk = true, Verdict = LicenceVerdict.AcceptAttribution,
        });
        db.UpsertSource(new SourceRecord { Id = "kenney", Name = "Kenney", LicenceId = "cc0", CommercialOk = true });
        db.UpsertSource(new SourceRecord
        {
            Id = "oga", Name = "OpenGameArt", LicenceId = "cc0", AttributionLine = "Source credit",
        });
        db.UpsertPack(new PackRecord { Id = "kenney/impact", SourceId = "kenney", Name = "Impact Sounds", Folder = @"kenney\impact" });
        db.UpsertPack(new PackRecord { Id = "kenney/fx", SourceId = "kenney", Name = "Particle Pack", Folder = @"kenney\fx" });
        db.UpsertPack(new PackRecord
        {
            Id = "oga/swords", SourceId = "oga", Name = "Sword Sounds", Folder = @"oga\swords",
            LicenceId = "cc-by-4.0", AttributionLine = "Swords by Someone (CC BY 4.0)",
        });
    }

    private static long AddSfx(LibraryDb db, string pack, string path, double seconds, bool quarantined = false) =>
        db.UpsertFile(new FileRecord
        {
            PackId = pack, RelPath = path, Kind = AssetKind.Sfx, Format = "wav", DurationSeconds = seconds,
            Quarantined = quarantined, QuarantineReason = quarantined ? "unknown licence" : null,
        });

    [Test]
    public void Open_CreatesCatalogUnderRoot()
    {
        using var db = OpenDb();
        Assert.That(File.Exists(Path.Combine(_root, "library.db")), Is.True);
        Assert.That(db.RecreatedReason, Is.Null);
    }

    [Test]
    public void Open_ExistingCatalogKeepsRows()
    {
        using (var db = OpenDb()) Seed(db);
        using var reopened = OpenDb();
        Assert.That(reopened.RecreatedReason, Is.Null);
        Assert.That(reopened.GetSource("kenney")?.Name, Is.EqualTo("Kenney"));
    }

    [Test]
    public void Open_OtherSchemaVersionRecreatesAndSaysSo()
    {
        using (var db = OpenDb()) Seed(db);
        using (var connection = new SqliteConnection($"Data Source={Path.Combine(_root, "library.db")};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA user_version = {LibraryDb.SchemaVersion + 1}";
            command.ExecuteNonQuery();
        }

        using var reopened = OpenDb();
        Assert.That(reopened.RecreatedReason, Does.Contain("recreated"));
        Assert.That(reopened.GetSource("kenney"), Is.Null);
        Assert.That(reopened.GetLicences(), Is.Empty);
    }

    [Test]
    public void Open_RefusesAnotherAppsDatabase()
    {
        var path = Path.Combine(_root, "library.db");
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE meshes (id INTEGER); INSERT INTO meshes VALUES (1);";
            command.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => OpenDb().Dispose());
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
    }

    [Test]
    public void Upsert_RoundTripsEveryRecord()
    {
        using var db = OpenDb();
        Seed(db);
        var fetched = new DateTimeOffset(2026, 12, 16, 6, 0, 0, TimeSpan.Zero);
        db.UpsertSource(new SourceRecord
        {
            Id = "kenney", Name = "Kenney", Homepage = "https://kenney.nl", LicenceId = "cc0", CommercialOk = true,
            RedistributionOk = true, FetchedAt = fetched, TermsNotes = "CC0 on every pack page",
        });

        var source = db.GetSource("kenney")!;
        Assert.That(source.Homepage, Is.EqualTo("https://kenney.nl"));
        Assert.That(source.RedistributionOk, Is.True);
        Assert.That(source.FetchedAt, Is.EqualTo(fetched));
        Assert.That(db.GetLicence("cc-by-4.0")!.Verdict, Is.EqualTo(LicenceVerdict.AcceptAttribution));
        Assert.That(db.GetPack("oga/swords")!.LicenceId, Is.EqualTo("cc-by-4.0"));

        var id = db.UpsertFile(new FileRecord
        {
            PackId = "kenney/fx", RelPath = @"Prefabs\FireBurst.prefab", Kind = AssetKind.VfxPrefab, Format = "prefab",
            Bytes = 1234, Sha256 = "ab", HasParticleSystem = true, Tags = ["fire", "explosion"],
        });
        var file = db.GetFile(id)!;
        Assert.That(file.RelPath, Is.EqualTo("Prefabs/FireBurst.prefab"));
        Assert.That(file.Kind, Is.EqualTo(AssetKind.VfxPrefab));
        Assert.That(file.HasParticleSystem, Is.True);
        Assert.That(file.Tags, Is.EqualTo(new[] { "fire", "explosion" }));
        Assert.That(db.GetFile("kenney/fx", "Prefabs/FireBurst.prefab")!.Id, Is.EqualTo(id));
    }

    [Test]
    public void UpsertFile_SamePathUpdatesInPlaceAndReindexes()
    {
        using var db = OpenDb();
        Seed(db);
        var first = AddSfx(db, "kenney/impact", "impactMetal_000.ogg", 0.5);
        var second = db.UpsertFile(new FileRecord
        {
            PackId = "kenney/impact", RelPath = "impactMetal_000.ogg", Kind = AssetKind.Sfx, DurationSeconds = 0.5,
            Tags = ["clang"],
        });

        Assert.That(second, Is.EqualTo(first));
        Assert.That(db.Search("clang").Select(h => h.File.Id), Is.EqualTo(new[] { first }));
    }

    [Test]
    public void Search_MatchesPathWordsTagsAndPrefixes()
    {
        using var db = OpenDb();
        Seed(db);
        var swing = AddSfx(db, "oga/swords", "Combat/SwordSwing01.wav", 0.8);
        AddSfx(db, "kenney/impact", "impactWood_heavy_000.ogg", 0.4);

        Assert.That(db.Search("sword swing").Select(h => h.File.Id), Is.EqualTo(new[] { swing }));
        Assert.That(db.Search("swordswing").Select(h => h.File.Id), Is.EqualTo(new[] { swing }));
        Assert.That(db.Search("comb").Select(h => h.File.Id), Is.EqualTo(new[] { swing }));
        Assert.That(db.Search("dragon"), Is.Empty);
    }

    [Test]
    public void Search_JoinsLicenceAndAttributionWithPackOverride()
    {
        using var db = OpenDb();
        Seed(db);
        AddSfx(db, "oga/swords", "SwordSwing01.wav", 0.8);
        AddSfx(db, "kenney/impact", "impactSword_000.ogg", 0.4);

        var hits = db.Search("sword").ToDictionary(h => h.File.PackId);
        Assert.That(hits["oga/swords"].Licence!.Id, Is.EqualTo("cc-by-4.0"));
        Assert.That(hits["oga/swords"].AttributionLine, Is.EqualTo("Swords by Someone (CC BY 4.0)"));
        Assert.That(hits["oga/swords"].FullPath, Is.EqualTo(Path.Combine(_root, @"oga\swords", "SwordSwing01.wav")));
        Assert.That(hits["kenney/impact"].Licence!.Id, Is.EqualTo("cc0"));
        Assert.That(hits["kenney/impact"].SourceId, Is.EqualTo("kenney"));
    }

    [Test]
    public void Search_FiltersByKind()
    {
        using var db = OpenDb();
        Seed(db);
        var sfx = AddSfx(db, "kenney/impact", "explosion_000.ogg", 1.5);
        db.UpsertFile(new FileRecord { PackId = "kenney/fx", RelPath = "Explosion.prefab", Kind = AssetKind.VfxPrefab });

        Assert.That(db.Search("explosion"), Has.Count.EqualTo(2));
        Assert.That(db.Search("explosion", new LibrarySearch { Kind = AssetKind.Sfx }).Select(h => h.File.Id),
            Is.EqualTo(new[] { sfx }));
    }

    [Test]
    public void Search_FiltersByMaxSecondsAndDropsUnmeasured()
    {
        using var db = OpenDb();
        Seed(db);
        var shortHit = AddSfx(db, "kenney/impact", "hit_short.ogg", 0.3);
        AddSfx(db, "kenney/impact", "hit_long.ogg", 4.0);
        db.UpsertFile(new FileRecord { PackId = "kenney/impact", RelPath = "hit_unmeasured.ogg", Kind = AssetKind.Sfx });

        Assert.That(db.Search("hit", new LibrarySearch { MaxSeconds = 2 }).Select(h => h.File.Id),
            Is.EqualTo(new[] { shortHit }));
    }

    [Test]
    public void Search_FiltersByEffectiveLicence()
    {
        using var db = OpenDb();
        Seed(db);
        var cc0 = AddSfx(db, "kenney/impact", "impactSword_000.ogg", 0.4);
        var ccBy = AddSfx(db, "oga/swords", "SwordSwing01.wav", 0.8);

        Assert.That(db.Search("sword", new LibrarySearch { LicenceId = "cc0" }).Select(h => h.File.Id),
            Is.EqualTo(new[] { cc0 }));
        Assert.That(db.Search("sword", new LibrarySearch { LicenceId = "cc-by-4.0" }).Select(h => h.File.Id),
            Is.EqualTo(new[] { ccBy }));
    }

    [Test]
    public void Search_ExcludesQuarantinedUnlessAsked()
    {
        using var db = OpenDb();
        Seed(db);
        var clean = AddSfx(db, "kenney/impact", "door_open.ogg", 0.6);
        var held = AddSfx(db, "kenney/impact", "door_close.ogg", 0.6, quarantined: true);

        Assert.That(db.Search("door").Select(h => h.File.Id), Is.EqualTo(new[] { clean }));
        Assert.That(db.Search("door", new LibrarySearch { IncludeQuarantined = true }).Select(h => h.File.Id),
            Is.EquivalentTo(new[] { clean, held }));
    }

    [Test]
    public void Search_NoWordsListsFilteredFiles()
    {
        using var db = OpenDb();
        Seed(db);
        AddSfx(db, "kenney/impact", "a.ogg", 0.2);
        db.UpsertFile(new FileRecord { PackId = "kenney/fx", RelPath = "b.prefab", Kind = AssetKind.VfxPrefab });

        Assert.That(db.Search("", new LibrarySearch { Kind = AssetKind.VfxPrefab }).Select(h => h.File.RelPath),
            Is.EqualTo(new[] { "b.prefab" }));
    }

    [Test]
    public void UpsertUsage_OneFilePerGameAndCue()
    {
        using var db = OpenDb();
        Seed(db);
        var first = AddSfx(db, "kenney/impact", "a.ogg", 0.2);
        var second = AddSfx(db, "kenney/impact", "b.ogg", 0.2);

        db.UpsertUsage(new UsageRecord { Game = "prologue", FileId = first, CueId = "hit" });
        db.UpsertUsage(new UsageRecord { Game = "prologue", FileId = second, CueId = "hit" });
        db.UpsertUsage(new UsageRecord { Game = "somnolith", FileId = first, CueId = "hit" });

        Assert.That(db.GetUsages("prologue").Select(u => u.FileId), Is.EqualTo(new[] { second }));
        Assert.That(db.GetUsages("somnolith").Select(u => u.FileId), Is.EqualTo(new[] { first }));
    }

    [Test]
    public void PathWords_SplitsCaseDigitsAndSeparators()
    {
        Assert.That(LibraryDb.PathWords("Combat/SwordSwing01.wav"),
            Is.EqualTo(new[] { "combat", "sword", "swing", "01", "swordswing01", "wav" }));
        Assert.That(LibraryDb.PathWords("UIClick_soft"), Is.EqualTo(new[] { "ui", "click", "uiclick", "soft" }));
    }

    [Test]
    public void Kebab_RoundTrips()
    {
        Assert.That(LibraryDb.ToKebab(AssetKind.VfxPrefab), Is.EqualTo("vfx-prefab"));
        Assert.That(LibraryDb.FromKebab<LicenceVerdict>("accept-attribution"), Is.EqualTo(LicenceVerdict.AcceptAttribution));
    }
}
