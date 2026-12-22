using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Tests.Library;

public class SonnissAdapterTests
{
    private string _folder = "";
    private Downloader _downloader = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "assetforge-sonniss-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _downloader = new Downloader(new SocketsHttpHandler(), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));
    }

    [TearDown]
    public void TearDown()
    {
        _downloader.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public async Task ListPacks_NamesEachBundlePart()
    {
        foreach (var name in new[] { "Sonniss.com-GDC2026-GameAudioBundle1of5.zip", "Sonniss.com-GDC2024-GameAudioBundle12of12.zip", "holiday.zip" })
            File.WriteAllText(Path.Combine(_folder, name), "zip");
        var adapter = new SonnissAdapter(_folder);
        var packs = await adapter.ListPacks(_downloader, default);
        Assert.That(packs.Select(p => p.Name), Is.EqualTo(new[] { "2024-12of12", "2026-1of5" }));
        var files = await adapter.GetFiles(packs[1], _downloader, default);
        Assert.That(files.Single().LocalPath, Does.EndWith("Sonniss.com-GDC2026-GameAudioBundle1of5.zip"));
    }

    [Test]
    public void ListPacks_AsksForTheZips() =>
        Assert.ThrowsAsync<ArgumentException>(() => new SonnissAdapter(null).ListPacks(_downloader, default));

    [Test]
    public void Source_IsUsableButNotRedistributable()
    {
        var licence = LicencePolicy.Known[new SonnissAdapter(null).Source.LicenceId];
        Assert.That((LicencePolicy.IsUsable(licence), licence.AttributionRequired, licence.RedistributionOk), Is.EqualTo((true, false, false)));
    }
}
