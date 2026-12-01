using System.Numerics;

namespace MindAttic.AssetForge.Mesh;

/// <summary>
/// The normalize transform, computed once for both mesh paths: given a model's world-space bounds and
/// <see cref="MeshNormalizeOptions"/>, measure the chosen extent and compose recenter, uniform scale and
/// yaw in that order. Each path only measures its own bounds and applies the result in its own matrix
/// type (<see cref="AssimpMeshNormalizer"/> converts it with <see cref="ToAssimp"/>;
/// <see cref="GltfMeshNormalizer"/> uses it as is).
/// </summary>
internal static class NormalizeTransform
{
    /// <summary>The extent along <paramref name="axis"/> (or the largest of the three) of the box
    /// <paramref name="min"/>..<paramref name="max"/>.</summary>
    public static float MeasureExtent(Vector3 min, Vector3 max, NormalizeAxis axis)
    {
        var size = max - min;
        return axis switch
        {
            NormalizeAxis.X => size.X,
            NormalizeAxis.Y => size.Y,
            NormalizeAxis.Z => size.Z,
            _ => Math.Max(size.X, Math.Max(size.Y, size.Z)),
        };
    }

    /// <summary>The transform that moves the bounds' pivot (<see cref="MeshNormalizeOptions.Pivot"/>: the
    /// centre, or the centre of the bottom face) to the origin (when
    /// <see cref="MeshNormalizeOptions.Recenter"/>), scales the measured extent to
    /// <see cref="MeshNormalizeOptions.TargetLengthUnits"/> (when set), then yaws by
    /// <see cref="MeshNormalizeOptions.YawDegrees"/> around Y. System.Numerics composes
    /// leftmost-applied-first (row vectors, <c>v * M</c>), so the product is written
    /// translate * scale * rotate.</summary>
    public static Matrix4x4 Compute(Vector3 min, Vector3 max, MeshNormalizeOptions options)
    {
        var center = (min + max) * 0.5f;
        if (options.Pivot == MeshPivot.Base) center.Y = min.Y;
        var measuredDimension = MeasureExtent(min, max, options.Axis);

        var translate = options.Recenter ? Matrix4x4.CreateTranslation(-center) : Matrix4x4.Identity;
        var scale = (options.TargetLengthUnits is { } target && measuredDimension > 1e-6f)
            ? Matrix4x4.CreateScale(target / measuredDimension)
            : Matrix4x4.Identity;
        var rotate = Math.Abs(options.YawDegrees) > 1e-6f
            ? Matrix4x4.CreateRotationY(options.YawDegrees * (float)(Math.PI / 180.0))
            : Matrix4x4.Identity;

        return translate * scale * rotate;
    }

    /// <summary>The same transform as an Assimp matrix. Assimp stores column vectors (<c>M * v</c>,
    /// translation in A4/B4/C4) where System.Numerics stores row vectors (<c>v * M</c>, translation in
    /// M41..M43), so one is the transpose of the other; both compose leftmost-applied-first.</summary>
    public static Assimp.Matrix4x4 ToAssimp(Matrix4x4 m) => new(
        m.M11, m.M21, m.M31, m.M41,
        m.M12, m.M22, m.M32, m.M42,
        m.M13, m.M23, m.M33, m.M43,
        m.M14, m.M24, m.M34, m.M44);
}
