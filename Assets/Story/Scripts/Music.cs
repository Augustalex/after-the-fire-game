using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Fades between the main tune, which goes on by itself, and tunes for danger, races and scenes.
public class Music : MonoBehaviour
{
    private const float FadeTime = 2.6f;

    /// How loud each tune is played, so that none is louder than the main one, and where it begins.
    private static readonly Dictionary<string, (float volume, float start)> Tunes = new()
    {
        ["danger"] = (.8f, 0f), ["frost"] = (.75f, 0f), ["truth"] = (.8f, 0f), ["ember"] = (.95f, 0f), ["spring"] = (1f, 17f),
        ["finale"] = (.95f, 0f), ["race"] = (.62f, 0f), ["stars"] = (.8f, 0f), ["kite"] = (.95f, 0f)
    };

    private readonly Dictionary<string, AudioSource> _voices = new();
    private AudioSource _main;
    private float _mainVolume;

    /// What should be heard. Null is the main tune, and "" is silence.
    public string Tune { get; set; }

    public static Music Create(GameObject host)
    {
        var music = host.AddComponent<Music>();
        music._main = SfxManager.Instance.GetComponentsInChildren<AudioSource>(true).First(source => source.loop);
        music._mainVolume = music._main.volume;
        return music;
    }

    private void Update()
    {
        if (Tune is {Length: > 0} && !_voices.ContainsKey(Tune)) _voices[Tune] = CreateVoice(Tune);
        Fade(_main, Tune == null, _mainVolume);
        foreach (var (tune, voice) in _voices) Fade(voice, tune == Tune, Tunes[tune].volume);
    }

    private AudioSource CreateVoice(string tune)
    {
        var voice = gameObject.AddComponent<AudioSource>();
        voice.clip = Story.Instance.assets.FindMusic(tune);
        voice.outputAudioMixerGroup = _main.outputAudioMixerGroup;
        voice.loop = true;
        voice.playOnAwake = false;
        voice.volume = 0f;
        return voice;
    }

    /// The main tune goes on from where it was. The others begin again.
    private void Fade(AudioSource voice, bool on, float volume)
    {
        if (on && !voice.isPlaying)
        {
            if (voice == _main) voice.UnPause();
            if (!voice.isPlaying)
            {
                voice.Play();
                if (voice != _main) voice.time = Tunes[voice.clip.name].start;
            }
        }

        voice.volume = Mathf.MoveTowards(voice.volume, on ? volume : 0f, Time.unscaledDeltaTime / FadeTime * volume);
        if (on || voice.volume > 0f || !voice.isPlaying) return;
        if (voice == _main) voice.Pause();
        else voice.Stop();
    }
}
