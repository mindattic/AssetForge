using MindAttic.AssetForge.Library.Fetch;
using MindAttic.AssetForge.Library.Fetch.Adapters;

namespace MindAttic.AssetForge.Tests.Library;

public class UnityAssetStoreAdapterTests
{
    [Test]
    public async Task ListPacks_NamesPublisherAndPackage()
    {
        var cache = Directory.CreateTempSubdirectory("assetforge-unity-").FullName;
        try
        {
            var path = Path.Combine(cache, "Vefects", "VFX", "Ultra Bundle.unitypackage");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "package");
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc));
            File.WriteAllText(Path.Combine(cache, "Vefects", "VFX", "other.zip"), "zip");
            using var downloader = new Downloader(new SocketsHttpHandler(), new HostThrottle(TimeSpan.Zero), new FreeSpaceGuard(() => long.MaxValue));
            var pack = (await new UnityAssetStoreAdapter(cache).ListPacks(downloader, default)).Single();
            Assert.That((pack.Name, pack.Title, pack.Version, pack.Bytes), Is.EqualTo(("Vefects - Ultra Bundle", "Ultra Bundle", "2026-03-04", (long?)7)));
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }
}
