using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Tests.Library;

public class UnityPackageProbeTests
{
    private const string Particle = "%YAML 1.1\n--- !u!1 &1\nGameObject:\n--- !u!198 &2\nParticleSystem:\n--- !u!199 &3\nParticleSystemRenderer:\n";
    private const string Plain = "%YAML 1.1\n--- !u!1 &1\nGameObject:\n";

    private string _folder = "";
    private string _package = "";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "assetforge-unity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _package = Path.Combine(_folder, "fx.unitypackage");
        using var file = File.Create(_package);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        using var tar = new TarWriter(gzip, TarEntryFormat.Ustar);
        Add(tar, "a1", "Assets/Fx/Fire.prefab", Particle);
        Add(tar, "a2", "Assets/Props/Crate.prefab\n00", Plain);
        Add(tar, "a3", "Assets/Textures/brick.png", "png");
        Add(tar, "a4", "../evil.txt", "evil");
        Add(tar, "a5", "Assets/Fx", null);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private static void Add(TarWriter tar, string guid, string pathname, string? content)
    {
        // The asset comes before its path name, as Unity writes it.
        if (content is not null) Write(tar, $"{guid}/asset", content);
        Write(tar, $"{guid}/pathname", pathname);
    }

    private static void Write(TarWriter tar, string name, string content) =>
        tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, name)
        {
            DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)),
        });

    [Test]
    public void Probe_ListsAssetsAndFlagsParticlePrefabs()
    {
        var contents = UnityPackageProbe.Probe(_package)!;
        Assert.That(contents.Entries, Is.EqualTo(new[]
        {
            new UnityPackageEntry("Assets/Fx/Fire.prefab", Particle.Length, AssetKind.VfxPrefab, true),
            new UnityPackageEntry("Assets/Props/Crate.prefab", Plain.Length, AssetKind.Other, false),
            new UnityPackageEntry("Assets/Textures/brick.png", 3, AssetKind.Texture, null),
        }));
        Assert.That(contents.RejectedPaths, Is.EqualTo(new[] { "../evil.txt" }));
    }

    [Test]
    public void Probe_NotAPackageIsNull()
    {
        var path = Path.Combine(_folder, "junk.unitypackage");
        File.WriteAllText(path, "not a gzip file");
        Assert.That(UnityPackageProbe.Probe(path), Is.Null);
    }

    [Test]
    public void Extract_WritesSafePathsOnly()
    {
        var destination = Path.Combine(_folder, "out");
        var written = UnityPackageProbe.Extract(_package, destination);
        Assert.That(written, Has.Count.EqualTo(3));
        Assert.That(File.ReadAllText(Path.Combine(destination, "Assets", "Fx", "Fire.prefab")), Is.EqualTo(Particle));
        Assert.That(File.Exists(Path.Combine(_folder, "evil.txt")), Is.False);
        Assert.Throws<IOException>(() => UnityPackageProbe.Extract(_package, destination));
    }

    [Test]
    public void Extract_StopsAtTheByteLimit() =>
        Assert.Throws<InvalidDataException>(() => UnityPackageProbe.Extract(_package, Path.Combine(_folder, "out"), maxBytes: 10));

    [TestCase("Assets/a.png", true)]
    [TestCase("../a.png", false)]
    [TestCase("Assets/../../a.png", false)]
    [TestCase("/etc/a", false)]
    [TestCase("C:/a.png", false)]
    [TestCase(@"Assets\..\a.png", false)]
    [TestCase("", false)]
    public void IsSafe_RefusesPathsThatLeaveTheFolder(string path, bool expected) =>
        Assert.That(UnityPackageProbe.IsSafe(path), Is.EqualTo(expected));

    [Test]
    public void Prefab_BinaryIsUnknown()
    {
        var info = PrefabProbe.Inspect(new MemoryStream([0, 1, 2, 3, 4, 5, 6, 7]));
        Assert.That(info.HasParticleSystem, Is.Null);
        Assert.That(info.Kind, Is.EqualTo(AssetKind.Other));
    }

    [Test]
    public void Prefab_VfxGraphIsAVisualEffectWithoutAParticleSystem()
    {
        var info = PrefabProbe.Inspect(new MemoryStream(Encoding.UTF8.GetBytes("%YAML 1.1\n--- !u!2083 &5\nVisualEffect:\n")));
        Assert.That(info.Kind, Is.EqualTo(AssetKind.VfxPrefab));
        Assert.That(info.HasParticleSystem, Is.False);
    }
}
