using Assimp;

namespace MindAttic.AssetForge.Library.Probes;

/// <summary>Counts a model's triangles by importing it with Assimp (AF-T42).</summary>
public static class MeshProbe
{
    /// <summary>Models larger than this are not imported: Assimp needs many times the file's size in memory.</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    /// <summary>The triangles in the file's meshes, or null when it cannot be read or is over <see cref="MaxBytes"/>.</summary>
    public static int? Probe(string path)
    {
        try
        {
            if (new FileInfo(path).Length > MaxBytes) return null;
            using var importer = new AssimpContext();
            var scene = importer.ImportFile(path, PostProcessSteps.Triangulate);
            return scene.Meshes.Sum(mesh => mesh.Faces.Count(face => face.IndexCount == 3));
        }
        catch (Exception)
        {
            // Same as ImageProbe: a model Assimp refuses has an unknown count, it does not stop an index run.
            return null;
        }
    }
}
