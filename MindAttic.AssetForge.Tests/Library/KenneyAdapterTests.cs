using System.IO.Compression;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Tests.Library;

public class KenneyAdapterTests
{
    private string _folder = "";
    private string _store = "";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "assetforge-kenney-" + Guid.NewGuid().ToString("N"));
        _store = Path.Combine(_folder, "store");
        Directory.CreateDirectory(_store);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private void Zip(string name, params string[] entries)
    {
        using var zip = ZipFile.Open(Path.Combine(_folder, name), ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write("Kenney, License: Creative Commons Zero, CC0");
        }
    }

    private void Folder(string relPath, string licence)
    {
        Directory.CreateDirectory(Path.Combine(_folder, relPath));
        File.WriteAllText(Path.Combine(_folder, relPath, "License.txt"), licence);
        File.WriteAllText(Path.Combine(_folder, relPath, "tile.png"), "tile");
    }

    private async Task<FetchReport> Run()
    {
        using var db = LibraryDb.Open(new LibraryOptions { Root = _store });
        var guard = new FreeSpaceGuard(() => long.MaxValue);
        using var downloader = new Downloader(new SocketsHttpHandler(), new HostThrottle(TimeSpan.Zero), guard);
        return await new FetchRunner(db, downloader, guard, folder => new LibraryIndexer(db).Index(folder)).Run(new KenneyAdapter(_folder));
    }

    [Test]
    public async Task Run_ImportsDownloadedZipsOnceEach()
    {
        Zip("kenney_particle-pack.zip", "License.txt", "PNG/smoke.png");
        Zip("kenney_particle-pack (1).zip", "License.txt", "PNG/smoke.png");
        Zip("kenney_platformer-kit_4.1.zip", "License.txt");
        Zip("kenney_no-licence.zip", "PNG/a.png");
        Zip("holiday.zip", "License.txt");
        var report = await Run();
        Assert.That(report.Packs.Select(p => (p.Pack, p.Status)), Is.EquivalentTo(new[]
        {
            ("particle-pack", FetchStatus.Fetched), ("platformer-kit", FetchStatus.Fetched),
        }));
        Assert.That(File.Exists(Path.Combine(_store, "Kenney/particle-pack/PNG/smoke.png")), Is.True);
        Assert.That(File.Exists(Path.Combine(_folder, "kenney_particle-pack.zip")), Is.True);
    }

    [Test]
    public async Task Run_ImportsTheBundlesFolders()
    {
        Folder("All-in-1/2D assets/Abstract Platformer", "Kenney (www.kenney.nl), CC0 1.0 Universal");
        Folder("All-in-1/2D assets/Someone Else", "CC0 1.0 Universal");
        var report = await Run();
        Assert.That(report.Packs.Select(p => p.Pack), Is.EqualTo(new[] { "abstract-platformer" }));
        Assert.That(File.Exists(Path.Combine(_store, "Kenney/abstract-platformer/tile.png")), Is.True);
    }

    [Test]
    public async Task Run_AFolderStillBeingDownloadedFails()
    {
        Folder("Pack", "Kenney, CC0 1.0 Universal");
        File.WriteAllText(Path.Combine(_folder, "Pack/sound.wav.!qB"), "half");
        Assert.That((await Run()).Packs.Single().Status, Is.EqualTo(FetchStatus.Failed));
        Assert.That(Directory.Exists(Path.Combine(_store, "Kenney/pack")), Is.False);
    }
}
