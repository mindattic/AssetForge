namespace MindAttic.AssetForge.Mesh;

/// <summary>Which bounding-box extent <see cref="MeshNormalizeOptions.TargetLengthUnits"/> is measured
/// against.</summary>
public enum NormalizeAxis
{
    /// <summary>Whichever of X/Y/Z is largest.</summary>
    LargestDimension,
    X,
    Y,
    Z,
}

/// <summary>How a mesh is normalised: the options both mesh paths share (see <see cref="NormalizeTransform"/>).</summary>
public sealed record MeshNormalizeOptions
{
    /// <summary>Degrees to rotate around the vertical (Y) axis — the fixed per-pack constant an asset
    /// pack's own forward direction needs to match the target convention (e.g. Kenney's packs commonly
    /// need 180°).</summary>
    public float YawDegrees { get; init; } = 0f;

    /// <summary>If set, the model is uniformly rescaled so the <see cref="Axis"/> extent equals this many
    /// units — e.g. 1.0 for "every hull is exactly 1 unit long," <c>ShipModels.cs</c>'s own convention.
    /// Null leaves scale untouched.</summary>
    public float? TargetLengthUnits { get; init; } = 1f;

    /// <summary>Which extent <see cref="TargetLengthUnits"/> measures against. Default
    /// <see cref="NormalizeAxis.LargestDimension"/>; use <see cref="NormalizeAxis.Z"/> to match
    /// <c>ShipModels.cs</c>'s exact convention (hull length along Z specifically, not just whichever axis
    /// happens to be biggest).</summary>
    public NormalizeAxis Axis { get; init; } = NormalizeAxis.LargestDimension;

    /// <summary>Recenters the model's bounding-box center onto the origin (zeroes the pack's own layout
    /// offset) before scaling/rotating.</summary>
    public bool Recenter { get; init; } = true;

    /// <summary>Which point of the bounds <see cref="Recenter"/> moves to the origin: the box's centre
    /// (the default) or the centre of its bottom face (<see cref="MeshPivot.Base"/>), so the mesh stands
    /// on the ground plane. An <see cref="EngineProfile"/> sets it.</summary>
    public MeshPivot Pivot { get; init; } = MeshPivot.Center;
}

/// <summary>
/// Generalizes `UnitySolarSystem`'s `ShipModels.Normalise()` — a runtime fix-up applied the first time a
/// given asset-pack model is loaded (reparent, zero the pack's own layout offset, apply a fixed per-pack
/// yaw, rescale/recenter to a consistent hull length) — into an offline, format-agnostic step: not every
/// project should have to re-derive and bake that fix-up into its own loading code, nor pay its cost every
/// time the game boots.
/// </summary>
public static class MeshNormalizer
{
    /// <summary>Normalises <paramref name="inputPath"/> and writes glTF 2.0 under
    /// <paramref name="outputPath"/>, returning the path actually written. glTF is the target format
    /// projects are standardizing on (open Khronos standard, strict PBR material spec), vs. older per-pack
    /// formats (FBX, ...) with inconsistent material interpretation across exporters.
    ///
    /// Dispatch only: glTF input (.gltf/.glb) goes to <see cref="GltfMeshNormalizer"/>, which reads AND
    /// writes glTF natively via SharpGLTF. Necessary, not just tidier: AssimpNet's import/export round-trip
    /// corrupts animation data on skinned/rigged meshes (confirmed converting UnityEve's creature models: 5
    /// real animation clips became 195 after a round-trip, most likely one spurious clip per bone-channel;
    /// SharpGLTF round-trips the same file's animations exactly). Everything else (fbx, obj, ...) goes to
    /// <see cref="AssimpMeshNormalizer"/>. Both compute the transform with <see cref="NormalizeTransform"/>.</summary>
    public static string Normalize(string inputPath, string outputPath, MeshNormalizeOptions options) =>
        GltfMeshNormalizer.IsGltfPath(inputPath)
            ? GltfMeshNormalizer.Normalize(inputPath, outputPath, options)
            : AssimpMeshNormalizer.Normalize(inputPath, outputPath, options);
}
