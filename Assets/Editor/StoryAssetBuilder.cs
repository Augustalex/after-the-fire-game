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
        assets.flowers = new[] {"red", "blue", "green"}
            .Select(colour => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{colour}_flower.prefab")).ToArray();
        assets.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Press_Start_2P/PressStart2P-Regular.asset");
        assets.cheer = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sfx and Music/AUDIENCE_Claps_and_Cheers_04_stereo.wav");
        assets.fireworks = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Sfx and Music/FIREWORKS_Segment_Rockets_Explode_03_stereo.wav");
        assets.snow = GetPackedSnow();
        EditorUtility.SetDirty(assets);
        AssetDatabase.SaveAssets();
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
