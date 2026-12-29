using UnityEngine;

/// The story's own sounds. Every sound keeps its pitch, also while others play.
public static class Sounds
{
    private const int AtOnce = 12;

    /// Farther away than this nothing can be heard.
    private const float Reach = 70f;

    /// Pitches for "grow": up and down through C, D, E, G and A, which sound good with the main tune in any order.
    private static readonly float[] Bells = {.793f, .89f, .999f, 1.188f, 1.333f, 1.586f, 1.188f, .999f};

    private static AudioSource[] _voices;
    private static int _next;

    public static void Play(string name, float volume = 1f, float pitch = 1f, Vector3? place = null)
    {
        if (Story.Instance.Restoring || Story.Instance.assets.FindSound(name) is not { } clip) return;
        if (place is { } spot && Camera.main)
        {
            var near = 1f - Mathf.Clamp01((Camera.main.transform.position - spot).magnitude / Reach);
            volume *= near * near;
        }

        if (volume < .01f) return;
        if (_voices == null || !_voices[0]) Create();
        var voice = _voices[_next = (_next + 1) % AtOnce];

        // The long ones shouldn't be cut off by a row of short ones.
        for (var i = 0; i < AtOnce && voice.isPlaying; i++) voice = _voices[_next = (_next + 1) % AtOnce];
        voice.clip = clip;
        voice.volume = Mathf.Clamp01(volume);
        voice.pitch = pitch;
        voice.Play();
    }

    /// The same sound, never quite the same twice.
    public static void Vary(string name, float volume = 1f, float pitch = 1f, Vector3? place = null) =>
        Play(name, volume, pitch * Random.Range(.9f, 1.1f), place);

    /// A bell that goes with the music, one after the other.
    public static void Bell(int step, float volume) => Play("grow", volume, Bells[step % Bells.Length]);

    private static void Create()
    {
        var model = SfxManager.Instance.audioSource;
        _voices = new AudioSource[AtOnce];
        for (var i = 0; i < AtOnce; i++)
        {
            _voices[i] = Story.Instance.gameObject.AddComponent<AudioSource>();
            _voices[i].playOnAwake = false;
            _voices[i].outputAudioMixerGroup = model.outputAudioMixerGroup;
        }
    }
}
