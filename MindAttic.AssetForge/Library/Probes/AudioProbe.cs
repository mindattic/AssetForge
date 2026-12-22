using System.Buffers.Binary;
using System.Text;

namespace MindAttic.AssetForge.Library.Probes;

/// <summary>What an audio file's header says; a field it does not give is null.</summary>
public sealed record AudioInfo(double? DurationSeconds, int? Channels, int? SampleRate);

/// <summary>
/// Reads length, channels and sample rate from WAV, AIFF, FLAC, Ogg (Vorbis and Opus) and MP3 headers, without decoding
/// and without ffmpeg (AF-T42). The content decides the format, not the extension.
/// </summary>
public static class AudioProbe
{
    private const int HeadBytes = 64 * 1024;

    /// <summary>The file's audio facts, or null when it is not audio this can read.</summary>
    public static AudioInfo? Probe(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Probe(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The same, over a seekable stream.</summary>
    public static AudioInfo? Probe(Stream stream)
    {
        var start = SkipId3(stream);
        var head = ReadAt(stream, start, HeadBytes);
        if (head.Length < 12) return null;
        if (Tag(head, 0) is "RIFF" or "RF64" && Tag(head, 8) == "WAVE") return Wave(stream, start);
        if (Tag(head, 0) == "FORM" && Tag(head, 8) is "AIFF" or "AIFC") return Aiff(stream, start);
        return Tag(head, 0) switch
        {
            "fLaC" => Flac(head),
            "OggS" => Ogg(stream, head),
            _ => Mp3(stream, start, head),
        };
    }

    private static AudioInfo? Wave(Stream stream, long start)
    {
        int? channels = null, rate = null;
        long bytesPerSecond = 0;
        for (var at = start + 12; ;)
        {
            var header = ReadAt(stream, at, 8);
            if (header.Length < 8) break;
            long size = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
            var body = at + 8;
            if (Tag(header, 0) == "fmt ")
            {
                var format = ReadAt(stream, body, 16);
                if (format.Length < 16) break;
                channels = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(2));
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(4));
                bytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(8));
            }
            else if (Tag(header, 0) == "data")
            {
                // A size of 0 or all ones (streamed or RF64), or past the end (truncated), means "the rest of the file".
                var rest = stream.Length - body;
                if (size is 0 or uint.MaxValue || size > rest) size = rest;
                return channels is null ? null : Info(bytesPerSecond > 0 ? (double)size / bytesPerSecond : null, channels, rate);
            }
            at = body + size + (size & 1);
        }
        return channels is null ? null : Info(null, channels, rate);
    }

    private static AudioInfo? Aiff(Stream stream, long start)
    {
        for (var at = start + 12; ;)
        {
            var header = ReadAt(stream, at, 8);
            if (header.Length < 8) return null;
            long size = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
            if (Tag(header, 0) == "COMM")
            {
                var common = ReadAt(stream, at + 8, 18);
                if (common.Length < 18) return null;
                var frames = BinaryPrimitives.ReadUInt32BigEndian(common.AsSpan(2));
                // The rate is an 80-bit extended float: a 15-bit exponent, then a 64-bit mantissa.
                var exponent = (BinaryPrimitives.ReadUInt16BigEndian(common.AsSpan(8)) & 0x7FFF) - 16383 - 63;
                var rate = Math.ScaleB(BinaryPrimitives.ReadUInt64BigEndian(common.AsSpan(10)), exponent);
                if (!(rate is > 0 and < int.MaxValue)) return null;
                return Info(frames / rate, BinaryPrimitives.ReadUInt16BigEndian(common), (int)Math.Round(rate));
            }
            at += 8 + size + (size & 1);
        }
    }

    private static AudioInfo? Flac(byte[] head)
    {
        // STREAMINFO is always the first block: 4 bytes of marker, 4 of block header, then 34 of content.
        if (head.Length < 42 || (head[4] & 0x7F) != 0) return null;
        var packed = BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(18));
        var rate = (int)(packed >> 44);
        var channels = (int)((packed >> 41) & 7) + 1;
        var samples = (long)(packed & 0xF_FFFF_FFFF);
        return rate == 0 ? null : Info(samples == 0 ? null : (double)samples / rate, channels, rate);
    }

    private static AudioInfo? Ogg(Stream stream, byte[] head)
    {
        if (head.Length < 28) return null;
        var packet = 27 + head[26];
        if (head.Length < packet + 19) return null;

        int channels, rate, granuleRate;
        long skip = 0;
        if (head[packet] == 1 && Encoding.ASCII.GetString(head, packet + 1, 6) == "vorbis")
        {
            channels = head[packet + 11];
            rate = granuleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(packet + 12));
        }
        else if (Encoding.ASCII.GetString(head, packet, 8) == "OpusHead")
        {
            channels = head[packet + 9];
            skip = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(packet + 10));
            rate = granuleRate = 48000; // Opus always counts in 48 kHz samples.
        }
        else return null;
        if (rate <= 0) return null;

        // The last page's granule position is the stream's length in samples; -1 marks a page that ends no packet.
        var tail = ReadAt(stream, Math.Max(0, stream.Length - HeadBytes), HeadBytes);
        for (var i = tail.Length - 14; i >= 0; i--)
        {
            if (tail[i] != 'O' || Tag(tail, i) != "OggS") continue;
            var granule = BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(i + 6));
            if (granule > 0) return Info((double)Math.Max(0, granule - skip) / granuleRate, channels, rate);
        }
        return Info(null, channels, rate);
    }

    private static readonly int[] Mpeg1Layer3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] Mpeg2Layer3 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
    private static readonly int[] Mpeg1Rates = [44100, 48000, 32000];

    private readonly record struct Mp3Frame(bool Mpeg1, int Rate, int Kbps, bool Mono, int Length)
    {
        public int Samples => Mpeg1 ? 1152 : 576;
    }

    private static AudioInfo? Mp3(Stream stream, long start, byte[] head)
    {
        for (var i = 0; i + 4 <= head.Length; i++)
        {
            if (ParseFrame(head, i) is not { } frame) continue;
            // Two sync bytes turn up in any data: a real frame is followed by another, or by the end of the file.
            var next = i + frame.Length;
            if (next + 4 <= head.Length ? ParseFrame(head, next) is null : start + next < stream.Length) continue;

            var channels = frame.Mono ? 1 : 2;
            var frames = VbrFrames(head, i, frame);
            if (frames is > 0) return Info((double)frames.Value * frame.Samples / frame.Rate, channels, frame.Rate);

            var audioBytes = stream.Length - start - i;
            var trailer = ReadAt(stream, Math.Max(0, stream.Length - 128), 3);
            if (audioBytes > 128 && Encoding.ASCII.GetString(trailer) == "TAG") audioBytes -= 128;
            return Info(audioBytes * 8.0 / (frame.Kbps * 1000), channels, frame.Rate);
        }
        return null;
    }

    private static Mp3Frame? ParseFrame(byte[] data, int at)
    {
        if (data[at] != 0xFF || (data[at + 1] & 0xE0) != 0xE0) return null;
        var version = (data[at + 1] >> 3) & 3; // 0 = MPEG 2.5, 2 = MPEG 2, 3 = MPEG 1
        var layer = (data[at + 1] >> 1) & 3;   // 1 = layer III
        var bitrate = data[at + 2] >> 4;
        var rateIndex = (data[at + 2] >> 2) & 3;
        if (version == 1 || layer != 1 || bitrate is 0 or 15 || rateIndex == 3) return null;

        var mpeg1 = version == 3;
        var rate = Mpeg1Rates[rateIndex] / (version switch { 3 => 1, 2 => 2, _ => 4 });
        var kbps = (mpeg1 ? Mpeg1Layer3 : Mpeg2Layer3)[bitrate];
        var padding = (data[at + 2] >> 1) & 1;
        return new Mp3Frame(mpeg1, rate, kbps, Mono: data[at + 3] >> 6 == 3, (mpeg1 ? 144 : 72) * kbps * 1000 / rate + padding);
    }

    // A variable-bitrate file's first frame carries the frame count: Xing/Info after the side info, or VBRI.
    private static uint? VbrFrames(byte[] head, int at, Mp3Frame frame)
    {
        var xing = at + 4 + (frame.Mpeg1 ? frame.Mono ? 17 : 32 : frame.Mono ? 9 : 17);
        if (xing + 12 <= head.Length && Tag(head, xing) is "Xing" or "Info" && (head[xing + 7] & 1) != 0)
            return BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(xing + 8));
        var vbri = at + 36;
        return vbri + 18 <= head.Length && Tag(head, vbri) == "VBRI"
            ? BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(vbri + 14))
            : null;
    }

    private static long SkipId3(Stream stream)
    {
        var header = ReadAt(stream, 0, 10);
        if (header.Length < 10 || Encoding.ASCII.GetString(header, 0, 3) != "ID3") return 0;
        return 10 + ((header[6] & 0x7F) << 21 | (header[7] & 0x7F) << 14 | (header[8] & 0x7F) << 7 | (header[9] & 0x7F));
    }

    private static AudioInfo Info(double? seconds, int? channels, int? rate) =>
        new(seconds is { } s ? Math.Round(s, 3) : null, channels, rate);

    private static string Tag(byte[] data, int at) => Encoding.ASCII.GetString(data, at, 4);

    private static byte[] ReadAt(Stream stream, long position, int count)
    {
        if (position < 0 || position >= stream.Length) return [];
        stream.Position = position;
        var buffer = new byte[(int)Math.Min(count, stream.Length - position)];
        var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return read == buffer.Length ? buffer : buffer[..read];
    }
}
