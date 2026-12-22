using System.Net;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Tests.Library;

public class AmbientCgAdapterTests
{
    // Cut down from a real answer.
    private const string Answer = """
        { "numberOfResults": 3, "foundAssets": [
          { "assetId": "Facade021A", "displayName": "Facade 021 A", "tags": ["021", "brick", "windows"],
            "downloadFolders": { "default": { "downloadFiletypeCategories": { "zip": { "downloads": [
              { "downloadLink": "https://ambientcg.com/get?file=Facade021A_1K-JPG.zip", "fileName": "Facade021A_1K-JPG.zip", "size": 5, "filetype": "zip", "attribute": "1K-JPG" },
              { "downloadLink": "https://ambientcg.com/get?file=Facade021A_2K-JPG.zip", "fileName": "Facade021A_2K-JPG.zip", "size": 14, "filetype": "zip", "attribute": "2K-JPG" } ] } } } } },
          { "assetId": "NightHDRI012", "displayName": "Night HDRI 012", "tags": [],
            "downloadFolders": { "default": { "downloadFiletypeCategories": { "zip": { "downloads": [
              { "downloadLink": "https://ambientcg.com/get?file=NightHDRI012_2K.zip", "fileName": "NightHDRI012_2K.zip", "size": 10, "filetype": "zip", "attribute": "2K" } ] } } } } },
          { "assetId": "Nothing001", "displayName": "Nothing 001", "tags": [], "downloadFolders": [] } ] }
        """;

    private static Downloader Answering(string text) =>
        new(new Handler(text), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));

    [Test]
    public async Task ListPacks_TakesTheTwoKDownload()
    {
        using var downloader = Answering(Answer);
        var adapter = new AmbientCgAdapter();
        var packs = await adapter.ListPacks(downloader, default);
        Assert.That(packs.Select(p => (p.Name, p.Bytes)), Is.EqualTo(new (string, long?)[] { ("Facade021A", 14), ("NightHDRI012", 10) }));
        Assert.That(packs[0].Tags, Does.Contain("brick"));
        var file = (await adapter.GetFiles(packs[0], downloader, default)).Single();
        Assert.That(file.Url!.Query, Is.EqualTo("?file=Facade021A_2K-JPG.zip"));
    }

    [Test]
    public void ListPacks_SaysWhenTheAnswerIsNotTheApis()
    {
        using var downloader = Answering("<html>");
        Assert.ThrowsAsync<FetchException>(() => new AmbientCgAdapter().ListPacks(downloader, default));
    }

    [Test]
    public void SourceNote_KeepsLicenceAndTags()
    {
        var folder = Directory.CreateTempSubdirectory("assetforge-note-").FullName;
        try
        {
            SourceNote.Write(folder, "Facade", LicencePolicy.Known["cc-by-4.0"], "Facade by Someone", "https://example.test", ["brick", "old wall"]);
            var detected = LicenceDetector.Detect(folder);
            Assert.That((detected.Licence.Id, detected.AttributionLine), Is.EqualTo(("cc-by-4.0", "Facade by Someone")));
            var tags = Tagger.Tags(new FileRecord { PackId = "x/Facade021A", RelPath = "color.jpg" }, SourceNote.Tags(folder));
            Assert.That(tags, Is.SupersetOf(new[] { "brick", "wall" }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Handler(string text) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/robots.txt"
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage { Content = new StringContent(text) });
    }
}
