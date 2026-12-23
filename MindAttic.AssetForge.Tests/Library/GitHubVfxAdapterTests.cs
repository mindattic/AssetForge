using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;
using NUnit.Framework;

namespace MindAttic.AssetForge.Tests.Library;

[TestFixture]
public class GitHubVfxAdapterTests
{
    [Test]
    public async Task EveryListedRepositoryIsUsablePinnedAndCredited()
    {
        using var downloader = NewDownloader("MIT");
        var packs = await new GitHubVfxAdapter().ListPacks(downloader, default);
        Assert.That(packs, Is.Not.Empty);
        foreach (var pack in packs)
        {
            Assert.That(LicencePolicy.IsUsable(LicencePolicy.Known[pack.LicenceId!]), pack.Name);
            Assert.That(pack.Version, Does.Match("^[0-9a-f]{40}$"), pack.Name);
            Assert.That(pack.AttributionLine, Does.Contain(pack.Url), pack.Name);
        }
    }

    [Test]
    public async Task ThePinnedCommitIsDownloadedWhenTheLicenceStillMatches()
    {
        using var downloader = NewDownloader("MIT");
        var adapter = new GitHubVfxAdapter();
        var pack = (await adapter.ListPacks(downloader, default)).First(p => p.LicenceId == "mit");
        var file = (await adapter.GetFiles(pack, downloader, default)).Single();
        Assert.That(file.Name, Is.EqualTo(pack.Name + ".zip"));
        Assert.That(file.Url!.AbsoluteUri, Does.StartWith("https://api.github.com/repos/").And.EndWith("/zipball/" + pack.Version));
    }

    [Test]
    public async Task AnotherLicenceThanTheListedOneIsNotFetched()
    {
        using var downloader = NewDownloader("GPL-3.0");
        var adapter = new GitHubVfxAdapter();
        var pack = (await adapter.ListPacks(downloader, default))[0];
        Assert.ThrowsAsync<FetchException>(() => adapter.GetFiles(pack, downloader, default));
    }

    private static Downloader NewDownloader(string spdx) =>
        new(new Handler(spdx), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));

    private sealed class Handler(string spdx) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : new HttpResponseMessage { Content = new StringContent($$"""{ "license": { "spdx_id": "{{spdx}}" } }""") });
    }
}
