using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace MindAttic.AssetForge.Imaging;

/// <summary>
/// The figure's extent in an image with alpha: the one owner of "where are the non-transparent pixels",
/// shared by background cleanup (which trims to it) and portrait framing (which crops around it).
/// </summary>
internal static class AlphaBounds
{
    /// <summary>The tightest rectangle holding every pixel whose alpha is above zero, or null when the
    /// image is fully transparent.</summary>
    public static Rectangle? Find(Image<Rgba32> image)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    if (row[x].A == 0) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        });
        if (maxX < 0) return null;
        return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>Crops <paramref name="image"/> in place to <see cref="Find"/>'s rectangle (a fully
    /// transparent image is left as it is) and returns it.</summary>
    public static Image<Rgba32> Trim(Image<Rgba32> image)
    {
        var bbox = Find(image);
        if (bbox is null) return image;
        image.Mutate(x => x.Crop(bbox.Value));
        return image;
    }
}
