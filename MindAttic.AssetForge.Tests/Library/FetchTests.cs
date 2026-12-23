using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Fetch;

namespace MindAttic.AssetForge.Tests.Library;

public class FetchTests
{
    private static readonly Uri Zip = new("https://example.test/pack.zip");

    private string _root = "";
    private readonly List<TimeSpan> _waits = [];
    private readonly List<string> _indexed = [];

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "assetforge-fetch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _waits.Clear();
        _indexed.Clear();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    private Downloader NewDownloader(FakeHandler handler, FreeSpaceGuard? guard = null, IReadOnlyCollection<string>? permittedHosts = null) =>
        new(handler, new HostThrottle(TimeSpan.Zero, delay: (wait, _) =>
        {
            _waits.Add(wait);
            return Task.CompletedTask;
        }), guard ?? Roomy(), permittedHosts: permittedHosts);

    private static FreeSpaceGuard Roomy(long? budget = null) => new(() => long.MaxValue, budget);

    [Test]
    public async Task Download_ResumesAHalfPart()
    {
        var target = Path.Combine(_root, "file.bin");
        File.WriteAllText(target + ".part", "hello ");
        File.WriteAllText(target + ".part.tag", "\"v1\"");
        string? range = null, ifRange = null;
        var handler = new FakeHandler(request =>
        {
            range = request.Headers.Range?.ToString();
            ifRange = request.Headers.IfRange?.ToString();
            var response = Text("world", HttpStatusCode.PartialContent);
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(6, 10, 11);
            response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            return response;
        });
        using var downloader = NewDownloader(handler);
        var done = await downloader.Download(Zip, target);

        Assert.That((range, ifRange), Is.EqualTo(("bytes=6-", "\"v1\"")));
        Assert.That(File.ReadAllText(target), Is.EqualTo("hello world"));
        Assert.That(done, Is.EqualTo(new Downloaded("\"v1\"", 11)));
        Assert.That(Directory.GetFiles(_root), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Download_StartsOverWhenTheFileChanged()
    {
        var target = Path.Combine(_root, "file.bin");
        File.WriteAllText(target + ".part", "old half");
        File.WriteAllText(target + ".part.tag", "\"v1\"");
        using var downloader = NewDownloader(new FakeHandler(_ => Text("new")));
        await downloader.Download(Zip, target);
        Assert.That(File.ReadAllText(target), Is.EqualTo("new"));
    }

    [Test]
    public async Task GetText_WaitsAsLongAsRetryAfterSays()
    {
        var asked = 0;
        using var downloader = NewDownloader(new FakeHandler(_ =>
        {
            if (++asked > 1) return Text("ok");
            var busy = Text("", HttpStatusCode.TooManyRequests);
            busy.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return busy;
        }));
        Assert.That(await downloader.GetText(Zip), Is.EqualTo("ok"));
        Assert.That(_waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(7) }));
    }

