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
        foreach (var person in Cast.All)
        {
            person.HasMet = false;
            person.LastWords = null;
            person.SmallTalk = null;
        }

        foreach (var island in FindObjectsByType<global::Island>()) _islands[island.name] = island;
        Cast.Bo.Body = _islands["Island_1"].npc;
        Cast.Saga.Body = _islands["Island_2"].npc;
        Cast.Tuva.Body = _islands["Island_3"].npc;
        Cast.Ture.Body = _islands["Island_4"].npc;
        Cast.Maj.Body = FindObjectsByType<Npc>().First(npc => !npc.islandNpc);

        RememberHomes();
        ReservePlaces();
        Growth.Create(transform, _islands["Island_1"]);
    }

    private IEnumerator Start()
    {
        PlayTime.Playing = false;

        // Phones would settle for half of that.
        if (Application.isMobilePlatform) Application.targetFrameRate = 60;
        var canvas = Ui.CreateCanvas();
        Ui.Curtain = 1f;
        Hud = gameObject.AddComponent<QuestHud>();
        Hud.Build(canvas);
        Dialogue = gameObject.AddComponent<Dialogue>();
        Dialogue.Build(canvas);
        Journal = gameObject.AddComponent<Journal>();
        Journal.Build(canvas);
        gameObject.AddComponent<TouchControls>().Build(canvas);
        Mood = gameObject.AddComponent<Mood>();
        Mood.Build(FindFirstObjectByType<PlayerBallEffects>(FindObjectsInactive.Include).snowParticles
            .GetComponent<ParticleSystemRenderer>().sharedMaterial);
        Storm = gameObject.AddComponent<IceStorm>();
        Storm.Build(canvas);
        Music = Music.Create(gameObject);
        Ember = EmberSpirit.Create();
        Cast.Ember.Spot = Ember.transform;

        // Props are placed on the ground, which has to exist first.
        var landscape = FindFirstObjectByType<ProceduralLandscapeGenerator>();
        while (!landscape.IsReady()) yield return null;
        FindFirstObjectByType<SnowCamera>().Mountain = (new Vector3(154f, 0f, -130f), 75f, 70.5f);
        FarSnow.Create(transform, landscape.terrainTemplate.GetComponentInChildren<MeshRenderer>().sharedMaterial);
        Begin(SaveGame.Loaded);
        foreach (var island in _islands.Values) Smoke.RiseFrom(island);
        while (GameWorld.GetPlayer<Player>().InIntro) yield return null;
        yield return ShowTitle();
        IsReady = true;
        PlayTime.Playing = true;
        Hud.Unfold();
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
        Keep(WoodSpot, 18f);
        Keep(ToolboxSpot, 20f);
        Keep(LidSpot, 14f);
        Keep(HoleSpot, 24f);
        Keep(SunSpot, 34f);
        Keep(SnowmanSpot, 18f);
        Keep(LandingSpot, 20f);
        Keep(HoopSpot, 38f);
        Keep(LensSpot, 20f);
        Keep(HollowSpot, 46f);
        Keep(LaunchSpot, 20f);
        Keep(HomeHearth, 18f);
        foreach (var hearth in Hearths) Keep(hearth, 20f);
        foreach (var (place, radius) in PlacesForLater) Keep(place, radius);
    }

    private void Begin(SaveGame saved)
    {
        // In the order in which the marker prefers them.
        _quests.Add(new Quest("home", "Home", HomeChapter())
        {
            Goal = "Get ready to help", Friend = Cast.Maj,
            Why = "Fire took every island but ours. Maj says that nobody can help on an empty stomach.",
            Plan = new[] {FindTheLadle, SaveTheWood, FetchTheLid, GoOutAndHelp}
        });
        _quests.Add(new Quest("carpenter", "The Carpenter", CarpenterChapter())
        {
            Goal = "Help Bo build again", Friend = Cast.Bo,
            Why = "Bo's workshop burned down, and the mill with it.",
            Plan = new[] {SaveTheTrees, FindTheToolbox, BuildAWorkbench, MendTheTrack, PlantAForest}
        });
        _quests.Add(new Quest("gallery", "The Gallery", GalleryChapter())
        {
            Goal = "Give Saga colours again", Friend = Cast.Saga,
            Why = "All of Saga's paintings burned, and the bridge to Bo's island is gone.",
            Plan = new[] {SaveTheTrees, DrawASun, MakeASnowman, PlantAForest}
        });
        _quests.Add(new Quest("hill", "Tiny Hill", TinyHillChapter())
        {
            Goal = "Join Tuva's gang", Friend = Cast.Tuva,
            Why = "Tuva is all alone on the hill, and saw something fall from the sky.",
            Plan = new[] {SaveTheTrees, WinTheRace, HitTheTargets, JumpTheHoop, FindTheRedLight, PlantAForest}
        });
        _quests.Add(new Quest("twins", "The Bridge", LetterChapter())
        {
            Goal = "Bring the twins together", Friend = Cast.Bo,
            Why = "Bo cut down the bridge between the twins on the night of the fire. Saga wants to know why.",
            Plan = new[] {TakeTheLetter, TellSaga, MendTheBridge}
        });
        _quests.Add(new Quest("mountain", "Mt. Winter", MountainChapter())
        {
            Goal = "Ask Ture what he saw", Friend = Cast.Ture,
            Why = "Ture's telescope sees everything. It must have seen how the fire began.",
            Plan = new[] {SaveTheTrees, FindTheLens, SeeTheTruth, PlantAForest}
        });
        _quests.Add(new Quest("stew", "Maj's Stew", StewChapter())
        {
            Goal = "Fill the pot at Home", InBackground = true,
            Why = "Four fat beetles, one from every island. Then there is stew for everybody."
        });
        _quests.Add(new Quest("frost", "The Long Frost", FrostChapter())
        {
            Goal = "Bring the star home",
            Why = "I put out the last fire, and the warmth went with it. Now I have to save what I've been chasing.",
            Plan = new[] {FindTheStar, KeepItWarm, CarryItHome, SendItBack}
        });
        _quests.AddRange(LaterQuests());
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

        ChooseMusic();
        if (!InScene && !HasShows) MoveQuestsOn();
        if (!InScene && HasShows && !Dialogue.IsOpen) StartCoroutine(RunShows());
        else if (!InScene && _lookedAway) EndLook();
        _lookedAway &= InScene;
        ShowOffers();
        FeelTheWeather();
        FeelTheStorm();
        Ui.Bars = Mathf.MoveTowards(Ui.Bars, _view ? 1f : 0f, Time.deltaTime * 3.5f);
        if (Ui.NextQuestPressed && !Dialogue.IsOpen && !Journal.IsOpen) ShowNextOrUnfold();
        if (Shown is not {IsVisible: true}) ShowNext();
        Hud.Show(Shown);

        // Somebody who has been moved away didn't walk out of reach.
        _near.RemoveWhere(npc => !npc || !npc.isActiveAndEnabled || (npc.transform.position - PlayerPosition).magnitude > OutOfReach);
        if (_near.Count > 0 && CanTalk && _offeredIn != Time.frameCount && (_wantsToTalk || Ui.TalkPressed && Time.time - _spokeAt > .5f))
            StartCoroutine(Converse(ChooseSpeaker()));
        if (Time.time > _nextSave) SaveNow();
    }

    private void MoveQuestsOn()
    {
        Quest opened = null;
        var moved = false;
        for (var i = 0; i < _quests.Count; i++)
        {
            var quest = _quests[i];
            var waited = quest.Current is Until;
            if (!quest.Update()) continue;
            moved = true;
            if (!quest.IsVisible) continue;

            // Going on with something beats starting on something new, and the first new thing beats the others.
            if (!waited) _shown = i;
            else if (!quest.InBackground) opened ??= quest;
        }

        if (!moved) return;
        if (opened != null && Shown is not {IsVisible: true, InBackground: false}) _shown = _quests.IndexOf(opened);
        Hud.Announce(Shown);
        SaveNow();
    }

    /// Lets the player choose what to do.
    public void Follow(Quest quest)
    {
        _shown = _quests.IndexOf(quest);
        Hud.Unfold();
    }

    /// The first press shows the whole plan. The next one goes on to another quest.
    private void ShowNextOrUnfold()
    {
        if (Hud.IsUnfolded) ShowNext();
        Hud.Unfold();
    }

    public IslandState StateOf(string island) => _islands[island].State.State;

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

    /// On a phone the game may never come back from this.
    private void OnApplicationPause(bool pause)
    {
        if (!pause || !Application.isMobilePlatform) return;
        SaveNow();
        SaveGame.Finish();
    }

    public void SaveNow()
    {
        _nextSave = Time.time + SaveInterval;
        if (IsReady && GameWorld.IsAlive) SaveGame.Write(this, _islands.Values);
    }

    // ---- Talking --------------------------------------------------------------------------------

    private const float OutOfReach = 14f;
    private float _spokeAt = -10f;
    private bool CanTalk => !InScene && !HasShows && !Dialogue.IsOpen && GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking;

    public void PlayerCame(Npc npc, PlayerMode mode)
    {
        _near.Add(npc);
        if (mode == PlayerMode.Walking) _wantsToTalk = true;
        else if (_spokeAt < 0f) TutorialManager.Instance.ApproachedNpc();
    }

    public void PlayerLeft(Npc npc)
    {
        _near.Remove(npc);
        if (_near.Count > 0) return;
        _wantsToTalk = false;
        if (_spokeAt < 0f) Hud.HideHint();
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
        Hud.HideHint();
        FrameTalk(who.Body.transform);
        if (TalkWith(who) is { } talk) yield return talk.Run();
        else if (who.NextSmallTalk() is { } line) yield return Dialogue.Say(line);
        EndTalk();
        _spokeAt = Time.time;
        InScene = false;
    }

    public void MeetWanderer(Transform wanderer)
    {
        if (!IsReady || !CanTalk) return;
        var direction = (Vector3) GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position - wanderer.position;
        direction.y = 0f;
        if (direction != Vector3.zero) wanderer.rotation = Quaternion.LookRotation(direction);
        Cast.Wanderer.Spot = wanderer;
        StartCoroutine(Dialogue.Say(Cast.Wanderer.NextSmallTalk()));
    }

    /// Keeps the hedgehog from running off during a conversation. Keys pressed meanwhile don't count afterwards.
    public void HoldPlayer(bool hold)
    {
        var player = GameWorld.GetPlayer<Player>();
        player.Busy = hold || _view;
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
        GiantBall,
        Kite
    }

    public bool CanDive => _skills.Contains(Skill.Dive);
    public bool CanThrow => _skills.Contains(Skill.Throw);
    public bool CanFly => _skills.Contains(Skill.Kite);

    private void Teach(Skill skill)
    {
        var isNew = _skills.Add(skill);
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(BallSettings));
        ref var settings = ref query.GetSingletonRW<BallSettings>().ValueRW;
        settings.CanSlam |= skill == Skill.Dive;
        settings.CanThrow |= skill == Skill.Throw;
        if (skill == Skill.BigBall) settings.MaxScale = math.max(settings.MaxScale, 2.8f);
        if (skill == Skill.GiantBall) settings.MaxScale = math.max(settings.MaxScale, 3.4f);
        if (skill == Skill.Kite && isNew) GetTheKite(ref settings);
        if (Restoring || !isNew) return;

        SfxManager.Instance.PlaySfx("success", .4f);
        Hud.Celebrate(skill switch
        {
            Skill.Dive => "You can dive!\nJump, then press {use} in the air",
            Skill.Throw => "You can throw snow!\nPress {throw} while you roll",
            Skill.Kite => "You can fly!\nHold {jump} in the air. Snow is heavy",
            Skill.BigBall => "Bigger ball!\nYou can carry more snow now",
            _ => "Giant ball!\nYou can carry even more snow now"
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

    /// Rolls in from somewhere else. Whoever restores a game finds them there.
    private void Arrive(Person who, Vector3 position, Vector3 facing, Vector3 from, float seconds = 1.7f)
    {
        if (Restoring || Dialogue.AutoAdvance) Place(who, position, facing);
        else StartCoroutine(who.Body.RollTo(from, position, facing, seconds));
    }

    /// Moves a character, for instance when they go to see someone.
    private static void Place(Person who, Vector3 position, Vector3 facing)
    {
        who.Body.MoveTo(position);
        who.Body.Face(facing);
    }

    private IEnumerator Say(params string[] lines) => Dialogue.Say(lines);

    /// Where the snow lies when nobody has touched it.
    public static Vector3 NaturalGround(float x, float z) =>
        new(x, Mathf.Max(SnowField.Floor, SnowMath.GroundHeight(new float2(x, z), Instance.SnowSettings)), z);

    public static GameObject AddFlame(Vector3 position, float scale = 1f)
    {
        var flame = Props.Add("Flame", position, 0f, scale);
        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(flame.transform, false);
        light.transform.localPosition = Vector3.up * .8f;
        light.color = new Color(1f, .62f, .28f);
        light.range = 13f;
        light.intensity = 9f;
        flame.AddComponent<Flickering>().Size = Vector3.one * scale;
        return flame;
    }

    /// Scatters flowers over an island.
    private void Bloom(float x, float z, float width, float length, int count, uint seed, bool waitForGreen = true)
    {
        var random = new Unity.Mathematics.Random(seed);
        for (var i = 0; i < count; i++)
        {
            var spot = new float2(x, z) + (random.NextFloat2() - .5f) * new float2(width, length);
            if (!Props.IslandBelow(spot.x, spot.y, out var height)) continue;
            var kind = assets.flowers[random.NextInt(assets.flowers.Length)];
            var flower = Instantiate(kind, new Vector3(spot.x, height, spot.y), Quaternion.Euler(0f, random.NextFloat(360f), 0f),
                transform);
            flower.transform.localScale = Vector3.one * random.NextFloat(.8f, 1.4f);
            if (waitForGreen) Growth.Sprout(flower.transform);
            else Props.Pop(flower, random.NextFloat(.4f, 1.6f));
        }
    }
}
