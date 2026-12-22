using System.Text.Json;
using MindAttic.AssetForge.Background;
using MindAttic.AssetForge.Cli;
using MindAttic.AssetForge.Crop;
using MindAttic.AssetForge.Library.Probes;
using MindAttic.AssetForge.Mesh;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

try
{
    switch (args[0])
    {
        case "clean": return RunClean(args[1..]);
        case "crop": return RunCrop(args[1..]);
        case "cut": return RunCut(args[1..]);
        case "mesh": return RunMesh(args[1..]);
        case MeshWorker.Argument: MeshWorker.Serve(Console.In, Console.Out); return 0;
        case "library": return LibraryCommands.Run(LibraryCommands.Parse(args[1..]), Console.Out, Console.Error);
        default:
            PrintUsage();
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"assetforge: {ex.Message}");
    return 1;
}

static void PrintUsage()
{
    Console.Error.WriteLine("""
        usage:
          assetforge clean <input.png> <output.png> [--fuzz 3] [--hole-area 2] [--mode Auto|BorderOnly|Skip] [--border-width 12] [--dilate 2]
          assetforge crop  <input.png> [--kind Face|Figure]
          assetforge cut   <input> <output.png> [--method Tolerance|Unmix] [--canvas 1024] [--tolerance N] [--feather N] [--hole-area 0.005]
            (removes the background, trims to the figure and centres it on a transparent square canvas)
          assetforge mesh normalize <input> <output> [--engine gltf|unity|unreal|godot|<profile.json>] [--pivot Center|Base]
                                    [--yaw 0] [--target-length 1] [--axis LargestDimension|X|Y|Z] [--no-recenter] [--no-scale]
            (--target-length is in the engine's units: metres for gltf, unity and godot, centimetres for unreal)
            (writes binary glTF when <output> ends in .glb, else .gltf; the printed outputPath is the file written)
        """);
    Console.Error.WriteLine(LibraryCommands.Usage);
}

static string? OptionalArg(string[] rest, string flag)
{
    var i = Array.IndexOf(rest, flag);
    return i < 0 || i + 1 >= rest.Length ? null : rest[i + 1];
}

static int RunClean(string[] rest)
{
    if (rest.Length < 2) { PrintUsage(); return 1; }
    var inputPath = rest[0];
    var outputPath = rest[1];
    var flags = rest[2..];

    var options = new BackgroundCleanOptions
    {
        FuzzPercent = double.Parse(OptionalArg(flags, "--fuzz") ?? "3"),
        HoleAreaPercent = double.Parse(OptionalArg(flags, "--hole-area") ?? "2"),
        BorderSampleWidth = int.Parse(OptionalArg(flags, "--border-width") ?? "12"),
        DilatePixels = int.Parse(OptionalArg(flags, "--dilate") ?? "2"),
        Mode = Enum.Parse<BackgroundMode>(OptionalArg(flags, "--mode") ?? "Auto", ignoreCase: true),
    };

    using var source = Image.Load<Rgba32>(inputPath);
    var result = BackgroundCleaner.Clean(source, options);
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
    result.Image.SaveAsPng(outputPath);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        knockout = result.KnockoutApplied,
        originalWidth = result.OriginalSize.Width,
        originalHeight = result.OriginalSize.Height,
        trimmedWidth = result.TrimmedSize.Width,
        trimmedHeight = result.TrimmedSize.Height,
    }));
    return 0;
}

