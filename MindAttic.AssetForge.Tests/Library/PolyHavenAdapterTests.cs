using System.Net;
using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Tests.Library;

public class PolyHavenAdapterTests
{
    // Cut down from real answers.
    private static readonly Dictionary<string, string> Answers = new()
    {
        ["/assets?t=textures"] = """{ "asphalt_01": { "name": "Asphalt 01", "categories": ["road"], "tags": ["Road", "cracked"] } }""",
        ["/assets?t=hdris"] = """{ "dawn": { "name": "Dawn", "tags": [] } }""",
        ["/assets?t=models"] = """{ "chair": { "name": "Chair", "categories": ["seating"], "tags": ["wood"] } }""",
        ["/files/asphalt_01"] = """
            { "Diffuse": { "2k": { "jpg": { "url": "https://dl.test/a_diff_2k.jpg" }, "png": { "url": "https://dl.test/a_diff_2k.png" } } },
              "nor_dx": { "2k": { "jpg": { "url": "https://dl.test/a_nor_dx_2k.jpg" } } },
              "AO": { "1k": { "jpg": { "url": "https://dl.test/a_ao_1k.jpg" } } } }
            """,
        ["/files/dawn"] = """{ "hdri": { "2k": { "hdr": { "url": "https://dl.test/dawn_2k.hdr" }, "exr": { "url": "https://dl.test/dawn_2k.exr" } } } }""",
        ["/files/chair"] = """
            { "gltf": { "2k": { "gltf": { "url": "https://dl.test/chair_2k.gltf", "include": {
              "textures/chair_diff_2k.jpg": { "url": "https://dl.test/chair_diff_2k.jpg" }, "chair.bin": { "url": "https://dl.test/chair.bin" } } } } } }
            """,
    };

    [Test]
    public async Task ItTakesTheTwoKFilesOfEachType()
    {
        using var downloader = new Downloader(new Handler(), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));
        var adapter = new PolyHavenAdapter();
        var packs = await adapter.ListPacks(downloader, default);
        Assert.That(packs.Select(p => p.Name), Is.EqualTo(new[] { "asphalt_01", "dawn", "chair" }));
        Assert.That(packs[0].Tags, Is.EqualTo(new[] { "road", "cracked" }));

        var files = new List<string>();
        foreach (var pack in packs)
            files.AddRange((await adapter.GetFiles(pack, downloader, default)).Select(f => $"{f.Folder}|{f.Name}"));
        Assert.That(files, Is.EqualTo(new[] { "|a_diff_2k.jpg", "|dawn_2k.hdr", "|chair_2k.gltf", "textures|chair_diff_2k.jpg", "|chair.bin" }));
    }

    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Answers.TryGetValue(request.RequestUri!.PathAndQuery, out var text)
                ? new HttpResponseMessage { Content = new StringContent(text) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
