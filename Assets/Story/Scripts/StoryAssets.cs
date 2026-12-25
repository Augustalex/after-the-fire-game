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

    /// See CREDITS.md. The main tune is in SFXManager.
    public AudioClip[] music;

    public AudioClip FindSound(string sound) => Find(sounds, sound);
    public AudioClip FindMusic(string tune) => Find(music, tune);

    private static AudioClip Find(AudioClip[] clips, string clip)
    {
        foreach (var candidate in clips)
            if (candidate.name == clip)
                return candidate;
        Debug.LogError($"There is no sound called {clip}");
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