static int RunCut(string[] rest)
{
    if (rest.Length < 2) { PrintUsage(); return 1; }
    var inputPath = rest[0];
    var outputPath = rest[1];
    var flags = rest[2..];
    var method = OptionalArg(flags, "--method") ?? "Tolerance";
    var canvas = int.Parse(OptionalArg(flags, "--canvas") ?? PortraitFramer.DefaultCanvas.ToString());

    using var source = Image.Load<Rgba32>(inputPath);
    Image<Rgba32> cleaned;
    object report;
    if (method.Equals("Unmix", StringComparison.OrdinalIgnoreCase))
    {
        var unmix = BackgroundCleaner.Clean(source, new BackgroundCleanOptions
        {
            HoleAreaPercent = double.Parse(OptionalArg(flags, "--hole-area") ?? "2"),
        });
        cleaned = unmix.Image;
        report = new { method = "Unmix", knockout = unmix.KnockoutApplied };
    }
    else if (method.Equals("Tolerance", StringComparison.OrdinalIgnoreCase))
    {
        var tolerance = OptionalArg(flags, "--tolerance");
        var feather = OptionalArg(flags, "--feather");
        var cut = ToleranceCleaner.Cut(source, new ToleranceCleanOptions
        {
            Tolerance = tolerance is null ? null : int.Parse(tolerance),
            Feather = feather is null ? null : int.Parse(feather),
            HoleAreaPercent = double.Parse(OptionalArg(flags, "--hole-area") ?? "0.005"),
        });
        cleaned = cut.Image;
        report = new
        {
            method = "Tolerance",
            background = new int[] { cut.Background.R, cut.Background.G, cut.Background.B },
            tolerance = cut.Tolerance,
            feather = cut.Feather,
            enclosedPockets = cut.EnclosedPockets,
            erased = Math.Round(cut.ErasedFraction, 4),
        };
    }
    else
    {
        PrintUsage();
        return 1;
    }

    using (cleaned)
    using (var framed = PortraitFramer.FitCanvas(cleaned, canvas))
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        framed.SaveAsPng(outputPath);
        var figure = PortraitFramer.Figure(framed);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            cut = report,
            canvas,
            figure = figure is { } f ? new { x = Math.Round(f.X, 4), y = Math.Round(f.Y, 4), w = Math.Round(f.W, 4), h = Math.Round(f.H, 4) } : null,
            outputPath,
        }));
    }
    return 0;
}

static int RunMesh(string[] rest)
{
    if (rest.Length < 1 || rest[0] != "normalize" || rest.Length < 3)
    {
        PrintUsage();
        return 1;
    }
    var inputPath = rest[1];
    var outputPath = rest[2];
    var flags = rest[3..];

    var options = new MeshNormalizeOptions
    {
        YawDegrees = float.Parse(OptionalArg(flags, "--yaw") ?? "0"),
        TargetLengthUnits = Array.IndexOf(flags, "--no-scale") >= 0
            ? null
            : float.Parse(OptionalArg(flags, "--target-length") ?? "1"),
        Axis = Enum.Parse<NormalizeAxis>(OptionalArg(flags, "--axis") ?? "LargestDimension", ignoreCase: true),
        Recenter = Array.IndexOf(flags, "--no-recenter") < 0,
    };
    var engine = EngineProfile.Resolve(OptionalArg(flags, "--engine") ?? EngineProfile.Gltf.Name);
    var pivot = OptionalArg(flags, "--pivot");
    options = engine.Apply(options, pivot is null ? null : Enum.Parse<MeshPivot>(pivot, ignoreCase: true));

    var actualOutputPath = MeshNormalizer.Normalize(inputPath, outputPath, options);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        normalized = true,
        outputPath = actualOutputPath,
        engine = engine.Name,
        pivot = options.Pivot.ToString(),
        targetLengthMetres = options.TargetLengthUnits,
    }));
    return 0;
}

static int RunCrop(string[] rest)
{
    if (rest.Length < 1) { PrintUsage(); return 1; }
    var inputPath = rest[0];
    var flags = rest[1..];
    var kind = OptionalArg(flags, "--kind") ?? "Face";

    using var image = Image.Load<Rgba32>(inputPath);
    var box = kind.Equals("Figure", StringComparison.OrdinalIgnoreCase)
        ? PortraitCropper.FigureCrop(image)
        : PortraitCropper.FaceCrop(image);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        left = box.Left,
        top = box.Top,
        right = box.Right,
        bottom = box.Bottom,
        imageWidth = image.Width,
        imageHeight = image.Height,
    }));
    return 0;
}
