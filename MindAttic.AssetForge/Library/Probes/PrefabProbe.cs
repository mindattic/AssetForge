namespace MindAttic.AssetForge.Library.Probes;

/// <summary>The effect components in a Unity prefab.</summary>
/// <param name="IsText">False for a binary-serialized prefab, whose components are unknown.</param>
/// <param name="ParticleSystems">ParticleSystem components.</param>
/// <param name="ParticleRenderers">ParticleSystemRenderer components.</param>
/// <param name="VisualEffects">VisualEffect (VFX Graph) components.</param>
public sealed record PrefabInfo(bool IsText, int ParticleSystems, int ParticleRenderers, int VisualEffects)
{
    /// <summary>Whether it holds a particle system; null when that cannot be told.</summary>
    public bool? HasParticleSystem => IsText ? ParticleSystems > 0 : null;

    /// <summary>A visual effect when it holds a particle system or a VFX Graph effect.</summary>
    public AssetKind Kind => ParticleSystems > 0 || VisualEffects > 0 ? AssetKind.VfxPrefab : AssetKind.Other;
}

/// <summary>Finds particle systems in a prefab's YAML (AF-T43), by Unity's class ids.</summary>
public static class PrefabProbe
{
    /// <summary>The prefab's effect components, or null when the file cannot be read.</summary>
    public static PrefabInfo? Probe(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Inspect(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reads the stream to its end when it is Unity YAML, and only its first bytes when it is not.</summary>
    public static PrefabInfo Inspect(Stream stream)
    {
        var start = new byte[5];
        if (stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length
            || !start.AsSpan().SequenceEqual("%YAML"u8))
            return new PrefabInfo(false, 0, 0, 0);

        int systems = 0, renderers = 0, effects = 0;
        using var reader = new StreamReader(stream, leaveOpen: true);
        while (reader.ReadLine() is { } line)
        {
            // Each object starts with "--- !u!<class id> &<file id>".
            if (line.StartsWith("--- !u!198 ", StringComparison.Ordinal)) systems++;
            else if (line.StartsWith("--- !u!199 ", StringComparison.Ordinal)) renderers++;
            else if (line.StartsWith("--- !u!2083 ", StringComparison.Ordinal)) effects++;
        }
        return new PrefabInfo(true, systems, renderers, effects);
    }
}
