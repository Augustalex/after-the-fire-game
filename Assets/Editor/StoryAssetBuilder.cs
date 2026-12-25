using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// Gives the models from Art/story_props.py their materials, and lists everything the story needs in one asset.
/// Run it again after exporting the models.
public static class StoryAssetBuilder
{
    private const string Folder = "Assets/Story/";
    private static readonly string[] Glowing = {"Glow", "GlowCore"};

    [MenuItem("After the Fire/Rebuild story assets")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder + "Materials");
        var paths = Directory.GetFiles(Folder + "Models", "*.fbx").Select(path => path.Replace('\\', '/')).ToArray();
        foreach (var path in paths)
        {
            var importer = (ModelImporter) AssetImporter.GetAtPath(path);
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            foreach (var source in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(source), GetMaterial(source));
            importer.SaveAndReimport();
        }

        var assets = AssetDatabase.LoadAssetAtPath<StoryAssets>(Folder + "StoryAssets.asset");
        if (!assets)
        {
            assets = ScriptableObject.CreateInstance<StoryAssets>();
            AssetDatabase.CreateAsset(assets, Folder + "StoryAssets.asset");
        }

        assets.models = paths.Select(AssetDatabase.LoadAssetAtPath<GameObject>).ToArray();
        assets.flowers = assets.models.Where(model => model.name.StartsWith("Blossom")).ToArray();
        assets.font = GetFont();
        assets.smoke = GetSmoke();
        assets.logo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/logo.png");
        assets.icons = new[] {"beetle", "pine-seed", "log-icon-small"}
            .Select(icon => AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/UI/{icon}.png")).ToArray();
        assets.cheer = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sfx and Music/AUDIENCE_Claps_and_Cheers_04_stereo.wav");
        assets.fireworks = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Sfx and Music/FIREWORKS_Segment_Rockets_Explode_03_stereo.wav");
        assets.sounds = Directory.GetFiles(Folder + "Sounds", "*.wav")
            .Select(path => AssetDatabase.LoadAssetAtPath<AudioClip>(path.Replace('\\', '/'))).ToArray();
        assets.music = Directory.GetFiles(Folder + "Music").Where(path => !path.EndsWith(".meta"))
            .Select(path => GetMusic(path.Replace('\\', '/'))).ToArray();
        assets.snow = GetPackedSnow();
        EditorUtility.SetDirty(assets);
        AssetDatabase.SaveAssets();
    }

    /// Read from the disk while it plays. All of it at once would fill the memory.
    private static AudioClip GetMusic(string path)
    {
        var importer = (AudioImporter) AssetImporter.GetAtPath(path);
        var settings = importer.defaultSampleSettings;
        if (settings.loadType != AudioClipLoadType.Streaming)
        {
            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .6f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    /// Turns the font from Art/pixel_font.py into one for TextMesh Pro, pixel by pixel.
    private static TMP_FontAsset GetFont()
    {
        const string path = Folder + "Font/Kotte.asset";
        const string letterforms = Folder + "Font/Kotte.ttf";
        if (File.Exists(path) && File.GetLastWriteTime(path) >= File.GetLastWriteTime(letterforms))
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        AssetDatabase.DeleteAsset(path);
        var source = AssetDatabase.LoadAssetAtPath<Font>(letterforms);
        var font = TMP_FontAsset.CreateFontAsset(source, 10, 2, UnityEngine.TextCore.LowLevel.GlyphRenderMode.RASTER, 256, 256);
        var letters = Enumerable.Range(32, 95).Select(i => (char) i).Except("$@^`{}").Concat("\u00e5\u00e4\u00f6\u00e9\u00c5\u00c4\u00d6\u2026\u2019\u2014\u2713\u25a1\u25ba\u25bc\u2665");
        font.TryAddCharacters(new string(letters.ToArray()), out var missing);
        if (!string.IsNullOrEmpty(missing)) Debug.LogError($"The font lacks {missing}");
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        font.atlasTexture.filterMode = FilterMode.Point;
        AssetDatabase.CreateAsset(font, path);
        font.material.name = "Kotte Material";
        font.atlasTexture.name = "Kotte Atlas";
        AssetDatabase.AddObjectToAsset(font.material, font);
        AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
        return font;
    }

    private static Material GetSmoke()
    {
        const string path = Folder + "Materials/Smoke.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        // Drawn after the haze.
        material = new Material(Shader.Find("Sprites/Default")) {renderQueue = 3500};
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    /// Snowballs look like the snow they are made of, also on the side in the shade.
    private static Material GetPackedSnow()
    {
        const string path = Folder + "Materials/PackedSnow.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        material = new Material(AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/Example Materials/Example Snow Toon Material.mat"));
        material.SetColor("_ShadedBaseColor", new Color(.36f, .66f, .85f));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Material GetMaterial(Material source)
    {
        var path = $"{Folder}Materials/{source.name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;

        var glows = Glowing.Contains(source.name);
        material = glows
            ? new Material(Shader.Find("Universal Render Pipeline/Unlit"))
            : new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Prefabs/Wood/Bark.mat"));
        material.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.color);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
