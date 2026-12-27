using System.Collections;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

/// Where the snow ends there is only ice, and nobody lives there. The farther out one goes, the harder it storms, until
/// everything is white. Then it gets dark, and Kotte wakes up at Home.
public partial class Story
{
    /// Metres of ice from the first flakes to where nothing can be seen any more.
    private const float StormDepth = 230f;

    /// How long it stays white, and how slowly it turns black.
    private const float WhiteTime = 1.6f;
    private const float DarkTime = 4f;

    private static readonly string[][] WordsAfterStorm =
    {
        new[]
        {
            "Maj: Kotte? Kotte. There you are. Open your eyes, little one. You're home.",
            "Kotte: It was all white. I couldn't even see my own nose.",
            "Maj: I found you at the edge of the icelands, curled up like a chestnut, and rolled you all the way back.",
            "Maj: Nobody lives out there. No islands, no fires, only ice and wind. You must be careful, Kotte. Don't go so far out.",
            "Kotte: I'll turn around when it starts to blow. I promise."
        },
        new[]
        {
            "Maj: The icelands. Again. What did I say about the icelands?",
            "Kotte: To be careful.",
            "Maj: And to turn around when it starts to blow. I'm too old to roll you home every week."
        },
        new[]
        {
            "Maj: Awake? Good. Drink this. Your nose is blue.",
            "Kotte: I only wanted to see what's on the other side.",
            "Maj: More ice, little one. And then more wind. Everything worth finding is on this side of the storm. Be careful out there."
        }
    };

    private int _timesLost;
    public IceStorm Storm { get; private set; }

    /// How far into the icelands a place is, from 0 where the snow ends to 1 where the storm hides everything.
    private static float IntoTheIce(float2 place) => (math.length(place) - SnowMath.SnowEnds) / StormDepth;

    private void FeelTheStorm()
    {
        if (InScene || HasShows || Dialogue.IsOpen) return;
        Storm.Wanted = Mathf.Clamp01(IntoTheIce(LoadedAround.xz));
        if (Storm.Strength >= 1f && !Journal.IsOpen) StartCoroutine(GetLost());
    }

    private IEnumerator GetLost()
    {
        InScene = true;
        Hud.HideHint();
        HoldPlayer(true);
        yield return Pause(WhiteTime);
        Storm.Fade(DarkTime);
        yield return Fade(1f, DarkTime);
        yield return Pause(.8f);

        // Whatever Kotte was in the middle of is over. The snow in the ball has melted in the meantime.
        foreach (var carry in _quests.Select(quest => quest.Current).OfType<CarryEmber>()) carry.Drop();
        var ball = GameWorld.GetPlayer<Ball>();
        ball.Snow = 0f;
        ball.Gliding = false;
        GameWorld.SetPlayer(ball);
        var maj = Cast.Maj.Body.transform;
        var beside = maj.position + maj.forward * 2.4f;
        StepAside(beside.x, beside.z);
        Storm.Stop();
        yield return WaitForWorld();
        StepAside(beside.x, beside.z);
        HoldPlayer(false);
        yield return StandUp();
        FindFirstObjectByType<SnowCamera>().Snap();
        Cast.Maj.Body.Face(PlayerPosition);
        FrameTalk(maj);
        yield return Pause(1f);
        yield return Fade(0f, 2.2f);
        yield return Say(WordsAfterStorm[_timesLost == 0 ? 0 : 1 + (_timesLost - 1) % (WordsAfterStorm.Length - 1)]);
        _timesLost++;
        EndTalk();
        _spokeAt = Time.time;
        _wantsToTalk = false;
        InScene = false;
        SaveNow();
    }
}

/// The storm itself: snow that flies sideways, wind, and a white that closes in.
public class IceStorm : MonoBehaviour
{
    /// The storm can't come faster than this, even if somebody flies right into it.
    private const float Rise = 1f / 9f;
    private const float Calm = 1f / 5f;
    private const float Loudest = .85f;

    private static readonly Color White = new(.95f, .97f, 1f);

    private AudioSource _wind;
    private Image _white;
    private float _quiet = 1f;
    private float _quietPerSecond;
    private bool _hasWarned;

    /// How hard it storms, from 0 to 1. At 1 there is nothing left to see.
    public float Strength { get; private set; }
    public float Wanted { get; set; }

    public void Build(Transform canvas)
    {
        _wind = gameObject.AddComponent<AudioSource>();
        _wind.clip = Story.Instance.assets.FindSound("wind");
        _wind.outputAudioMixerGroup = SfxManager.Instance.audioSource.outputAudioMixerGroup;
        _wind.loop = true;
        _wind.playOnAwake = false;
        _white = Ui.Box("Whiteout", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.one * 20f, White).GetComponent<Image>();
        _white.raycastTarget = false;
        _white.enabled = false;

        // Behind the curtain, which will cover it when it gets dark.
        _white.transform.SetAsFirstSibling();
    }

    /// The wind dies down while it gets dark.
    public void Fade(float seconds) => _quietPerSecond = 1f / seconds;

    public void Stop()
    {
        Strength = Wanted = 0f;
        _quietPerSecond = 0f;
        _quiet = 1f;
        _hasWarned = false;
        Show();
    }

    private void Update()
    {
        if (Strength == 0f && Wanted == 0f) return;
        Strength = Mathf.MoveTowards(Strength, Wanted, Time.deltaTime * (Wanted > Strength ? Rise : Calm));
        _quiet = Mathf.MoveTowards(_quiet, 0f, _quietPerSecond * Time.deltaTime);
        if (Strength > .12f && !_hasWarned) UIManager.Instance.ShowTemporarySubtitle("It's starting to blow. Home is the other way");
        _hasWarned = Strength > .12f || _hasWarned && Strength > 0f;
        Show();
    }

    private void Show()
    {
        Story.Instance.Mood.Storm = Strength;
        _white.color = new Color(White.r, White.g, White.b, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, Strength)));
        _white.enabled = _white.color.a > 0f;
        _wind.volume = Mathf.Sqrt(Strength) * Loudest * _quiet;
        _wind.pitch = Mathf.Lerp(.8f, 1.12f, Strength);
        if (Strength > 0f && !_wind.isPlaying) _wind.Play();
        else if (Strength == 0f && _wind.isPlaying) _wind.Stop();
    }
}
