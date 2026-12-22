using SixLabors.ImageSharp;

namespace MindAttic.AssetForge.Library.Probes;

/// <summary>Reads an image's size from its header, without decoding its pixels (AF-T42).</summary>
public static class ImageProbe
{
    /// <summary>Width and height, or null when ImageSharp cannot read the format.</summary>
    public static (int Width, int Height)? Probe(string path)
    {
        try
        {
            return Image.Identify(path) is { } info ? (info.Width, info.Height) : null;
        }
        catch (Exception)
        {
            // Library files are downloads: whatever a damaged one makes the decoder throw, its size is just unknown.
            return null;
        }
    }
}
