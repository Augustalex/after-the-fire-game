using UnityEngine;

/// Everything the story needs from the project. The Story object in the scene points at it.
[CreateAssetMenu(menuName = "After the Fire/Story assets")]
public class StoryAssets : ScriptableObject
{
    public GameObject[] models;
    public GameObject[] flowers;
    public Material snow;
    public TMPro.TMP_FontAsset font;
    public AudioClip cheer;
    public AudioClip fireworks;

    public GameObject Find(string model)
    {
        foreach (var candidate in models)
            if (candidate.name == model)
                return candidate;
        Debug.LogError($"There is no story model called {model}");
        return null;
    }
}
