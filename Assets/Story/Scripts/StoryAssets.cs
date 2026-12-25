using UnityEngine;

/// Everything the story needs from the project. The Story object in the scene points at it.
[CreateAssetMenu(menuName = "After the Fire/Story assets")]
public class StoryAssets : ScriptableObject
{
    public GameObject[] models;
    public GameObject[] flowers;
    public Material snow;
    public TMPro.TMP_FontAsset font;

    /// Drawn without fog, so that it can be seen from far away.
    public Material smoke;

    public Texture2D logo;

    /// Beetle, pine cone and log.
    public Texture2D[] icons;
    public AudioClip cheer;
    public AudioClip fireworks;

    /// Made by Art/story_sounds.py.
    public AudioClip[] sounds;

    public AudioClip FindSound(string sound)
    {
        foreach (var candidate in sounds)
            if (candidate.name == sound)
                return candidate;
        Debug.LogError($"There is no sound called {sound}");
        return null;
    }

    public GameObject Find(string model)
    {
        foreach (var candidate in models)
            if (candidate.name == model)
                return candidate;
        Debug.LogError($"There is no story model called {model}");
        return null;
    }
}
