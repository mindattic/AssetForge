using System.Text;
using MindAttic.AssetForge.Library;
using MindAttic.AssetForge.Library.Probes;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MindAttic.AssetForge.Tests.Library;

public class ProbeTests
{
    private string _folder = "";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "assetforge-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [TestCase("Audio/SFX/sword.wav", null, AssetKind.Sfx)]
    [TestCase("Music/town.ogg", 20.0, AssetKind.Music)]
    [TestCase("Ambience/forest.wav", 300.0, AssetKind.Sfx)]
    [TestCase("misc/track.mp3", 180.0, AssetKind.Music)]
    [TestCase("Sonniss/2026-1of5/Birds/song.wav", 180.0, AssetKind.Sfx)]
    [TestCase("misc/hit.mp3", 0.4, AssetKind.Sfx)]
    [TestCase("Icons/potion.png", null, AssetKind.Icon)]
    [TestCase("Particles/smoke_01.png", null, AssetKind.VfxTexture)]
    [TestCase("Sprites/hero.png", null, AssetKind.Sprite)]
    [TestCase("Textures/brick_albedo.jpg", null, AssetKind.Texture)]
    [TestCase("Models/tree.fbx", null, AssetKind.Mesh)]
    [TestCase("Kenney Future.ttf", null, AssetKind.Font)]
    [TestCase("Fire.shadergraph", null, AssetKind.Shader)]
    [TestCase("Walk.anim", null, AssetKind.Anim)]
    [TestCase("Brick.mat", null, AssetKind.Material)]
    [TestCase("Fire.prefab", null, AssetKind.Other)]
    [TestCase("License", null, AssetKind.Other)]
    public void Kind_ComesFromExtensionWordsAndLength(string path, double? seconds, AssetKind expected) =>
        Assert.That(KindClassifier.Classify(path, seconds), Is.EqualTo(expected));

    [Test]
    public void Wav_ReadsFormatAndDataChunks()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            w.Write("RIFF"u8); w.Write(0); w.Write("WAVE"u8);
            w.Write("LIST"u8); w.Write(3); w.Write(new byte[4]); // odd-sized chunk, padded
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
            w.Write(44100); w.Write(44100 * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data"u8); w.Write(44100 * 2); w.Write(new byte[44100 * 2]);
        }
        Assert.That(AudioProbe.Probe(stream), Is.EqualTo(new AudioInfo(0.5, 2, 44100)));
    }

    [Test]
    public void Aiff_ReadsTheExtendedFloatRate()
    {
        byte[] file =
        [
            .. "FORM"u8, 0, 0, 0, 30, .. "AIFF"u8, .. "COMM"u8, 0, 0, 0, 18,
            0, 1, 0, 0, 0xAC, 0x44, 0, 16, 0x40, 0x0E, 0xAC, 0x44, 0, 0, 0, 0, 0, 0,
        ];
        Assert.That(AudioProbe.Probe(new MemoryStream(file)), Is.EqualTo(new AudioInfo(1, 1, 44100)));
    }

    [Test]
    public void Flac_ReadsStreamInfo()
    {
        var file = new byte[42];
        "fLaC"u8.CopyTo(file);
        file[7] = 34;
        var packed = (48000UL << 44) | (1UL << 41) | (15UL << 36) | 96000UL;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(18), packed);
        Assert.That(AudioProbe.Probe(new MemoryStream(file)), Is.EqualTo(new AudioInfo(2, 2, 48000)));
    }

    [Test]
    public void Ogg_ReadsTheLastGranule()
    {
        static byte[] Page(long granule, byte[] packet) =>
            [.. "OggS"u8, 0, 0, .. BitConverter.GetBytes(granule), .. new byte[12], 1, (byte)packet.Length, .. packet];
        byte[] id = [1, .. "vorbis"u8, 0, 0, 0, 0, 1, .. BitConverter.GetBytes(22050), .. new byte[14]];
        byte[] file = [.. Page(0, id), .. Page(33075, new byte[20])];
        Assert.That(AudioProbe.Probe(new MemoryStream(file)), Is.EqualTo(new AudioInfo(1.5, 1, 22050)));
    }

    [Test]
    public void Mp3_EstimatesFromBitrateAndSkipsId3()
    {
        // 128 kbps, 44.1 kHz, stereo: 417-byte frames.
        var frame = new byte[417];
        new byte[] { 0xFF, 0xFB, 0x90, 0x00 }.CopyTo(frame, 0);
        byte[] file = [.. "ID3"u8, 4, 0, 0, 0, 0, 0, 5, .. new byte[5], .. Enumerable.Repeat(frame, 100).SelectMany(f => f)];
        Assert.That(AudioProbe.Probe(new MemoryStream(file)), Is.EqualTo(new AudioInfo(2.606, 2, 44100)));
    }

    [Test]
    public void DamagedFiles_GiveNothingAndDoNotThrow()
    {
        var path = Path.Combine(_folder, "junk.bin");
        File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
        Assert.That(AudioProbe.Probe(path), Is.Null);
        Assert.That(ImageProbe.Probe(path), Is.Null);
        Assert.That(MeshProbe.Probe(path), Is.Null);
    }

    [Test]
    public void Fill_MeasuresImagesAndMeshes()
    {
        var png = Path.Combine(_folder, "hero.png");
        using (var image = new Image<Rgba32>(12, 7)) image.SaveAsPng(png);
        var filled = FileProbe.Fill(new FileRecord { PackId = "p", RelPath = "Sprites/hero.png" }, png);
        Assert.That((filled.Kind, filled.Format, filled.Width, filled.Height), Is.EqualTo((AssetKind.Sprite, "png", 12, 7)));

        var obj = Path.Combine(_folder, "cube.obj");
        File.WriteAllText(obj, """
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            v 0 0 1
            v 1 0 1
            v 1 1 1
            v 0 1 1
            f 4 3 2 1
            f 5 6 7 8
            f 1 2 6 5
            f 2 3 7 6
            f 3 4 8 7
            f 4 1 5 8
            """);
        Assert.That(FileProbe.Fill(new FileRecord { PackId = "p", RelPath = "cube.obj" }, obj).TriCount, Is.EqualTo(12));
    }
}
