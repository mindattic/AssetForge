using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class LibraryIndexerTests
{
    private string _root = "";

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "assetforge-index-" + Guid.NewGuid().ToString("N"));
        Write("Kenney/impact-sounds/License.txt", "License: Creative Commons Zero, CC0");
        Write("Kenney/impact-sounds/Audio/SwordHits01.wav", "sword");
        Write("Kenney/impact-sounds/Audio/copy_of_hit.wav", "sword");
        Write("Mystery/stuff/thing.png", "thing");
        Write("Mystery/loose.png", "loose");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    private void Write(string relPath, string text)
    {
        var path = Path.Combine(_root, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private LibraryDb OpenDb() => LibraryDb.Open(new LibraryOptions { Root = _root });

    [Test]
    public void Index_FilesPacksUnderTheirLicence()
    {
        using var db = OpenDb();
        var counts = new LibraryIndexer(db).Index();
        Assert.That(counts, Is.EqualTo(new IndexCounts { Packs = 3, Added = 5, Quarantined = 2, Duplicates = 1 }));

        Assert.That(db.GetPack("Kenney/impact-sounds")!.LicenceId, Is.EqualTo("cc0-1.0"));
        var sword = db.GetFile("Kenney/impact-sounds", "Audio/SwordHits01.wav")!;
        Assert.That(sword.Kind, Is.EqualTo(AssetKind.Sfx));
        Assert.That(sword.Quarantined, Is.False);
        Assert.That(sword.Tags, Is.SupersetOf(new[] { "kenney", "impact", "sound", "audio", "sword", "hit" }));
        Assert.That(db.GetFile("Kenney/impact-sounds", "Audio/copy_of_hit.wav")!.DuplicateOf ?? sword.DuplicateOf, Is.Not.Null);

        Assert.That(db.GetFile("Mystery/stuff", "thing.png")!.QuarantineReason, Is.EqualTo("no known licence"));
        Assert.That(db.GetFile("Mystery/_root", "loose.png")!.Quarantined, Is.True);
        Assert.That(db.Search("swords").Select(h => h.File.Id), Is.EqualTo(new[] { sword.Id }));
    }

    [Test]
    public void Index_AgainReadsOnlyWhatChanged()
    {
        using var db = OpenDb();
        var indexer = new LibraryIndexer(db);
        indexer.Index();
        Assert.That(indexer.Index(), Is.EqualTo(new IndexCounts { Packs = 3, Unchanged = 5, Quarantined = 2, Duplicates = 1 }));

        Write("Kenney/impact-sounds/Audio/SwordHits01.wav", "a longer sword");
        File.Delete(Path.Combine(_root, "Kenney/impact-sounds/Audio/copy_of_hit.wav"));
        Assert.That(indexer.Index("kenney/impact-sounds"),
            Is.EqualTo(new IndexCounts { Packs = 1, Updated = 1, Unchanged = 1, Removed = 1 }));
    }

    [Test]
    public void Index_OnePackLinksItsDuplicatesInOtherPacks()
    {
        using var db = OpenDb();
        var indexer = new LibraryIndexer(db);
        indexer.Index();
        Write("Kenney/more-sounds/License.txt", "CC0 1.0 Universal");
        Write("Kenney/more-sounds/again.wav", "sword");
        indexer.Index("Kenney/more-sounds");
        Write("Kenney/more-sounds/third.wav", "sword");
        Assert.That(indexer.Index("Kenney/more-sounds").Duplicates, Is.EqualTo(2));
        var again = db.GetFile("Kenney/more-sounds", "again.wav")!;
        Assert.That(db.GetFile("Kenney/more-sounds", "third.wav")!.DuplicateOf, Is.EqualTo(again.DuplicateOf));
    }

    [Test]
    public void Index_AModelThatTimedOutIsTriedAgain()
    {
        Write("Kenney/impact-sounds/box.obj", "box");
        using var db = OpenDb();
        new LibraryIndexer(db, _ => throw new TimeoutException()).Index("Kenney/impact-sounds");
        Assert.That(db.GetFile("Kenney/impact-sounds", "box.obj")!.TriCount, Is.Null);
        var counts = new LibraryIndexer(db, _ => 12).Index("Kenney/impact-sounds");
        Assert.That((counts.Updated, db.GetFile("Kenney/impact-sounds", "box.obj")!.TriCount), Is.EqualTo((1, 12)));
        Assert.That(new LibraryIndexer(db, _ => 99).Index("Kenney/impact-sounds").Updated, Is.Zero);
    }

    [Test]
    public void Index_ALicenceFileAddedLaterReleasesThePack()
    {
        using var db = OpenDb();
        var indexer = new LibraryIndexer(db);
        indexer.Index();
        Write("Mystery/stuff/LICENSE", "CC0 1.0 Universal");
        var counts = indexer.Index("Mystery/stuff");
        Assert.That((counts.Added, counts.Updated, counts.Quarantined), Is.EqualTo((1, 1, 0)));
    }

    [Test]
    public void Index_ARejectedSubfolderIsHeldBackInAnAcceptedPack()
    {
        Write("Kenney/impact-sounds/Bonus/LICENSE.txt", "CC BY-NC 4.0");
        Write("Kenney/impact-sounds/Bonus/song.ogg", "song");
        using var db = OpenDb();
        new LibraryIndexer(db).Index();
        Assert.That(db.GetFile("Kenney/impact-sounds", "Bonus/song.ogg")!.QuarantineReason, Does.Contain("CC BY-NC"));
        Assert.That(db.GetFile("Kenney/impact-sounds", "Audio/SwordHits01.wav")!.Quarantined, Is.False);
    }

    [Test]
    public void Index_KeepsAFetchedPacksLicence()
    {
        using var db = OpenDb();
        LicencePolicy.Seed(db);
        db.UpsertSource(new SourceRecord { Id = "Mystery", Name = "Mystery", LicenceId = "cc0-1.0" });
        db.UpsertPack(new PackRecord
        {
            Id = "mystery/stuff-1", SourceId = "Mystery", Name = "Stuff", Folder = "Mystery/stuff", FetchedAt = DateTimeOffset.UtcNow,
        });
        new LibraryIndexer(db).Index("Mystery/stuff");
        Assert.That(db.GetFile("mystery/stuff-1", "thing.png")!.Quarantined, Is.False);
    }

    [Test]
    public void Index_AMissingFileInUseKeepsItsRow()
    {
        using var db = OpenDb();
        var indexer = new LibraryIndexer(db);
        indexer.Index();
        var file = db.GetFile("Kenney/impact-sounds", "Audio/SwordHits01.wav")!;
        db.UpsertUsage(new UsageRecord { Game = "game", FileId = file.Id, CueId = "hit" });
        Directory.Delete(Path.Combine(_root, "Kenney"), recursive: true);
        var counts = indexer.Index();
        Assert.That((counts.Removed, counts.MissingInUse), Is.EqualTo((2, 1)));
        Assert.That(db.GetFile(file.Id), Is.Not.Null);
    }

    [Test]
    public void Index_SkipsGitAndZipLeftovers()
    {
        Write("Kenney/impact-sounds/.git/objects/pack", "git");
        Write("Kenney/impact-sounds/__MACOSX/Audio/._hit.wav", "mac");
        Write("Kenney/.git/HEAD", "git");
        using var db = OpenDb();
        Assert.That(new LibraryIndexer(db).Index("Kenney/impact-sounds").Added, Is.EqualTo(3));
        Assert.That(db.GetPack("Kenney/.git"), Is.Null);
    }

    [Test]
    public void Index_UnknownPackIsAnError()
    {
        using var db = OpenDb();
        Assert.Throws<ArgumentException>(() => new LibraryIndexer(db).Index("no/such"));
    }

    [Test]
    public void Search_FindsAResolutionTag()
    {
        var tags = Tagger.Tags(new FileRecord { PackId = "s/p", RelPath = "brick.png", Width = 4096, Height = 4096 });
        Assert.That(tags, Does.Contain("4k"));
        using var db = OpenDb();
        new LibraryIndexer(db).Index();
        db.UpsertFile(new FileRecord { PackId = "Kenney/impact-sounds", RelPath = "brick.png", Tags = tags });
        Assert.That(db.Search("brick 4k"), Has.Count.EqualTo(1));
    }

    [TestCase("swords", "sword")]
    [TestCase("boxes", "box")]
    [TestCase("bodies", "body")]
    [TestCase("glass", "glass")]
    [TestCase("bus", "bus")]
    public void Singular_HandlesSimplePlurals(string word, string expected) =>
        Assert.That(Tagger.Singular(word), Is.EqualTo(expected));
}