    [Test]
    public void Robots_DisallowStops()
    {
        var handler = new FakeHandler(_ => Text("page"), robots: "User-agent: *\nDisallow: /");
        using var downloader = NewDownloader(handler);
        Assert.ThrowsAsync<FetchStoppedException>(() => downloader.GetText(Zip));
        Assert.That(handler.Requests, Is.EqualTo(new[] { "/robots.txt" }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Robots_ThatCannotBeServed_StopsUnlessTheHostIsPermitted(bool permitted)
    {
        var handler = new FakeHandler(_ => Text("page"), robots: "error code: 521", robotsStatus: (HttpStatusCode)521);
        using var downloader = NewDownloader(handler, permittedHosts: permitted ? ["example.test"] : null);
        if (permitted) Assert.That(await downloader.GetText(new Uri("https://example.test/a")), Is.EqualTo("page"));
        else Assert.ThrowsAsync<FetchStoppedException>(() => downloader.GetText(new Uri("https://example.test/a")));
        Assert.That(handler.Requests.Contains("/a"), Is.EqualTo(permitted));
    }

    [Test]
    public void Robots_ThatForbids_IsObeyedOnAPermittedHost()
    {
        var handler = new FakeHandler(_ => Text("page"), robots: "User-agent: *\nDisallow: /");
        using var downloader = NewDownloader(handler, permittedHosts: ["example.test"]);
        Assert.ThrowsAsync<FetchStoppedException>(() => downloader.GetText(new Uri("https://example.test/a")));
    }

    [TestCase("/private/x", false)]
    [TestCase("/private/open/x", true)]
    [TestCase("/a.zip", false)]
    [TestCase("/a.zip?x=1", true)]
    [TestCase("/else", true)]
    public void Robots_LongestRuleWins(string path, bool allowed)
    {
        var robots = RobotsTxt.Parse("User-agent: other\nDisallow: /\n\nUser-agent: *\nCrawl-delay: 5\nDisallow: /private\nAllow: /private/open\nDisallow: /*.zip$", "me");
        Assert.That(robots.Allows(path), Is.EqualTo(allowed));
        Assert.That(robots.CrawlDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    [TestCase("../evil.txt")]
    [TestCase("a/../../evil.txt")]
    [TestCase("C:/evil.txt")]
    [TestCase("a/nul.txt")]
    public void Extract_RefusesAnUnsafeEntry(string name)
    {
        var archive = Path.Combine(_root, "bad.zip");
        File.WriteAllBytes(archive, ZipOf(("good.txt", "good"), (name, "evil")));
        Assert.Throws<FetchException>(() => SafeExtractor.Extract(archive, Path.Combine(_root, "out"), Roomy()));
        Assert.That(Directory.GetFiles(_root, "*.txt", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void Guard_StopsAtTheBudgetAndTheMargin()
    {
        Assert.Throws<FetchStoppedException>(() => Roomy(budget: 10).CheckDownload(11));
        Assert.Throws<FetchStoppedException>(() => new FreeSpaceGuard(() => 100, margin: 50).CheckSpace(51));
        Assert.DoesNotThrow(() => new FreeSpaceGuard(() => 100, margin: 50).CheckSpace(50));
    }

    [Test]
    public async Task Run_FetchesOnceAndRecordsTheLicence()
    {
        using var db = LibraryDb.Open(new LibraryOptions { Root = _root });
        var handler = new FakeHandler(_ => new HttpResponseMessage { Content = new ByteArrayContent(ZipOf(("sounds/a.txt", "a"))) });
        var adapter = new FakeAdapter(
            new FetchPack { Name = "good", LicenceId = "cc-by-4.0", AttributionLine = "By Someone" },
            new FetchPack { Name = "no-credit", LicenceId = "cc-by-4.0" },
            new FetchPack { Name = "non-commercial", LicenceId = "cc-by-nc" });

        var dry = await Run(db, handler, adapter, dryRun: true);
        Assert.That(dry.Packs.Select(p => p.Status), Is.EqualTo(new[] { FetchStatus.Available, FetchStatus.Refused, FetchStatus.Refused }));
        Assert.That(db.GetPacks(), Is.Empty);

        var first = await Run(db, handler, adapter);
        Assert.That(first.Packs[0].Status, Is.EqualTo(FetchStatus.Fetched));
        Assert.That(File.ReadAllText(Path.Combine(_root, "Fake", "good", "sounds", "a.txt")), Is.EqualTo("a"));
        Assert.That(Directory.Exists(Path.Combine(_root, "Fake", ".fetch", "good")), Is.False);
        var pack = db.GetPack("Fake/good")!;
        Assert.That((pack.LicenceId, pack.AttributionLine, pack.FetchedAt is null), Is.EqualTo(("cc-by-4.0", "By Someone", false)));
        Assert.That(_indexed, Is.EqualTo(new[] { Path.Combine("Fake", "good") }));

        var requests = handler.Requests.Count;
        var second = await Run(db, handler, adapter);
        Assert.That(second.Packs[0].Status, Is.EqualTo(FetchStatus.AlreadyFetched));
        Assert.That(handler.Requests, Has.Count.EqualTo(requests));
    }

    [Test]
    public async Task Run_LeavesAFolderItDidNotMakeAlone()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Fake", "mine"));
        using var db = LibraryDb.Open(new LibraryOptions { Root = _root });
        var report = await Run(db, new FakeHandler(_ => Text("")), new FakeAdapter(new FetchPack { Name = "mine" }, new FetchPack { Name = "../out" }));
        Assert.That(report.Packs.Select(p => p.Status), Is.All.EqualTo(FetchStatus.Failed));
        Assert.That(report.Packs, Has.Count.EqualTo(2));
    }

    private async Task<FetchReport> Run(LibraryDb db, FakeHandler handler, IFetchAdapter adapter, bool dryRun = false)
    {
        var guard = Roomy();
        using var downloader = NewDownloader(handler, guard);
        return await new FetchRunner(db, downloader, guard, _indexed.Add).Run(adapter, dryRun: dryRun);
    }

    private static HttpResponseMessage Text(string text, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(text) };

    private static byte[] ZipOf(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            foreach (var (name, text) in entries)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        return stream.ToArray();
    }

    private sealed class FakeAdapter(params FetchPack[] packs) : IFetchAdapter
    {
        public SourceRecord Source { get; } = new() { Id = "Fake", Name = "Fake", LicenceId = "cc0-1.0" };

        public Task<IReadOnlyList<FetchPack>> ListPacks(Downloader downloader, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<FetchPack>>(packs);

        public Task<IReadOnlyList<FetchFile>> GetFiles(FetchPack pack, Downloader downloader, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<FetchFile>>([new FetchFile { Name = "pack.zip", Url = Zip }]);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer, string? robots = null,
        HttpStatusCode robotsStatus = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(request.RequestUri.AbsolutePath != "/robots.txt" ? answer(request)
                : robots is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : Text(robots, robotsStatus));
        }
    }
}
