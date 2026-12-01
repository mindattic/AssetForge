using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MindAttic.AssetForge.Background;

/// <summary>Options for <see cref="ToleranceCleaner"/>.</summary>
public sealed record ToleranceCleanOptions
{
    /// <summary>Distance (max RGB channel difference, 0-255) a pixel may be from the background colour and
    /// still count as background. Null calculates it from the image (the valley after the background's
    /// peak in the distance histogram).</summary>
    public int? Tolerance { get; init; }

    /// <summary>Width, in distance units past the tolerance, of the soft edge band. Null uses
    /// max(6, tolerance / 2).</summary>
    public int? Feather { get; init; }

    /// <summary>An enclosed pocket of near-pure background (within half the tolerance) is erased when it
    /// is at least this percent of the image; 0 never erases enclosed pockets.</summary>
    public double HoleAreaPercent { get; init; } = 0.005;
}

/// <summary>What <see cref="ToleranceCleaner.Cut"/> measured and did.</summary>
public sealed record ToleranceCleanResult(
    Image<Rgba32> Image,
    Rgba32 Background,
    int Tolerance,
    int Feather,
    int EnclosedPockets,
    double ErasedFraction);

/// <summary>
/// Edge-connected flood-fill background removal with a calculated tolerance: the C# port of
/// GridGame.Studio's <c>tools/remove_bg.py</c> (GG-T327), so projects call AssetForge instead of keeping
/// that copy (AF-T26). Only background-coloured pixels connected to the image border go, so white details
/// inside the figure stay; the cut edge is feathered and the background colour pulled back out of it
/// (defringe). The image is not trimmed or moved: <see cref="Crop.PortraitFramer"/> frames it.
/// </summary>
public static class ToleranceCleaner
{
    private const int LooseDistance = 120;

    public static ToleranceCleanResult Cut(Image<Rgba32> source, ToleranceCleanOptions options)
    {
        var w = source.Width;
        var h = source.Height;
        var n = w * h;
        var px = new Rgba32[n];
        source.CopyPixelDataTo(px);

        var bg = BorderMedian(px, w, h);
        var dist = new int[n];
        for (var i = 0; i < n; i++)
        {
            var p = px[i];
            // remove_bg.py: rgb (int16) - bg.astype(int16), i.e. the median truncated toward zero.
            int dr = Math.Abs(p.R - (int)bg.R), dg = Math.Abs(p.G - (int)bg.G), db = Math.Abs(p.B - (int)bg.B);
            dist[i] = Math.Max(dr, Math.Max(dg, db));
        }

        int tol;
        if (options.Tolerance is { } fixedTol) tol = fixedTol;
        else
        {
            var loose = new bool[n];
            for (var i = 0; i < n; i++) loose[i] = dist[i] <= LooseDistance;
            tol = AutoTolerance(dist, EdgeConnected(loose, w, h));
        }
        var soft = options.Feather ?? Math.Max(6, tol / 2);

        var within = new bool[n];
        for (var i = 0; i < n; i++) within[i] = dist[i] <= tol;
        var bgMask = EdgeConnected(within, w, h);

        var holes = 0;
        if (options.HoleAreaPercent > 0)
        {
            var tightLimit = Math.Max(4, tol / 2);
            var tight = new bool[n];
            for (var i = 0; i < n; i++) tight[i] = dist[i] <= tightLimit && !bgMask[i];
            var minSize = options.HoleAreaPercent / 100.0 * n;
            var pocket = new bool[n];
            foreach (var component in Components(tight, w, h))
            {
                if (component.Count < minSize) continue;
                holes++;
                foreach (var i in component) pocket[i] = true;
            }
            if (holes > 0)
            {
                pocket = Dilate(pocket, w, h, 2);
                for (var i = 0; i < n; i++) if (pocket[i] && within[i]) bgMask[i] = true;
            }
        }

        var near = Dilate(bgMask, w, h, 2);
        var erased = 0;
        var result = new Rgba32[n];
        for (var i = 0; i < n; i++)
        {
            var p = px[i];
            float alpha;
            if (bgMask[i]) { alpha = 0f; erased++; }
            else if (near[i]) alpha = Math.Min(1f, Math.Clamp((dist[i] - tol) / (float)soft, 0f, 1f));
            else alpha = 1f;
            alpha *= p.A / 255f;

            float r = p.R, g = p.G, b = p.B;
            if (alpha > 0f && alpha < 1f)
            {
                var keep = 1f - alpha;
                r = Math.Clamp((r - keep * bg.Rf) / alpha, 0f, 255f);
                g = Math.Clamp((g - keep * bg.Gf) / alpha, 0f, 255f);
                b = Math.Clamp((b - keep * bg.Bf) / alpha, 0f, 255f);
            }
            result[i] = new Rgba32(Byte(r), Byte(g), Byte(b), Byte(alpha * 255f));
        }

        var image = Image.LoadPixelData<Rgba32>(result, w, h);
        var bgOut = new Rgba32(Byte(bg.Rf), Byte(bg.Gf), Byte(bg.Bf), 255);
        return new ToleranceCleanResult(image, bgOut, tol, soft, holes, erased / (double)n);
    }

