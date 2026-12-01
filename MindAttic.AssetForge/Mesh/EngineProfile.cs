using System.Text.Json;
using System.Text.Json.Serialization;

namespace MindAttic.AssetForge.Mesh;

/// <summary>Where the normalised mesh's root (the origin) sits relative to its bounds.</summary>
public enum MeshPivot
{
    /// <summary>The centre of the bounding box (the default, and every release before engine profiles).</summary>
    Center,

    /// <summary>The centre of the bounding box's bottom face: the mesh stands on the ground plane at the
    /// origin, the usual root for characters, props and buildings in a game engine.</summary>
    Base,
}

/// <summary>
/// An engine's import conventions for a normalised mesh (AF-T28): where the root sits and how many of the
/// engine's units make one metre, so a game passes its own sizes (a 400-unit hull in Unreal centimetres, a
/// 1-unit hull in Unity metres) and gets the same mesh every other project on that engine gets.
///
/// The output is always glTF 2.0, which is metres, +Y up and the asset's front facing +Z by specification;
/// each engine's own glTF importer converts axes and handedness from there, so a profile does not rotate
/// anything. Facing a purchased pack the right way stays the per-pack <see cref="MeshNormalizeOptions.YawDegrees"/>.
/// </summary>
public sealed record EngineProfile
{
    /// <summary>The profile's name, as <c>--engine</c> takes it.</summary>
    public required string Name { get; init; }

    /// <summary>Engine units in one metre: a <see cref="MeshNormalizeOptions.TargetLengthUnits"/> given
    /// in engine units is divided by this to land in glTF metres.</summary>
    public float UnitsPerMetre { get; init; } = 1f;

    /// <summary>Where the root sits.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public MeshPivot Pivot { get; init; } = MeshPivot.Center;

    /// <summary>glTF itself: metres, centred root. What <c>mesh normalize</c> did before profiles.</summary>
    public static readonly EngineProfile Gltf = new() { Name = "gltf" };

    /// <summary>Unity (glTFast or UnityGLTF): 1 unit = 1 metre; the root on the ground.</summary>
    public static readonly EngineProfile Unity = new() { Name = "unity", Pivot = MeshPivot.Base };

    /// <summary>Unreal Engine (Interchange glTF import): 1 unit = 1 centimetre; the root on the ground.</summary>
    public static readonly EngineProfile Unreal = new() { Name = "unreal", UnitsPerMetre = 100f, Pivot = MeshPivot.Base };

    /// <summary>Godot: 1 unit = 1 metre; the root on the ground.</summary>
    public static readonly EngineProfile Godot = new() { Name = "godot", Pivot = MeshPivot.Base };

    /// <summary>Every built-in profile.</summary>
    public static IReadOnlyList<EngineProfile> BuiltIn { get; } = [Gltf, Unity, Unreal, Godot];

    /// <summary>A built-in profile by name (case-insensitive), or a profile read from a JSON file
    /// (<c>{"name": "...", "unitsPerMetre": 100, "pivot": "Base"}</c>) when <paramref name="nameOrPath"/>
    /// ends in <c>.json</c>.</summary>
    public static EngineProfile Resolve(string nameOrPath)
    {
        if (nameOrPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var profile = JsonSerializer.Deserialize<EngineProfile>(File.ReadAllText(nameOrPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException($"{nameOrPath}: not an engine profile");
            if (profile.UnitsPerMetre <= 0f) throw new InvalidDataException($"{nameOrPath}: unitsPerMetre must be above 0");
            return profile;
        }
        return BuiltIn.FirstOrDefault(p => p.Name.Equals(nameOrPath, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException(
                $"unknown engine '{nameOrPath}' (one of {string.Join(", ", BuiltIn.Select(p => p.Name))}, or a .json profile)");
    }

    /// <summary><paramref name="options"/> under this profile: the target length converted from engine
    /// units to metres and the profile's pivot, unless the caller set one.</summary>
    public MeshNormalizeOptions Apply(MeshNormalizeOptions options, MeshPivot? pivotOverride = null) => options with
    {
        TargetLengthUnits = options.TargetLengthUnits / UnitsPerMetre,
        Pivot = pivotOverride ?? Pivot,
    };
}
