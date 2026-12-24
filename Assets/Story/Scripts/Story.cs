using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

/// Runs the quests, and gives the chapters their tools. Each chapter is in a file of its own.
[DefaultExecutionOrder(-30)]
public partial class Story : MonoSingleton<Story>
{
    private const float SaveInterval = 45f;

    public StoryAssets assets;

    private readonly List<Quest> _quests = new();
    private readonly Dictionary<string, global::Island> _islands = new();
    private readonly HashSet<string> _facts = new();
    private readonly HashSet<Skill> _skills = new();
    /// Everyone within earshot, and whether the hedgehog has just walked up to them.
    private readonly HashSet<Npc> _near = new();
    private bool _wantsToTalk;
    private float _nextSave;
    private int _shown;

    public Dialogue Dialogue { get; private set; }
    public QuestHud Hud { get; private set; }
    public Journal Journal { get; private set; }
    public Mood Mood { get; private set; }
    public EmberSpirit Ember { get; private set; }

    /// Something is playing by itself, so nothing else should start.
    public bool InScene { get; set; }

    /// A saved game is being put back, so nothing should make a fuss.
    public bool Restoring { get; private set; }
    public bool IsReady { get; private set; }
    public IReadOnlyList<Quest> Quests => _quests;

    private static SnowSettings? _snowSettings;

    public SnowSettings SnowSettings
    {
        get
        {
            if (_snowSettings is { } known) return known;
            using var query = GameWorld.Entities.CreateEntityQuery(typeof(SnowSettings));
            _snowSettings = query.GetSingleton<SnowSettings>();
            return _snowSettings.Value;
        }
    }

    // ---- Setup ----------------------------------------------------------------------------------

    protected override void CustomAwake()
    {
        _snowSettings = null;
        foreach (var island in FindObjectsByType<global::Island>()) _islands[island.name] = island;
        Cast.Bo.Body = _islands["Island_1"].npc;
        Cast.Saga.Body = _islands["Island_2"].npc;
        Cast.Tuva.Body = _islands["Island_3"].npc;
        Cast.Ture.Body = _islands["Island_4"].npc;
        Cast.Maj.Body = FindObjectsByType<Npc>().First(npc => !npc.islandNpc);

        ReservePlaces();
    }

    private IEnumerator Start()
    {
        var canvas = GameObject.Find("InGameGUI").transform;
        Dialogue = gameObject.AddComponent<Dialogue>();
        Dialogue.Build(canvas);
        Hud = gameObject.AddComponent<QuestHud>();
        Hud.Build(canvas);
        Journal = gameObject.AddComponent<Journal>();
        Journal.Build(canvas);
        Mood = gameObject.AddComponent<Mood>();
        Mood.Build(FindFirstObjectByType<PlayerBallEffects>(FindObjectsInactive.Include).snowParticles
            .GetComponent<ParticleSystemRenderer>().sharedMaterial);
        Ember = EmberSpirit.Create();

        // Props are placed on the ground, which has to exist first.
        var landscape = FindFirstObjectByType<ProceduralLandscapeGenerator>();
        while (!landscape.IsReady()) yield return null;
        Begin(SaveGame.Loaded);
        while (GameWorld.GetPlayer<Player>().InIntro) yield return null;
        IsReady = true;
        _nextSave = Time.time + SaveInterval;
    }

    /// Keeps tiny islands away from where things happen.
    private static void ReservePlaces()
    {
        var world = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<WorldStreamingSystem>();
        void Keep(Vector2 place, float radius) => world.Reserve(place.x, place.y, radius);

        // The big islands.
        Keep(new Vector2(4f, -20f), 42f);
        Keep(new Vector2(-87f, 65f), 48f);
        Keep(new Vector2(-96f, 137f), 46f);
        Keep(HillMiddle, 66f);
        Keep(new Vector2(147f, -129f), 98f);

        Keep(LadleSpot, 18f);
        Keep(ToolboxSpot, 20f);
        Keep(SnowbreakSpot, 26f);
        Keep(Canvas, 34f);
        Keep(SnowmanSpot, 18f);
        Keep(LandingSpot, 20f);
        Keep(HoopSpot, 38f);
        Keep(LensSpot, 20f);
        Keep(SignalSpot, 22f);
        Keep(HollowSpot, 46f);
        Keep(LaunchSpot, 20f);
        Keep(HomeHearth, 18f);
        foreach (var hearth in Hearths) Keep(hearth, 20f);
    }

