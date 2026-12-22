using MindAttic.AssetForge.Cli;
using MindAttic.AssetForge.Library;

namespace MindAttic.AssetForge.Tests.Library;

public class LibraryCommandsTests
{
    [Test]
    public void Index_DefaultsToTheStore() =>
        Assert.That(LibraryCommands.Parse(["index"]), Is.EqualTo(new IndexCommand(new LibraryOptions(), null)));

    [Test]
    public void Search_ReadsEveryFilter()
    {
        var parsed = LibraryCommands.Parse(["search", "--kind", "vfx-prefab", "sword swing", "--max-seconds", "1.5",
            "--licence", "cc0", "--limit", "5", "--include-quarantined", "--root", @"C:\a", "--db", @"C:\b.db"]);
        Assert.That(parsed, Is.EqualTo(new SearchCommand(
            new LibraryOptions { Root = @"C:\a", CatalogPath = @"C:\b.db" }, "sword swing",
            new LibrarySearch { Kind = AssetKind.VfxPrefab, MaxSeconds = 1.5, LicenceId = "cc0-1.0", Limit = 5, IncludeQuarantined = true })));
    }

    [Test]
    public void ShowUseAndAudit_ReadTheirWords()
    {
        Assert.That(LibraryCommands.Parse(["show", "12"]), Is.EqualTo(new ShowCommand(new LibraryOptions(), "12")));
        Assert.That(LibraryCommands.Parse(["use", "game", "a/b/c.wav", "hit"]),
            Is.EqualTo(new UseCommand(new LibraryOptions(), "game", "a/b/c.wav", "hit")));
        Assert.That(LibraryCommands.Parse(["audit"]), Is.EqualTo(new AuditCommand(new LibraryOptions())));
    }

    [Test]
    public void Credits_FormatFollowsTheFileName()
    {
        Assert.That(LibraryCommands.Parse(["credits", "game"]), Is.EqualTo(new CreditsCommand(new LibraryOptions(), "game", null, true)));
        Assert.That(LibraryCommands.Parse(["credits", "game", "--out", "c.txt"]),
            Is.EqualTo(new CreditsCommand(new LibraryOptions(), "game", "c.txt", false)));
    }

    [TestCase("")]
    [TestCase("fetch")]
    [TestCase("search")]
    [TestCase("search x --kind nonsense")]
    [TestCase("search x --kind 3")]
    [TestCase("search x --licence nonsense")]
    [TestCase("search x --max-seconds soon")]
    [TestCase("search x --limit")]
    [TestCase("search x y")]
    [TestCase("use game file")]
    [TestCase("credits game --format pdf")]
    [TestCase("audit --verbose")]
    public void Mistakes_AreRefused(string line) =>
        Assert.Throws<ArgumentException>(() => LibraryCommands.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
