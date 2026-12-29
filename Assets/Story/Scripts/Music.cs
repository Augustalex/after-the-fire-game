using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Fades between the main tune, which goes on by itself, and tunes for danger, races and scenes.
public class Music : MonoBehaviour
{
    private const float FadeTime = 2.6f;

    /// A performance begins at once. After it there is some peace and quiet, and then the main tune comes back slowly.
    private const float HushTime = .9f;
    private const float QuietTime = 12f;
    private const float ReturnTime = 6f;

    /// How loud each tune is played, so that none is louder than the main one, and where it begins.
    private static readonly Dictionary<string, (float volume, float start)> Tunes = new()
    {
        ["danger"] = (.8f, 0f), ["frost"] = (.75f, 0f), ["truth"] = (.8f, 0f), ["ember"] = (.95f, 0f), ["spring"] = (1f, 20.4f),
        ["finale"] = (.95f, 0f), ["race"] = (.62f, 0f), ["stars"] = (.8f, 0f), ["kite"] = (.95f, 0f)
    };

    private readonly Dictionary<string, AudioSource> _voices = new();
    private AudioSource _main;
    private AudioSource _stage;
    private float _mainVolume;
    private float _quietUntil;
    private bool _returns;

    /// What should be heard. Null is the main tune, and "" is silence.
    public string Tune { get; set; }

    /// A piece is being played for something that happens right now. Everything else is silent until it has died away.
    public bool IsPerforming => _stage && _stage.isPlaying;

    /// Only the main tune waits. Danger and races are heard at once.
    public bool IsQuiet => Time.unscaledTime < _quietUntil;

    public static Music Create(GameObject host)
    {
        var music = host.AddComponent<Music>();
        music._main = SfxManager.Instance.GetComponentsInChildren<AudioSource>(true).First(source => source.loop);
        music._mainVolume = music._main.volume;
        music._stage = host.AddComponent<AudioSource>();
        music._stage.outputAudioMixerGroup = music._main.outputAudioMixerGroup;
        music._stage.playOnAwake = false;
        return music;
    }

    /// Plays a piece once, from its first note and at full strength.
    public void Perform(string piece)
    {
        _stage.clip = Story.Instance.assets.FindSound(piece);
        _stage.Play();
    }

    private void Update()
    {
        if (Tune is {Length: > 0} && !_voices.ContainsKey(Tune)) _voices[Tune] = CreateVoice(Tune);
        if (IsPerforming) (_quietUntil, _returns) = (Time.unscaledTime + QuietTime, true);
        Fade(_main, Tune == null && !IsQuiet, _mainVolume, _returns && !IsQuiet ? ReturnTime : FadeTime);
        if (_main.volume >= _mainVolume) _returns &= IsQuiet;
        foreach (var (tune, voice) in _voices) Fade(voice, tune == Tune && !IsPerforming, Tunes[tune].volume, FadeTime);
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
    private void Fade(AudioSource voice, bool on, float volume, float time)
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

        voice.volume = Mathf.MoveTowards(voice.volume, on ? volume : 0f, Time.unscaledDeltaTime / (IsPerforming ? HushTime : time) * volume);
        if (on || voice.volume > 0f || !voice.isPlaying) return;
        if (voice == _main) voice.Pause();
        else voice.Stop();
    }
}