    private void Begin(SaveGame saved)
    {
        _quests.Add(new Quest("home", "Home", HomeChapter()));
        _quests.Add(new Quest("carpenter", "The Carpenter", CarpenterChapter()));
        _quests.Add(new Quest("gallery", "The Gallery", GalleryChapter()));
        _quests.Add(new Quest("hill", "Tiny Hill", TinyHillChapter()));
        _quests.Add(new Quest("mountain", "Mt. Winter", MountainChapter()));
        _quests.Add(new Quest("frost", "The Long Frost", FrostChapter()));
        Cast.Wanderer.Chat("Lost? The signs always point the way to the islands.",
            "Hit a green tree with a really big ball. Things fall out.",
            "Roll in your own tracks. Packed snow is faster.",
            "Jump right after a dive and you'll bounce much higher.",
            "I came for the quiet. Then you rolled by.",
            "Snow remembers where you've been. I like that about it.");

        Restoring = true;
        saved?.RestoreWorld(_islands.Values);

        // A chapter may wait for facts that another one establishes, but only steps that aren't finished wait.
        foreach (var quest in _quests) quest.Start(saved?.StepsFinished(quest.Id) ?? 0);
        Restoring = false;
        if (saved == null) return;
        _shown = Mathf.Max(0, _quests.FindIndex(quest => quest.Id == saved.shownQuest));
    }

    // ---- Every frame ----------------------------------------------------------------------------

    private void Update()
    {
        if (!IsReady || !GameWorld.IsAlive) return;

        for (var i = 0; i < _quests.Count; i++)
        {
            if (!_quests[i].Update()) continue;
            if (_quests[i].IsVisible)
            {
                _shown = i;
                Hud.Announce(_quests[i]);
            }

            SaveNow();
        }

        if (Ui.NextQuestPressed && !Dialogue.IsOpen && !Journal.IsOpen) ShowNext();
        if (Shown is not {IsVisible: true}) ShowNext();
        Hud.Show(Shown);

        if (_near.Count > 0 && CanTalk && (_wantsToTalk || Ui.TalkPressed && Time.time - _spokeAt > .5f))
            StartCoroutine(Converse(ChooseSpeaker()));
        if (Time.time > _nextSave) SaveNow();
    }

    public Quest Shown => _quests.Count > 0 ? _quests[_shown] : null;

    private void ShowNext()
    {
        for (var i = 1; i <= _quests.Count; i++)
        {
            var candidate = (_shown + i) % _quests.Count;
            if (!_quests[candidate].IsVisible) continue;
            _shown = candidate;
            return;
        }
    }

    private void OnApplicationQuit()
    {
        SaveNow();
        SaveGame.Finish();
    }

    public void SaveNow()
    {
        _nextSave = Time.time + SaveInterval;
        if (IsReady && GameWorld.IsAlive) SaveGame.Write(this, _islands.Values);
    }

    // ---- Talking --------------------------------------------------------------------------------

    private float _spokeAt = -10f;
    private bool CanTalk => !InScene && !Dialogue.IsOpen && GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking;

    public void PlayerCame(Npc npc, PlayerMode mode)
    {
        _near.Add(npc);
        if (mode == PlayerMode.Walking) _wantsToTalk = true;
        else TutorialManager.Instance.ApproachedNpc();
    }

    public void PlayerLeft(Npc npc)
    {
        _near.Remove(npc);
        if (_near.Count == 0) _wantsToTalk = false;
    }

    /// In a crowd, the one who matters for a quest goes first, and then the closest.
    private Person ChooseSpeaker()
    {
        Vector3 player = GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position;
        return _near.Select(Cast.Find).Where(person => person != null).OrderBy(person => TalkWith(person) == null)
            .ThenBy(person => (person.Body.transform.position - player).sqrMagnitude).FirstOrDefault();
    }

    private Talk TalkWith(Person who) =>
        _quests.Select(quest => quest.Current).OfType<Talk>().FirstOrDefault(step => step.Who == who);

    private IEnumerator Converse(Person who)
    {
        _wantsToTalk = false;
        if (who == null) yield break;
        InScene = true;
        who.Body.Face(GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position);
        NpcCamera.Instance.FocusOnNpc(who.Body.transform);
        if (TalkWith(who) is { } talk) yield return talk.Run();
        else if (who.NextSmallTalk() is { } line) yield return Dialogue.Say(line);
        NpcCamera.Instance.Reset();
        _spokeAt = Time.time;
        InScene = false;
    }

    public void MeetWanderer(Transform wanderer)
    {
        if (!IsReady || !CanTalk) return;
        var direction = (Vector3) GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position - wanderer.position;
        direction.y = 0f;
        if (direction != Vector3.zero) wanderer.rotation = Quaternion.LookRotation(direction);
        StartCoroutine(Dialogue.Say(Cast.Wanderer.NextSmallTalk()));
    }

    /// Keeps the hedgehog from running off during a conversation. Keys pressed meanwhile don't count afterwards.
    public void HoldPlayer(bool hold)
    {
        var player = GameWorld.GetPlayer<Player>();
        player.Busy = hold;
        GameWorld.SetPlayer(player);
        var input = GameWorld.GetPlayer<AfterTheFire.PlayerInput>();
        input.JumpPressed = input.SwitchModePressed = input.UsePressed = input.SprintPressed = false;
        GameWorld.SetPlayer(input);
    }

