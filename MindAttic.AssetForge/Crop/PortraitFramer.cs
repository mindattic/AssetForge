using MindAttic.AssetForge.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace MindAttic.AssetForge.Crop;

/// <summary>The figure's box on a framed portrait, as fractions of the canvas (left, top, width, height
/// of the alpha bounds over the canvas width and height): GridGame's classes.json "Figure" block.</summary>
public readonly record struct FigureBox(double X, double Y, double W, double H);

/// <summary>
/// Cuts and centres a portrait into its square frame: the C# port of GridGame.Studio's
/// <c>tools/import_art.py</c> <c>fit_canvas</c>/<c>figure_box</c> (GG-T352: every character portrait is a
/// 1024x1024 transparent canvas), so projects call AssetForge instead of keeping that copy (AF-T26).
/// </summary>
public static class PortraitFramer
{
    public const int DefaultCanvas = 1024;

    /// <summary><paramref name="image"/> on a <paramref name="canvas"/>-square transparent canvas. An
    /// image already that size is kept pixel for pixel. Any other is cut to its figure (the alpha bounds,
    /// so nothing of the figure is lost), scaled down (Lanczos, premultiplied alpha, so no dark fringe)
    /// only if it is still larger than the canvas, and centred.</summary>
    public static Image<Rgba32> FitCanvas(Image<Rgba32> image, int canvas = DefaultCanvas)
    {
        if (image.Width == canvas && image.Height == canvas) return image.Clone();

        var figure = AlphaBounds.Trim(image.Clone());
        var scale = Math.Min(1.0, Math.Min(canvas / (double)figure.Width, canvas / (double)figure.Height));
        if (scale < 1.0)
        {
            var size = new Size(
                Math.Max(1, (int)Math.Round(figure.Width * scale, MidpointRounding.ToEven)),
                Math.Max(1, (int)Math.Round(figure.Height * scale, MidpointRounding.ToEven)));
            figure.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = size,
                Sampler = KnownResamplers.Lanczos3,
                Mode = ResizeMode.Stretch,
                PremultiplyAlpha = true,
            }));
        }

        var framed = new Image<Rgba32>(canvas, canvas, new Rgba32(0, 0, 0, 0));
        var at = new Point((canvas - figure.Width) / 2, (canvas - figure.Height) / 2);
        framed.Mutate(x => x.DrawImage(figure, at, 1f));
        figure.Dispose();
        return framed;
    }

    /// <summary>The figure's box on <paramref name="framed"/> as canvas fractions, or null when it is
    /// fully transparent.</summary>
    public static FigureBox? Figure(Image<Rgba32> framed)
    {
        var bbox = AlphaBounds.Find(framed);
        if (bbox is null) return null;
        var b = bbox.Value;
        return new FigureBox(b.Left / (double)framed.Width, b.Top / (double)framed.Height,
            b.Width / (double)framed.Width, b.Height / (double)framed.Height);
    }
}
