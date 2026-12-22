using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class KnownSourcesTests
{
    private const string Registry = """
        {
          "sources": [ { "id": "Pub", "name": "Publisher" }, { "id": "Repo", "name": "Repo" } ],
          "folders": [
            { "folder": "loose_pack", "source": "Pub", "licence": "ego-audio", "whole": true },
            { "folder": "Free/Repo", "source": "Repo", "licence": "unknown", "whole": true },
            { "folder": "Free/Models", "source": "Pub", "packsIn": "Models" }
          ]
        }
        """;

    private string _root = "";

    [SetUp]
    public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "assetforge-known-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    private void Write(string relPath, string text)
    {
        var path = Path.Combine(_root, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Test]
    public void Index_FollowsTheRegistry()
    {
        Write("loose_pack/Album/track.wav", "track");
        Write("Free/Repo/LICENSE", "MIT License\nCopyright (c) 2020 Someone");
        Write("Free/Repo/model.txt", "model");
        Write("Free/Models/README.md", "about");
        Write("Free/Models/Models/Duck/LICENSE.md", "CC0 1.0");
        Write("Free/Models/Models/Duck/duck.txt", "duck");
        Write("Free/Stranger/pack/thing.txt", "thing");
        using var db = LibraryDb.Open(new LibraryOptions { Root = _root });
        new LibraryIndexer(db, sources: KnownSources.Parse(Registry)).Index();

        Assert.That(db.GetPacks().Select(p => p.Id),
            Is.EquivalentTo(new[] { "Pub/loose_pack", "Repo/Repo", "Pub/Duck", "Stranger/pack" }));
        Assert.That(db.GetSource("Pub")!.Name, Is.EqualTo("Publisher"));
        Assert.That(db.GetFile("Pub/loose_pack", "Album/track.wav")!.Quarantined, Is.False);
        // The repo's own MIT file does not override the registry's refusal.
        Assert.That(db.GetFile("Repo/Repo", "model.txt")!.QuarantineReason, Is.EqualTo("no known licence"));
        Assert.That(db.GetFile("Pub/Duck", "duck.txt")!.Quarantined, Is.False);
        Assert.That(db.GetFile("Stranger/pack", "thing.txt")!.Quarantined, Is.True);
    }

    [Test]
    public void Detect_ReadsASourceNote()
    {
        Write("pack/SOURCE.txt", "Title: Ships\nAuthor: Carlos\nLicence: CC-BY 3.0");
        var detected = LicenceDetector.Detect(Path.Combine(_root, "pack"));
        Assert.That((detected.Licence.Id, detected.AttributionLine), Is.EqualTo(("cc-by-3.0", "Carlos")));
    }

    [Test]
    public void Default_CreditsWhatNeedsCredit()
    {
        Directory.CreateDirectory(_root);
        Assert.That(KnownSources.Default.Folders, Is.Not.Empty);
        foreach (var folder in KnownSources.Default.Folders.Where(f => f.Licence is not null))
            if (LicencePolicy.Known[folder.Licence!].AttributionRequired)
                Assert.That(folder.Attribution, Is.Not.Null.And.Not.Empty, folder.Folder);
    }

    [TestCase("""{ "sources": [], "folders": [ { "folder": "a", "source": "nobody" } ] }""")]
    [TestCase("""{ "sources": [ { "id": "a", "name": "a" } ], "folders": [ { "folder": "a", "source": "a", "licence": "cc-zero" } ] }""")]
    public void Parse_RefusesUnknownNames(string json) =>
        Assert.Throws<InvalidDataException>(() => KnownSources.Parse(json));
}