    private static byte Byte(float v) => (byte)Math.Clamp(Math.Round(v, MidpointRounding.ToEven), 0, 255);

    private readonly record struct Median(float Rf, float Gf, float Bf)
    {
        public int R => (int)Rf;
        public int G => (int)Gf;
        public int B => (int)Bf;
    }

    /// <summary>Per-channel median of the border pixels: top row, bottom row, left column, right column
    /// (corners counted twice), as <c>np.median</c> over that concatenation.</summary>
    private static Median BorderMedian(Rgba32[] px, int w, int h)
    {
        var border = new List<Rgba32>(2 * w + 2 * h);
        for (var x = 0; x < w; x++) border.Add(px[x]);
        for (var x = 0; x < w; x++) border.Add(px[(h - 1) * w + x]);
        for (var y = 0; y < h; y++) border.Add(px[y * w]);
        for (var y = 0; y < h; y++) border.Add(px[y * w + w - 1]);

        float Channel(Func<Rgba32, byte> pick)
        {
            var values = border.Select(pick).Select(v => (int)v).OrderBy(v => v).ToArray();
            var mid = values.Length / 2;
            return values.Length % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2f;
        }
        return new Median(Channel(p => p.R), Channel(p => p.G), Channel(p => p.B));
    }

    /// <summary>The valley after the background's peak in the (5-wide box smoothed) distance histogram of
    /// the edge-connected candidates, plus 4, clipped to 10..90.</summary>
    private static int AutoTolerance(int[] dist, bool[] edgeMask)
    {
        var raw = new double[256];
        for (var i = 0; i < dist.Length; i++) if (edgeMask[i]) raw[dist[i]]++;
        var hist = new double[256];
        for (var i = 0; i < 256; i++)
        {
            double s = 0;
            for (var k = i - 2; k <= i + 2; k++) if (k is >= 0 and < 256) s += raw[k] / 5.0;
            hist[i] = s;
        }
        var peak = 0;
        for (var i = 1; i < 64; i++) if (hist[i] > hist[peak]) peak = i;
        var floor = hist[peak] * 0.01;
        var t = peak;
        while (t < 120 && hist[t] > floor && !(hist[t] < hist[t + 1] && hist[t] < hist[peak] * 0.1)) t++;
        return Math.Clamp(t + 4, 10, 90);
    }

    /// <summary>The pixels of <paramref name="mask"/> in a 4-connected component that touches the image
    /// border.</summary>
    private static bool[] EdgeConnected(bool[] mask, int w, int h)
    {
        var result = new bool[mask.Length];
        var queue = new Queue<int>();
        void Seed(int i)
        {
            if (!mask[i] || result[i]) return;
            result[i] = true;
            queue.Enqueue(i);
        }
        for (var x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
        for (var y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            int x = i % w, y = i / w;
            if (x > 0) Seed(i - 1);
            if (x < w - 1) Seed(i + 1);
            if (y > 0) Seed(i - w);
            if (y < h - 1) Seed(i + w);
        }
        return result;
    }

    /// <summary>The 4-connected components of <paramref name="mask"/>.</summary>
    private static IEnumerable<List<int>> Components(bool[] mask, int w, int h)
    {
        var seen = new bool[mask.Length];
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var component = new List<int>();
            var queue = new Queue<int>();
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                component.Add(i);
                int x = i % w, y = i / w;
                foreach (var j in new[] { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 })
                {
                    if (j < 0 || !mask[j] || seen[j]) continue;
                    seen[j] = true;
                    queue.Enqueue(j);
                }
            }
            yield return component;
        }
    }

    /// <summary>Binary dilation with the 4-neighbour cross, <paramref name="iterations"/> times
    /// (<c>ndimage.binary_dilation</c>'s default structure).</summary>
    private static bool[] Dilate(bool[] mask, int w, int h, int iterations)
    {
        var current = mask;
        for (var it = 0; it < iterations; it++)
        {
            var next = (bool[])current.Clone();
            for (var i = 0; i < current.Length; i++)
            {
                if (current[i]) continue;
                int x = i % w, y = i / w;
                if ((x > 0 && current[i - 1]) || (x < w - 1 && current[i + 1]) ||
                    (y > 0 && current[i - w]) || (y < h - 1 && current[i + w]))
                    next[i] = true;
            }
            current = next;
        }
        return current;
    }
}
