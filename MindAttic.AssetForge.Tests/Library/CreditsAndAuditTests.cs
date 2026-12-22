using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class CreditsAndAuditTests
{
    private string _root = "";
    private LibraryDb _db = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "assetforge-credits-" + Guid.NewGuid().ToString("N"));
        Write("Kenney/impact/License.txt", "Creative Commons Zero, CC0");
        Write("Kenney/impact/hit.wav", "hit");
        Write("Kenney/impact/hit2.wav", "hit");
        Write("Oga/swords/License.txt", "Author: Someone Else\nCC BY 4.0");
        Write("Oga/swords/swing.wav", "swing");
        Write("Mystery/stuff/thing.wav", "thing");
        Write("Sonniss/2024/License.txt", "Sonniss GDC Game Audio Bundle, royalty free");
        Write("Sonniss/2024/boom.wav", "boom");
        _db = LibraryDb.Open(new LibraryOptions { Root = _root });
        new LibraryIndexer(_db).Index();
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private void Write(string relPath, string text)
    {
        var path = Path.Combine(_root, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Test]
    public void Credits_RequireCcByAndThankCc0()
    {
        _db.Use("game", "Oga/swords/swing.wav", "swing");
        _db.Use("game", Path.Combine(_root, "Kenney", "impact", "hit.wav"), "hit");
        var credits = Credits.For(_db, "game");
        Assert.That(credits.Required.Select(p => (p.Title, p.AttributionLine, p.Licence.Id)),
            Is.EqualTo(new[] { ("swords", "Someone Else", "cc-by-4.0") }));
        Assert.That(credits.Thanks.Select(p => p.Title), Is.EqualTo(new[] { "impact" }));
        Assert.That(credits.ToMarkdown(), Does.Contain(
            "- swords: Someone Else. Licence: [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)"));
        Assert.That(credits.ToText(), Does.Contain("impact, Kenney"));
    }

    [Test]
    public void Use_RefusesAQuarantinedFile()
    {
        Assert.That(() => _db.Use("game", "Mystery/stuff/thing.wav", "thing"),
            Throws.InvalidOperationException.With.Message.Contains("no known licence"));
        Assert.That(_db.GetUsages("game"), Is.Empty);
        Assert.Throws<InvalidOperationException>(() => _db.Use("game", "no/such/file.wav", "x"));
    }

    [Test]
    public void Audit_CleanLibraryIsOk()
    {
        _db.Use("game", "Kenney/impact/hit.wav", "hit");
        var audit = Audit.Run(_db);
        Assert.That((audit.Ok, audit.UnknownLicence, audit.Rejected), Is.EqualTo((true, 1, 0)));
    }

    [Test]
    public void Audit_FlagsWhatAGameShouldNotShip()
    {
        var hit = _db.Use("game", "Kenney/impact/hit.wav", "hit");
        _db.Use("game", "Kenney/impact/hit2.wav", "thud");
        _db.Use("game", "Sonniss/2024/boom.wav", "boom");
        _db.UpsertUsage(new UsageRecord
        {
            Game = "game", CueId = "thing", FileId = _db.FindHit("Mystery/stuff/thing.wav")!.File.Id,
        });
        File.Delete(hit.FullPath);

        var audit = Audit.Run(_db);
        Assert.That(audit.Ok, Is.False);
        Assert.That(audit.UsedNotAllowed.Select(u => u.Cue), Is.EqualTo(new[] { "thing" }));
        Assert.That(audit.UsedNotRedistributable.Select(u => u.Cue), Is.EqualTo(new[] { "boom" }));
        Assert.That(audit.UsedMissing.Select(u => u.Cue), Is.EqualTo(new[] { "hit" }));
        Assert.That(audit.UsedTwice.Select(u => u.Cue), Is.EquivalentTo(new[] { "hit", "thud" }));
    }
}