    // ---- Tools for the chapters -----------------------------------------------------------------

    public bool Knows(string fact) => _facts.Contains(fact);
    private void Learned(string fact) => _facts.Add(fact);
    private Step When(string fact) => new Until(() => Knows(fact));
    private Step When(params string[] facts) => new Until(() => facts.All(Knows));

    private enum Skill
    {
        Dive,
        Throw,
        BigBall,
        GiantBall
    }

    public bool CanDive => _skills.Contains(Skill.Dive);
    public bool CanThrow => _skills.Contains(Skill.Throw);

    private void Teach(Skill skill)
    {
        var isNew = _skills.Add(skill);
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(BallSettings));
        ref var settings = ref query.GetSingletonRW<BallSettings>().ValueRW;
        settings.CanSlam |= skill == Skill.Dive;
        settings.CanThrow |= skill == Skill.Throw;
        if (skill == Skill.BigBall) settings.MaxScale = math.max(settings.MaxScale, 2.5f);
        if (skill == Skill.GiantBall) settings.MaxScale = math.max(settings.MaxScale, 3f);
        if (Restoring || !isNew) return;

        SfxManager.Instance.PlaySfx("success", .4f);
        Hud.Celebrate(skill switch
        {
            Skill.Dive => "NEW: DIVE\nJump, then press E/B in the air",
            Skill.Throw => "NEW: SNOWBALLS\nPress Q/X to throw",
            Skill.BigBall => "NEW: BIGGER BALL\nYou can carry more snow",
            _ => "NEW: GIANT BALL\nEven more snow!"
        });
    }

    /// A beetle for the stew.
    private void GiveBeetle(Person from)
    {
        from.Body.HasGivenBeetle = true;
        if (!Restoring) GameManager.Instance.playerInventory.RegisterPickedUpWorm();
    }

    private void Cheer(float volume = .5f)
    {
        if (!Restoring) SfxManager.Instance.audioSource.PlayOneShot(assets.cheer, volume);
    }

    /// Moves a character, for instance when they go to see someone.
    private static void Place(Person who, Vector3 position, Vector3 facing)
    {
        who.Body.MoveTo(position);
        who.Body.Face(facing);
    }

    /// Shows the world from somewhere else for a moment.
    private IEnumerator LookFrom(Vector3 from, Vector3 at, float seconds, float drift = 2f)
    {
        var camera = FindFirstObjectByType<SnowCamera>();
        _view = new GameObject("View").transform;
        CameraModeController.Instance.SetToPlayerCamera();
        for (var t = 0f; t < seconds; t += Time.deltaTime)
        {
            HoldPlayer(true);
            _view.position = from + Vector3.up * (drift * t / seconds);
            _view.rotation = Quaternion.LookRotation(at - _view.position);
            camera.Override = _view;
            yield return null;
        }

        EndLook();
    }

    private Transform _view;

    private void EndLook()
    {
        if (!_view) return;
        var camera = FindFirstObjectByType<SnowCamera>();
        camera.Override = null;
        camera.Snap();
        Destroy(_view.gameObject);
        _view = null;
        HoldPlayer(false);
    }

    private IEnumerator Say(params string[] lines) => Dialogue.Say(lines);

    /// Where the snow lies when nobody has touched it.
    public static Vector3 NaturalGround(float x, float z) =>
        new(x, Mathf.Max(SnowField.Floor, SnowMath.GroundHeight(new float2(x, z), Instance.SnowSettings)), z);

    private static GameObject AddFlame(Vector3 position, float scale = 1f)
    {
        var flame = Props.Add("Flame", position, 0f, scale);
        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(flame.transform, false);
        light.transform.localPosition = Vector3.up * .8f;
        light.color = new Color(1f, .62f, .28f);
        light.range = 13f;
        light.intensity = 9f;
        flame.AddComponent<Flickering>();
        return flame;
    }

    /// Scatters flowers over an island.
    private void Bloom(float x, float z, float width, float length, int count, uint seed)
    {
        var random = new Unity.Mathematics.Random(seed);
        for (var i = 0; i < count; i++)
        {
            var spot = new float2(x, z) + (random.NextFloat2() - .5f) * new float2(width, length);
            if (!Props.IslandBelow(spot.x, spot.y, out var height)) continue;
            var kind = assets.flowers[random.NextInt(assets.flowers.Length)];
            var flower = Instantiate(kind, new Vector3(spot.x, height, spot.y), Quaternion.Euler(0f, random.NextFloat(360f), 0f),
                transform);
            flower.transform.localScale = kind.transform.localScale * random.NextFloat(.8f, 1.5f);
            Props.Pop(flower);
        }
    }
}
