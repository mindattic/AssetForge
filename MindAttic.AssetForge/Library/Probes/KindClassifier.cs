namespace MindAttic.AssetForge.Library.Probes;

/// <summary>
/// Tells what a file is from its extension and the words in its path (AF-T42). Audio is music or a sound effect by
/// those words, then by length. A <c>.prefab</c> is <see cref="AssetKind.Other"/> here: whether it is a visual effect is
/// in its content, which <see cref="PrefabProbe"/> reads.
/// </summary>
public static class KindClassifier
{
    /// <summary>Audio at least this long is music when no word in its path says which it is.</summary>
    public const double MusicSeconds = 60;

    private static readonly HashSet<string> Audio = Set("wav ogg flac mp3 aif aiff aifc opus");
    private static readonly HashSet<string> Images = Set("png jpg jpeg tga bmp gif webp tif tiff psd hdr exr dds");
    private static readonly HashSet<string> Meshes = Set("fbx obj glb gltf blend dae 3ds stl ply");
    private static readonly HashSet<string> Fonts = Set("ttf otf woff woff2");
    private static readonly HashSet<string> Shaders = Set("shader shadergraph shadersubgraph cginc hlsl glsl compute");
    private static readonly HashSet<string> Animations = Set("anim controller overridecontroller bvh");

    private static readonly HashSet<string> MusicWords = Set("music ost soundtrack soundtracks song songs bgm");
    private static readonly HashSet<string> SfxWords =
        Set("sfx sound sounds effect effects fx foley ambience ambiences ambient ambiance atmosphere voice voices ui");
    // Publishers of sound effects only: their clock ticks and winds run for minutes, and a "bird song" is no music.
    private static readonly HashSet<string> SfxSources = Set("sonniss");
    private static readonly HashSet<string> VfxWords =
        Set("vfx fx particle particles flipbook flipbooks effect effects");
    private static readonly HashSet<string> IconWords = Set("icon icons");
    private static readonly HashSet<string> SpriteWords =
        Set("sprite sprites spritesheet spritesheets tileset tilesets tilemap tilemaps ui gui hud 2d");
    private static readonly HashSet<string> TextureWords =
        Set("texture textures albedo basecolor diffuse normal normals roughness metallic metalness displacement hdri skybox");

    /// <summary>The kind of the file at this path (its source's name first, when known), which may be relative; <paramref name="durationSeconds"/> settles
    /// audio whose path does not say.</summary>
    public static AssetKind Classify(string relPath, double? durationSeconds = null)
    {
        var extension = FormatOf(relPath) ?? "";
        if (Meshes.Contains(extension)) return AssetKind.Mesh;
        if (Fonts.Contains(extension)) return AssetKind.Font;
        if (Shaders.Contains(extension)) return AssetKind.Shader;
        if (Animations.Contains(extension)) return AssetKind.Anim;
        if (extension is "mat" or "mtl") return AssetKind.Material;

        var isAudio = Audio.Contains(extension);
        if (!isAudio && !Images.Contains(extension)) return AssetKind.Other;

        var words = LibraryDb.PathWords(Path.ChangeExtension(relPath, null)).ToHashSet(StringComparer.Ordinal);
        if (isAudio)
        {
            if (words.Overlaps(SfxSources)) return AssetKind.Sfx;
            if (words.Overlaps(MusicWords)) return AssetKind.Music;
            if (words.Overlaps(SfxWords)) return AssetKind.Sfx;
            return durationSeconds >= MusicSeconds ? AssetKind.Music : AssetKind.Sfx;
        }

        if (words.Overlaps(IconWords)) return AssetKind.Icon;
        if (words.Overlaps(VfxWords)) return AssetKind.VfxTexture;
        if (words.Overlaps(TextureWords)) return AssetKind.Texture;
        return words.Overlaps(SpriteWords) ? AssetKind.Sprite : AssetKind.Texture;
    }

    /// <summary>The lower-case extension without its dot, or null.</summary>
    public static string? FormatOf(string path) =>
        Path.GetExtension(path) is { Length: > 1 } extension ? extension[1..].ToLowerInvariant() : null;

    internal static bool IsAudio(string? format) => format is not null && Audio.Contains(format);
    internal static bool IsImage(string? format) => format is not null && Images.Contains(format);
    internal static bool IsMesh(string? format) => format is not null && Meshes.Contains(format);

    private static HashSet<string> Set(string words) => new(words.Split(' '), StringComparer.Ordinal);
}
