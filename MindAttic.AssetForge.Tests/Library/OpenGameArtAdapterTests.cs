using System.Net;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;
using NUnit.Framework;

namespace MindAttic.AssetForge.Tests.Library;

[TestFixture]
public class OpenGameArtAdapterTests
{
    private const string Start = "https://opengameart.org/content/some-sounds";

    private static string Entry(params string[] licences) => $"""
        <html><head><title>Big Boom | OpenGameArt.org</title></head><body><a href="/content/faq">FAQ</a>
        <div class="field field-name-title field-type-ds"><div class="field-items"><h2>Big &amp; Loud Boom</h2></div></div>
        <div class="field field-name-author-submitter field-type-ds"><div class="field-label">Author:&nbsp;</div>
          <span class='username'><a href="/users/someone" title="View user profile.">Someone</a></span></div>
        <div class="field field-name-field-art-tags field-type-taxonomy"><a href="/art-tags/boom">boom</a> <a href="/art-tags/sfx">SFX</a></div>
        <div class="field field-name-field-art-licenses field-type-list-text"><div class="field-label">License(s):&nbsp;</div>
          {string.Concat(licences.Select(l => $"<a href='#'><img src='x.png'><div class='license-name'>{l}</div></a>"))}</div>
        <div class="field field-name-field-art-attribution field-type-text"><div class="field-label">Copyright/Attribution Notice:&nbsp;</div>
          <div class="field-items">Credit Someone</div></div>
        <div class="field field-name-field-art-files field-type-file"><div class="field-label">File(s):&nbsp;</div>
          <span class="file"><a href="https://opengameart.org/sites/default/files/big%20boom_0.zip" type="application/zip; length=5">big boom.zip</a></span>
          <span class="file"><a href="https://opengameart.org/sites/default/files/boom.7z">boom.7z</a></span>
          <a href="https://elsewhere.test/sites/default/files/other.zip">other</a></div>
        <div class="field field-name-comments"><a href="/sites/default/files/not-this.zip">x</a></div></body></html>
        """;

    private static string Collection(params string[] slugs) => "<a href=\"/content/faq\">FAQ</a>"
        + string.Concat(slugs.Select(s => $"<span class=\"art-preview-title\"><a href=\"/content/{s}\">{s}</a></span>"));

    private static Downloader NewDownloader(Func<string, string?> page) =>
        new(new Handler(page), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));

    [Test]
    public async Task ACollectionIsReadPageByPageUntilNothingIsNew()
    {
        using var downloader = NewDownloader(path => path switch
        {
            "/content/some-sounds" => Collection("one", "two", "some-sounds"),
            "/content/some-sounds?page=1" => Collection("two", "three"),
            "/content/some-sounds?page=2" => Collection("three"),
            _ => null,
        });
        var packs = await new OpenGameArtAdapter(Start).ListPacks(downloader, default);
        Assert.That(packs.Select(p => p.Name), Is.EqualTo(new[] { "one", "two", "three" }));
        Assert.That(packs.Select(p => p.Unread), Is.All.True);
    }

    [Test]
    public async Task AnEntryGivesItsLicenceCreditTagsAndFiles()
    {
        using var downloader = NewDownloader(_ => Entry("CC-BY-SA 3.0", "CC-BY 3.0", "CC-BY 4.0", "GPL 3.0"));
        var adapter = new OpenGameArtAdapter(Start);
        var listed = (await adapter.ListPacks(downloader, default)).Single();
        var pack = await adapter.ReadPack(listed, downloader, default);
        Assert.That((pack.Name, pack.Title, pack.LicenceId, pack.Unread), Is.EqualTo(("some-sounds", "Big & Loud Boom", "cc-by-4.0", false)));
        Assert.That(pack.AttributionLine, Is.EqualTo($"Big & Loud Boom by Someone - Credit Someone - {Start}"));
        Assert.That(pack.Tags, Is.EqualTo(new[] { "boom", "SFX" }));
        var files = await adapter.GetFiles(pack, downloader, default);
        Assert.That(files.Select(f => f.Name), Is.EqualTo(new[] { "big boom_0.zip" }));
    }

    [TestCase("cc0-1.0", "CC-BY 4.0", "CC0")]
    [TestCase("cc-by-sa", "CC-BY-SA 3.0")]
    [TestCase("gpl", "GPL 3.0", "GPL 2.0")]
    public async Task TheLicenceTakenIsTheFreestUsableOne(string expected, params string[] offered)
    {
        using var downloader = NewDownloader(_ => Entry(offered));
        var adapter = new OpenGameArtAdapter(Start);
        var pack = await adapter.ReadPack((await adapter.ListPacks(downloader, default)).Single(), downloader, default);
        Assert.That(pack.LicenceId, Is.EqualTo(expected));
    }

    [Test]
    public async Task AnUnknownLayoutStopsTheRunAfterAFewPages()
    {
        using var downloader = NewDownloader(path => path == "/content/some-sounds" ? Collection("a", "b", "c", "d", "e", "f") : "<html>new layout</html>");
        var adapter = new OpenGameArtAdapter(Start);
        var packs = await adapter.ListPacks(downloader, default);
        foreach (var pack in packs.Take(4)) Assert.ThrowsAsync<FetchException>(() => adapter.ReadPack(pack, downloader, default));
        Assert.ThrowsAsync<FetchStoppedException>(() => adapter.ReadPack(packs[4], downloader, default));
    }

    [Test]
    public void AnAddressElsewhereIsRefused()
    {
        using var downloader = NewDownloader(_ => "");
        Assert.ThrowsAsync<ArgumentException>(() => new OpenGameArtAdapter("https://elsewhere.test/content/a").ListPacks(downloader, default));
    }

    private sealed class Handler(Func<string, string?> page) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            var text = path == "/robots.txt" ? null : page(path);
            return Task.FromResult(text is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage { Content = new StringContent(text) });
        }
    }
}
