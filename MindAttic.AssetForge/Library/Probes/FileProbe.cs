namespace MindAttic.AssetForge.Library.Probes;

/// <summary>Fills in what a file's own content and path say: kind, format and measurements (AF-T42).</summary>
public static class FileProbe
{
    /// <summary><paramref name="file"/> with its probed fields set from the file at <paramref name="fullPath"/>;
    /// what cannot be read stays null. <paramref name="countTriangles"/> replaces <see cref="MeshProbe.Probe"/>, whose
    /// native importer can end the process on a damaged model.</summary>
    public static FileRecord Fill(FileRecord file, string fullPath, Func<string, int?>? countTriangles = null)
    {
        var format = KindClassifier.FormatOf(file.RelPath);
        var audio = KindClassifier.IsAudio(format) ? AudioProbe.Probe(fullPath) : null;
        var image = KindClassifier.IsImage(format) ? ImageProbe.Probe(fullPath) : null;
        return file with
        {
            Format = format,
            // The pack's own name often says what is in it ("impact-sounds", "icon-pack").
            Kind = KindClassifier.Classify($"{file.PackId}/{file.RelPath}", audio?.DurationSeconds),
            DurationSeconds = audio?.DurationSeconds,
            Channels = audio?.Channels,
            SampleRate = audio?.SampleRate,
            Width = image?.Width,
            Height = image?.Height,
            TriCount = KindClassifier.IsMesh(format) ? (countTriangles ?? MeshProbe.Probe)(fullPath) : null,
        };
    }
}
