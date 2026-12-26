using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using Items = AfterTheFire.Inventory;
using PlayerInput = AfterTheFire.PlayerInput;
using static PlayBot;

/// The shots of the trailer. film.sh runs them in a copy of the project.
public class TrailerShots
{
    private const int Done = 999;
    private static readonly string[] Islands = {"Island_1", "Island_2", "Island_3", "Island_4"};
    private static string[] Names => (Environment.GetEnvironmentVariable("ATF_TAKES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    [UnityTest, Timeout(600000)]
    public IEnumerator Take([ValueSource(nameof(Names))] string shot)
    {
        OpenGame(All[shot].start);
        yield return new UnityEngine.TestTools.EnterPlayMode();
        yield return WaitForStart();
        Dialogue.AutoAdvance = false;

        // Nothing but the name of the shot survives entering play mode.
        _over = false;
        Film.Create().StartCoroutine(Play(shot));
        while (!_over) yield return null;
        Film.Cut();
        Pilot.Stop();
    }

    private static bool _over;

    private static IEnumerator Play(string shot)
    {
        // Nobody interrupts, unless the shot is about a quest.
        Story.InScene = true;

        // The beginning of every game fades in, and that can be seen here.
        yield return Seconds(5f);
        yield return All[shot].play();
        _over = true;
    }

    [UnityTearDown]
    public IEnumerator Stop()
    {
        CloseGame();
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [OneTimeTearDown]
    public void CleanUp() => ForgetSaveFolder();

    // ---- Worlds ---------------------------------------------------------------------------------

    /// How far the story has come, and what each island looks like: 'f' burns, 'a' is ash, 'g' is green.
    private static SaveGame World(string islands, params string[] quests) => new()
    {
        seed = 7, position = new Vector3(6f, 1.5f, -22f),
        quests = quests.Select(id => new SaveGame.QuestState {id = id, finished = Done}).ToArray(),
        islands = islands.Select((state, i) => (state, i)).Where(island => island.state != 'f').Select(island => new SaveGame.IslandRecord
        {
            name = Islands[island.i], treesPlanted = island.state == 'g' ? 99 : 0,
            trees = Enumerable.Repeat(island.state == 'g' ? DeadTreeState.Felled : DeadTreeState.Dead, 30).ToArray()
        }).ToArray()
    };

    private static readonly string[] Story1 = {"home", "carpenter", "gallery", "twins", "hill", "mountain", "stew", "frost"};
    private static SaveGame Morning => World("ffff", "home");
    private static SaveGame Spring => World("gggg", Story1.Append("afterwards").ToArray());

    private static Story Story => Story.Instance;
    private static Vector3 Ground(float x, float z) => Props.Ground(x, z);

    /// Puts the ball there, rolled up, once the world around it has loaded.
    private static IEnumerator Ball(float x, float z, float scale, Vector3 velocity = default)
    {
        yield return BecomeBall();
        MoveBall(Ground(x, z) + Vector3.up * (scale * .5f + 4f), default, scale);
        Story.FilmFocus(null);
        for (var i = 0; i < 90; i++)
        {
            MoveBall(Ground(x, z) + Vector3.up * (scale * .5f + .05f), default, scale);
            yield return null;
        }

        MoveBall(Ground(x, z) + Vector3.up * (scale * .5f + .05f), velocity, scale);
    }

    private static IEnumerator Until(Func<bool> done, float atMost = 20f)
    {
        for (var end = Time.time + atMost; !done() && Time.time < end;) yield return null;
    }

    // ---- Shots ----------------------------------------------------------------------------------

    private static readonly Dictionary<string, (SaveGame start, Func<IEnumerator> play)> All = new()
    {
        ["open"] = (Spring, Open), ["night"] = (Spring, Night), ["answers"] = (Spring, Answers),
        ["morning"] = (Morning, TheMorning), ["burning"] = (Morning, Burning), ["roll"] = (Morning, RollUp),
        ["fire1"] = (Morning, FireCarpenter), ["fire2"] = (Morning, FireHill), ["leap"] = (Morning, Leap), ["climb"] = (Morning, Climb),
        ["bo"] = (Morning, BoComesOut), ["mill"] = (World("afff", "home"), Mill),
        ["bridge"] = (World("ggff", "home", "carpenter", "gallery"), TheBridge),
        ["plant"] = (World("afff", "home"), Plant), ["green1"] = (World("aggg", Story1), GreenCarpenter),
        ["green2"] = (World("ggag", Story1), GreenHill),
        ["race"] = (With(Spring, "race", 2), Race), ["pine"] = (With(Spring, "pine", 4), GiantPine),
        ["violet"] = (Spring, Violet), ["kite"] = (Everything, KiteFlight),
        ["frost"] = (World("gggg", Story1[..7]), Frost), ["carry"] = (World("gggg", Story1[..7]), Carry),
        ["swerve"] = (Spring, Swerve), ["loops"] = (Spring, Loops), ["redlight"] = (Spring, RedLight), ["hmph"] = (Morning, BoSaysHmph),
        ["targets"] = (Hill(7), Targets), ["hoop"] = (Hill(9), Hoop), ["cannonball"] = (Hill(11), Cannonball),
        ["chase"] = (With(Spring, "race", 2), Chase), ["leapoff"] = (Everything, LeapOff), ["shy"] = (World("gggg", Story1[..7]), Shy)
    };

    /// In the middle of what Tuva asks for.
    private static SaveGame Hill(int finished) => With(World("ggag", "home", "carpenter", "gallery", "twins"), "hill", finished);

    private static SaveGame Everything => World("gggg", Story1.Concat(new[] {"afterwards", "pine", "violet", "race", "stars", "kite"}).ToArray());

    private static SaveGame With(SaveGame save, string quest, int finished)
    {
        save.quests = save.quests.Append(new SaveGame.QuestState {id = quest, finished = finished}).ToArray();
        return save;
    }

    private static Vector2 V(float x, float z) => new(x, z);

    /// Up to speed, in the normal view.
    private static IEnumerator Ride(float scale, params Vector2[] through)
    {
        var way = (through[1] - through[0]).normalized;
        yield return Ball(through[0].x, through[0].y, scale);
        Pilot.Go(through);
        Pilot.Aim(Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg + Pilot.Side, Pilot.Pitch);
    }

    // The world as it was.

    private static IEnumerator Open()
    {
        Pilot.Pitch = 17f;
        yield return Ride(1.5f, V(-34f, 26f), V(-54f, 62f), V(-64f, 88f), V(-78f, 101f), V(-93f, 104f), V(-116f, 101f), V(-140f, 112f), V(-170f, 128f));
        Pilot.JumpAt(26f);
        Pilot.JumpAt(66f);
        Pilot.JumpAt(122f);
        yield return Until(() => Pilot.Along > 12f);
        Film.Roll("open");
        yield return Seconds(8f);
    }

    // Midwinter night.

    private static IEnumerator Night()
    {
        Story.Mood.Set(Mood.Kind.Midnight, 0f);
        var start = Ground(8f, -24f);
        yield return StandAt(Ground(5.4f, -24.6f) + Vector3.up * .2f);
        Story.FilmTurn(start - (Vector3) Position);
        Story.FilmPlace(Cast.Maj, Ground(5.2f, -22.4f), start);
        var rocket = Props.Add("Rocket", start, 0f, 1.1f, false);
        var middle = Ground(6.4f, -23.6f);
        Eye.Still(middle + new Vector3(-3.4f, 1.7f, -5.6f), middle + new Vector3(.2f, 1.5f, 0f), new Vector3(.08f, 0f, .05f));
        yield return Seconds(1f);
        Film.Roll("night");
        yield return Seconds(1f);
        Firework.Trail(rocket.transform);
        Sounds.Play("ignite", .5f);
        yield return Seconds(1f);
        var high = start + new Vector3(2f, 24f, 14f);
        var eye = start + new Vector3(-5f, 1.4f, -10f);
        var began = Time.time;
        Eye.Follow(t => (eye, Vector3.Lerp(start + Vector3.up * 2f, high - Vector3.up * 3f, Mathf.SmoothStep(0f, 1f, t / 1.9f))));
        for (var t = 0f; t < 1f; t = (Time.time - began) / 1.9f)
        {
            rocket.transform.position = Vector3.Lerp(start, high, t * t);
            yield return null;
        }

        UnityEngine.Object.Destroy(rocket);
        Firework.Burst(high, 0, 2.1f);
        Film.Note("burst", .6f, 1f);
        yield return Seconds(.35f);
        Firework.Burst(high + new Vector3(1f, 2f, 0f), 1, 1.2f);
        yield return Seconds(2.2f);
    }

    /// Kotte and Maj from behind, and the others' fireworks far away.
    private static IEnumerator Answers()
    {
        Story.Mood.Set(Mood.Kind.Midnight, 0f);
        yield return StandAt(Ground(-24f, 2f) + Vector3.up * .2f);
        Vector3 here = Position;
        var away = new Vector3(-.55f, 0f, .83f);
        Story.FilmTurn(away);
        Story.FilmPlace(Cast.Maj, Ground(here.x + 1.5f, here.z + .9f), here + away * 40f);
        Eye.Still(here - away * 6.5f + new Vector3(.6f, 1.5f, 0f), here + away * 10f + Vector3.up * 5.2f, away * .25f);
        yield return Seconds(2f);
        Story.StartCoroutine(Bursts(here, away));
        yield return Seconds(.6f);
        Film.Roll("answers");
        yield return Seconds(6f);
    }

    private static IEnumerator Bursts(Vector3 here, Vector3 away)
    {
        var turns = new[] {-6f, 17f, -21f, 8f, 25f, -12f, 2f, -27f, 14f, 21f, -17f, -3f, 10f, -24f, 27f, 5f};
        for (var i = 0; i < turns.Length; i++)
        {
            Firework.Burst(here + Quaternion.Euler(0f, turns[i], 0f) * away * 34f + Vector3.up * (12f + i * 7 % 9), i, 2.2f);
            if (i == 3) Film.Note("burst", .35f, .9f);
            yield return Seconds(i % 3 == 0 ? .7f : .4f);
        }
    }

    // The morning after.

    private static IEnumerator TheMorning()
    {
        yield return StandAt(Ground(-6f, -9f) + Vector3.up * .2f);
        Vector3 here = Position;
        var away = new Vector3(-.75f, 0f, .66f);
        Story.FilmTurn(away);
        Story.Mood.Haze = .75f;
        Eye.Still(here - away * 5.5f + new Vector3(.8f, 1.9f, .8f), here + away * 20f + Vector3.up * 5f, new Vector3(.05f, .05f, .05f));
        yield return Seconds(1f);
        Film.Roll("morning");
        yield return Seconds(6f);
    }

    private static IEnumerator Burning()
    {
        yield return Look("burning", new Vector3(-104f, 19f, 172f), new Vector3(-95f, 11f, 145f), new Vector3(.9f, 0f, -.4f), .5f, 5f);
    }

    private static IEnumerator Look(string name, Vector3 from, Vector3 at, Vector3 drift, float haze, float seconds)
    {
        yield return Story.FilmLoad(at);
        Story.Mood.Haze = haze;
        Eye.Still(from - drift, at, drift);
        yield return Seconds(1f);
        Film.Roll(name);
        yield return Seconds(seconds);
        Film.Cut();
    }

    /// A small hedgehog in a lot of snow. Then a ball, and then a big one.
    private static IEnumerator RollUp()
    {
        yield return BecomeBall();
        yield return Ball(-24f, 4f, .5f);
        yield return StandAt(Ground(-24f, 4f) + Vector3.up * .1f);
        var way = new Vector3(-.62f, 0f, .78f);
        Story.FilmTurn(way);
        Pilot.Aim(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 9f);
        yield return Seconds(1.5f);
        Film.Roll("roll");
        yield return Seconds(2.4f);
        Pilot.Change((ref PlayerInput input) => input.SprintPressed = true);
        yield return Seconds(.35f);
        Pilot.Pitch = 20f;
        Pilot.Go(V(-24f, 4f), V(-38f, 22f), V(-40f, 44f), V(-30f, 64f), V(-36f, 88f), V(-54f, 110f), V(-60f, 140f), V(-40f, 170f));
        Pilot.JumpAt(70f);
        yield return Seconds(9f);
    }

    // Snow puts out fire.

    private static IEnumerator FireCarpenter()
    {
        Story.Mood.Haze = .7f;
        yield return Ride(2.1f, V(-28f, 70f), V(-50f, 66f), V(-73f, 62f), V(-82f, 65f), V(-90f, 72f), V(-108f, 78f));
        Pilot.JumpAt(36f);
        yield return Until(() => Pilot.Along > 8f);
        Film.Roll("fire1");
        yield return Seconds(5f);
    }

    private static IEnumerator FireHill()
    {
        Story.Mood.Haze = .7f;
        yield return Ride(2.1f, V(58f, 52f), V(74f, 68f), V(87f, 83f), V(98f, 86f), V(110f, 92f), V(116f, 104f), V(124f, 122f));
        yield return Until(() => Pilot.Along > 8f);
        Film.Roll("fire2");
        yield return Seconds(6f);
    }

    /// From the side: over the edge, through the air and into the burning tree.
    private static IEnumerator Leap()
    {
        Story.Mood.Haze = .6f;
        yield return Ride(2.2f, V(-116f, 118f), V(-102.7f, 144f), V(-99.6f, 157f), V(-97f, 166f));
        var tree = new Vector3(-104f, 10.3f, 144f);
        Pilot.Steers = false;
        Pilot.JumpAt(12f, .8f);
        Eye.Follow(_ => (new Vector3(-88f, 13.5f, 131f), Vector3.Lerp(Pilot.Position, tree + Vector3.up * 2f, .55f)));
        Film.Roll("leap");
        yield return Seconds(4f);
    }

    private static IEnumerator Climb()
    {
        // The way up the mountain that a ball can roll.
        var way = WayUp(Cast.Ture.Body.transform.position, 90f, out _).Skip(150).Take(80).ToArray();
        Story.Mood.Haze = .45f;
        yield return BallOn(way[0], 1.5f);
        Pilot.Go(way.Select(p => V(p.x, p.z)).ToArray());
        yield return Seconds(.5f);
        Film.Roll("climb");
        yield return Seconds(5f);
    }

    /// The same as Ball, but for a place high up.
    private static IEnumerator BallOn(Vector3 place, float scale)
    {
        yield return BecomeBall();
        Story.FilmFocus(null);
        Pilot.Stop();
        for (var i = 0; i < 90; i++)
        {
            MoveBall(place + Vector3.up * (scale * .5f + .1f), default, scale);
            yield return null;
        }
    }

    // The neighbours.

    private static IEnumerator BoComesOut() => BoSays("bo", "Hmph. You put it out.", 1.2f);
    private static IEnumerator BoSaysHmph() => BoSays("hmph", "Hmph.", .75f);

    private static IEnumerator BoSays(string name, string words, float wait)
    {
        var bo = Cast.Bo.Body.transform.position;
        Cast.Bo.Body.Face(bo + new Vector3(1f, 0f, -.6f));
        yield return BallOn(bo + new Vector3(3.2f, 1f, -1.6f), .6f);
        yield return StandAt(Ground(bo.x + 2.6f, bo.z - 1.5f) + Vector3.up * .1f);
        Story.FilmTurn(bo - (Vector3) Position);
        Cast.Bo.Body.Face(Position);
        var middle = (bo + (Vector3) Position) * .5f + Vector3.up * .9f;
        Film.Instance.ShowUi();
        Eye.Still(middle + new Vector3(2.6f, 1.2f, 4.4f), middle + Vector3.up * .5f, new Vector3(-.06f, .02f, 0f));
        yield return Seconds(1f);
        Film.Roll(name, true);
        yield return Seconds(1f);
        Cast.Bo.Body.ComeOut();
        yield return Seconds(wait);
        Story.StartCoroutine(Story.Dialogue.Say("Bo: " + words));
        yield return Seconds(4f);
    }

    private static IEnumerator Mill()
    {
        Story.Mood.Set(Mood.Kind.Clear, 0f);
        Story.Mood.Haze = .6f;
        yield return BallOn(Ground(-92f, 46f), .6f);
        yield return StandAt(Ground(-89.5f, 44.5f) + Vector3.up * .1f);
        Cast.Bo.Body.ComeOut();
        Story.FilmPlace(Cast.Bo, Ground(-91.5f, 45.4f), new Vector3(-94.5f, 0f, 38.5f));
        Story.FilmTurn(new Vector3(-94.5f, 0f, 38.5f) - (Vector3) Position);
        var mill = Story.FilmConstruct("Windmill", V(-94.5f, 38.5f), 60f, 1.6f);
        yield return null;
        var foot = mill.transform.position;
        Film.Roll("mill");
        Story.StartCoroutine(Story.FilmRise(mill, 2f, 7f, Story.FilmSails));
        Eye.Still(foot + new Vector3(8.5f, 3.2f, 11.5f), foot + new Vector3(1f, 3.8f, 0f), new Vector3(-.2f, .15f, -.1f));
        yield return Seconds(1f);
        Eye.Still(foot + new Vector3(8.3f, 3.4f, 11.4f), foot + new Vector3(1f, 3.8f, 0f), new Vector3(-.2f, .15f, -.1f));
        yield return Seconds(7f);
    }

    private static IEnumerator TheBridge()
    {
        Story.Mood.Set(Mood.Kind.Clear, 0f);
        Story.Mood.Haze = .6f;
        var bridge = UnityEngine.Object.FindFirstObjectByType<global::Bridge>();
        yield return BallOn(Ground(-91f, 86f), .6f);
        yield return StandAt(Ground(-91f, 88f) + Vector3.up * .1f);
        bridge.Toggle();
        yield return null;
        Film.Roll("bridge");
        Story.StartCoroutine(Story.FilmBuildBridge());
        yield return Seconds(15f);
        Film.Cut();

        // The twins, from both sides.
        var (bo, saga) = (Ground(-92f, 114.9f), Ground(-92f, 117.1f));
        Story.FilmPlace(Cast.Bo, bo, saga);
        Story.FilmPlace(Cast.Saga, saga, bo);
        var middle = (bo + saga) * .5f;
        Eye.Still(middle + new Vector3(6.5f, 2f, -1.6f), middle + Vector3.up * 1f, new Vector3(-.15f, 0f, .02f));
        yield return Seconds(.5f);
        Film.Roll("twins");
        Story.StartCoroutine(Cast.Saga.Body.RollTo(Ground(saga.x + 3f, saga.z + 11f), saga, bo, 2.2f));
        Story.StartCoroutine(Cast.Bo.Body.RollTo(Ground(bo.x + .5f, bo.z - 3f), bo, saga, 1.6f));
        yield return Seconds(6f);
    }

    private static IEnumerator Plant()
    {
        Story.Mood.Set(Mood.Kind.Clear, 0f);
        Story.Mood.Haze = .6f;
        yield return BallOn(Ground(-84f, 58f), .6f);
        yield return StandAt(Ground(-84f, 58f) + Vector3.up * .1f);
        Vector3 here = Position;
        Give((ref Items i) => i.PineCones = 3);
        var way = new Vector3(.5f, 0f, .87f);
        Story.FilmTurn(way);
        Eye.Still(here + new Vector3(3.6f, 1.7f, 4.2f), here + way * .8f + Vector3.up * .7f, new Vector3(.05f, .1f, .1f));
        yield return Seconds(3f);
        Film.Roll("plant");
        yield return Seconds(.7f);
        for (var i = 0; i < 3; i++)
        {
            Story.FilmTurn(Quaternion.Euler(0f, 90f + i * 90f, 0f) * way);
            yield return Seconds(.1f);
            Press((ref PlayerInput input) => input.UsePressed = true);
            yield return Seconds(.75f);
        }

        yield return Seconds(4f);
    }

    // Everything at once.

    private static IEnumerator GreenCarpenter() =>
        Grow("green1", "Island_1", new Vector3(-52f, 22f, 42f), new Vector3(-86f, 6f, 66f), new Vector3(-1.2f, .3f, 1.8f),
            new[] {new Vector3(-84f, 0f, 60f), new Vector3(-88f, 0f, 50f), new Vector3(-80f, 0f, 66f)});

    private static IEnumerator GreenHill() =>
        Grow("green2", "Island_3", new Vector3(66f, 19f, 60f), new Vector3(101f, 6f, 94f), new Vector3(1.8f, .2f, -.8f),
            new[] {new Vector3(92f, 0f, 84f), new Vector3(98f, 0f, 90f), new Vector3(106f, 0f, 96f)});

    private static IEnumerator Grow(string name, string which, Vector3 from, Vector3 at, Vector3 drift, Vector3[] planted)
    {
        var island = Story.FilmIslands[which];
        yield return Story.FilmLoad(at);
        Story.Mood.Haze = .35f;
        Eye.Still(from, at, drift);
        yield return Seconds(3.5f);
        var bounds = island.islandMesh.bounds;
        Story.FilmBloom(bounds.center.x, bounds.center.z, bounds.size.x, bounds.size.z, 90, 11, true);
        Film.Roll(name);
        yield return Seconds(.3f);
        island.ShowGreen(planted);
        yield return Seconds(9f);
    }

    private static IEnumerator Race()
    {
        Story.InScene = false;
        var race = (BigRace) Quest("race").Current;
        yield return Ball(race.Start.x + 4f, race.Start.z, 2.2f);
        yield return Seconds(.5f);
        yield return PressUse();
        Film.Roll("race-start");
        yield return Until(() => race.IsOn, 8f);
        Pilot.Toward(() => race.Ahead);
        yield return Seconds(9f);
        Film.Roll("race");
        yield return Seconds(26f);
    }

    private static IEnumerator GiantPine()
    {
        var foot = Story.NaturalGround(-58f, -262f);
        Story.InScene = false;
        var giant = (FellGiant) Quest("pine").Current;
        Story.Mood.Set(Mood.Kind.Desert, 0f);
        Story.Mood.Haze = .7f;
        foreach (var (name, x, z) in new[] {("", -58f, -236f), ("", -62f, -236f), ("pine", -50f, -228f)})
        {
            yield return Ride(3.2f, V(x, z), V(foot.x, foot.z), V(foot.x, foot.z - 10f));
            Pilot.Pitch = 12f;
            if (name == "") yield return Until(() => Pilot.Along > 22f, 3f);
            if (name == "") yield return Seconds(1.6f);
        }

        Pilot.Steers = false;
        Eye.Still(foot + new Vector3(33f, 7f, 6f), foot + new Vector3(0f, 10f, -5f), new Vector3(-.4f, 0f, -.4f));
        yield return Seconds(.3f);
        Film.Roll("pine");
        yield return Until(() => giant.Falls, 6f);
        Pilot.Stop();
        Pilot.Change((ref PlayerInput input) => input = default);
        yield return Seconds(5f);
    }

    private static IEnumerator Violet()
    {
        var spot = Ground(-99.5f, 133.5f);
        yield return BallOn(Ground(-96f, 138f), .6f);
        yield return StandAt(Ground(-96.5f, 137f) + Vector3.up * .1f);
        Film.Roll("violet");
        Story.StartCoroutine(Story.FilmViolet(spot));
        yield return Seconds(12f);
    }

    /// From the top of the mountain, over everything.
    private static IEnumerator KiteFlight()
    {
        Story.FilmTeach(4);
        yield return BallOn(new Vector3(150f, 74f, -128f), .7f);
        Story.Mood.Haze = .6f;
        Pilot.Go(V(150f, -128f), V(120f, -112f), V(84f, -86f), V(50f, -54f), V(20f, -30f), V(-14f, 0f), V(-46f, 36f), V(-74f, 70f), V(-92f, 100f), V(-100f, 140f), V(-110f, 180f));
        Pilot.Aim(-60f, 24f);
        Pilot.Pitch = 24f;
        MoveBall(new float3(150f, 75f, -128f), new float3(-14f, 7f, 7f), .7f);
        Film.Roll("kite");
        Pilot.JumpUntil = Time.time + 60f;
        yield return Seconds(22f);
    }

    // The long frost.

    /// Only a light far away. What it is, players find out for themselves.
    private static IEnumerator Frost()
    {
        Story.Mood.Set(Mood.Kind.Frost, 0f);
        var hollow = Story.NaturalGround(196f, -30f);
        yield return Ball(180f, -36f, .6f);
        yield return StandAt(Ground(180f, -36f) + Vector3.up * .1f);
        Vector3 here = Position;
        var away = (hollow - here).normalized;
        var side = Vector3.Cross(Vector3.up, away);
        Story.Ember.Appear(hollow + Vector3.up * 1.2f);
        Story.FilmTurn(away);
        Eye.Still(here - away * 4.6f - side * 1.7f + Vector3.up * 1.5f, here + away * 8f + side * .6f + Vector3.up * 1f, away * .22f);
        yield return Seconds(3.5f);
        Film.Roll("frost");
        yield return Seconds(2.2f);
        Pilot.Steers = false;
        Pilot.Sprint = false;
        Pilot.Push = .35f;
        Pilot.Go(V(here.x, here.z), V(hollow.x - 1f, hollow.z - .4f));
        yield return Seconds(6f);
    }

    private static IEnumerator Carry()
    {
        Story.Mood.Set(Mood.Kind.Frost, 0f);
        Pilot.Pitch = 15f;
        yield return Ride(1.7f, V(190f, -34f), V(166f, -42f), V(140f, -50f), V(112f, -56f), V(84f, -40f), V(60f, -30f));
        Story.Ember.Appear(Pilot.Position + Vector3.up * 2f);
        Story.Ember.Ride();
        Pilot.Sprint = false;
        Pilot.Push = .75f;
        yield return Seconds(1f);
        Film.Roll("carry");
        yield return Seconds(8.6f);
        Pilot.Push = .4f;
        Eye.Still(Camera.main.transform.position, Camera.main.transform.position + Camera.main.transform.forward * 10f, Vector3.up * .15f);
        yield return Seconds(12f);
    }

    // ---- More play ------------------------------------------------------------------------------

    private static bool JustSlammed => GameWorld.GetPlayer<Ball>().SlammedAt > 0d;

    private static void Dive() => Pilot.Change((ref PlayerInput input) => input.SwitchModePressed = true);

    /// From side to side through fresh snow.
    private static IEnumerator Swerve()
    {
        Pilot.Pitch = 15f;
        var way = (V(-60f, 80f) - V(-24f, 6f)).normalized;
        var side = new Vector2(way.y, -way.x);
        yield return Ride(.55f, Enumerable.Range(0, 48).Select(i => V(-24f, 6f) + way * (i * 2f) + side * (3.2f * Mathf.Sin(i * .42f))).ToArray());
        yield return Until(() => Pilot.Along > 3f);
        Film.Roll("swerve");
        yield return Seconds(7f);
    }

    /// Round and round, just because the snow is there.
    private static IEnumerator Loops()
    {
        var middle = V(-58f, 70f);
        var ground = Ground(middle.x, middle.y);
        var away = new Vector3(-.62f, 0f, .78f);
        Eye.Still(ground - away * 10f + Vector3.up * 3.4f, ground + away * 2f + Vector3.up * 1.1f);
        yield return Ball(middle.x + 9f, middle.y + 7f, .55f);
        Pilot.Steers = false;
        Pilot.Sprint = false;
        yield return Seconds(2f);
        Pilot.Go(new[] {V(middle.x + 9f, middle.y + 7f)}.Concat(Enumerable.Range(0, 60).Select(i =>
            middle + new Vector2(Mathf.Cos(.66f + i * .3f), Mathf.Sin(.66f + i * .3f)) * Mathf.Max(1.6f, 5f - i * .09f))).ToArray());
        Film.Roll("loops");
        yield return Seconds(9f);
    }

    /// What Tuva saw: it fell out of the sky, it bounced, and everything it touched caught fire.
    private static IEnumerator RedLight()
    {
        Story.Mood.Set(Mood.Kind.Midnight, 0f);
        var middle = Ground(52f, 88f);
        yield return Ball(20f, 60f, .5f);
        yield return Story.FilmLoad(middle);
        var tuva = Ground(49.5f, 70f);
        Story.FilmPlace(Cast.Tuva, tuva, tuva + new Vector3(-6f, 0f, 8f));
        Eye.Still(tuva + new Vector3(3.1f, 1.9f, -6.5f), tuva + new Vector3(3.4f, 4.2f, 8f), new Vector3(.03f, 0f, 0f));
        yield return Seconds(3f);
        var spark = new GameObject("Red light").transform;
        var glow = spark.gameObject.AddComponent<Light>();
        (glow.color, glow.range, glow.intensity) = (new Color(1f, .35f, .2f), 16f, 9f);
        var spots = new[] {-15f, -9f, -1.5f, 6f, 14f, 24f}.Select((x, i) => Ground(middle.x + x, middle.z - 2f + i % 2 * 2f)).ToArray();
        spark.position = spots[0] + new Vector3(-8f, 26f, 6f);
        Firework.Trail(spark);
        Film.Roll("redlight");

        // It lands on every beat of the music.
        const float beat = .5882f;
        var from = spark.position;
        for (var i = 1; i < spots.Length; i++)
        {
            var height = i == 1 ? 0f : 9.5f - i * .7f;
            for (var t = 0f; t < 1f; t += Time.deltaTime / beat)
            {
                spark.position = Vector3.Lerp(from, spots[i], t) + Vector3.up * (height * 4f * t * (1f - t));
                Cast.Tuva.Body.Face(spark.position);
                yield return null;
            }

            from = spots[i];
            Firework.Sparkle(from + Vector3.up * .5f, i, 26, 2.2f);
            Story.AddFlame(from + Vector3.up * 1f, 3.2f);
            Sounds.Play("ignite", .5f, 1f + i * .1f);
        }

        UnityEngine.Object.Destroy(spark.gameObject);
        yield return Seconds(2f);
    }

    private static void ThrowTo(Vector3 target)
    {
        var aim = target - (Vector3) Position;
        Pilot.Change((ref PlayerInput input) => (input.Move, input.UsePressed) = (math.normalize(new float2(aim.x, aim.z)) * .15f, true));
    }

    private static IEnumerator Targets()
    {
        Story.InScene = false;
        var step = (HitTargets) Quest("hill").Current;
        Pilot.Pitch = 13f;
        yield return Ride(2f, V(60f, 48f), V(60f, 62f), V(54f, 80f), V(56f, 94f), V(66f, 108f), V(72f, 124f), V(76f, 150f));
        var next = 0;
        yield return Until(() => Pilot.Along > 5f);
        Film.Roll("targets");
        for (var end = Time.time + 7f; Time.time < end;)
        {
            var to = next < 4 ? step.Targets[next] - (Vector3) Position : Vector3.one * 99f;
            if (new Vector2(to.x, to.z).magnitude < 15.5f)
            {
                ThrowTo(step.Targets[next++]);
                yield return Seconds(.25f);
            }

            yield return null;
        }
    }

    /// Two big balls of snow become a ramp first.
    private static IEnumerator Hoop()
    {
        Story.InScene = false;
        var hoop = ((JumpThrough) Quest("hill").Current).Hoop;
        for (var load = 0; load < 4; load++)
        {
            yield return Ball(hoop.x, hoop.z - 7f - load % 3 * 1.5f, 2.6f);
            Pilot.Change((ref PlayerInput input) => input.Release = 1f);
            yield return Seconds(2.6f);
            Pilot.Change((ref PlayerInput input) => input = default);
        }

        for (var i = 0; i < 4 && Quest("hill").Current is JumpThrough; i++)
        {
            Pilot.Pitch = 9f;
            yield return Ride(1.6f, V(hoop.x, hoop.z - 40f), V(hoop.x, hoop.z - 8f), V(hoop.x, hoop.z + 40f));
            Pilot.JumpAt(32f - i * 1.5f, .7f);
            yield return Until(() => Pilot.Along > 10f);
            Film.Roll("hoop");
            yield return Seconds(4f);
        }
    }

    private static IEnumerator Cannonball()
    {
        Story.InScene = false;
        var spot = ((DigUp) Quest("hill").Current).Spot;
        Story.FilmTeach(0);
        yield return Ball(spot.x - 7f, spot.z, 1.5f);
        Pilot.Steers = false;
        Eye.Follow(_ => (spot + new Vector3(-2.5f, 2.6f, -13f), new Vector3(spot.x - 2f, Mathf.Max(spot.y + 2f, Pilot.Position.y * .6f + spot.y * .4f + 1f), spot.z)));
        yield return Seconds(1f);
        Film.Roll("cannonball");
        Pilot.Jump(.5f);
        yield return Seconds(.45f);
        Dive();
        yield return Until(() => JustSlammed, 2f);
        Pilot.Jump(.9f);
        Pilot.Go(V(spot.x - 7f, spot.z), V(spot.x + 9f, spot.z));
        yield return Until(() => Pilot.Position.x > spot.x - .5f, 1.4f);
        Dive();
        Pilot.Stop();
        Pilot.Change((ref PlayerInput input) => input.Move = default);
        yield return Seconds(4f);
    }

    /// The others, right behind.
    private static IEnumerator Chase()
    {
        Story.InScene = false;
        var race = (BigRace) Quest("race").Current;
        yield return Ball(race.Start.x + 4f, race.Start.z, .8f);
        yield return Seconds(.5f);
        yield return PressUse();
        yield return Until(() => race.IsOn, 8f);
        Pilot.Toward(() => race.Ahead);
        Pilot.Steers = false;
        Pilot.Push = .82f;
        yield return Seconds(1f);
        var way = Pilot.Velocity.normalized;
        Eye.Follow(_ =>
        {
            way = Vector3.Slerp(way, Vector3.ProjectOnPlane(Pilot.Velocity, Vector3.up).normalized, Time.deltaTime * 3f);
            var place = Pilot.Position;
            return (place + way * 7f + Vector3.Cross(Vector3.up, way) * 3.5f + Vector3.up * 3.4f, place - way * 3.5f + Vector3.up * .4f);
        });
        yield return Seconds(1f);
        Film.Roll("chase");
        yield return Seconds(12f);
    }

    /// Straight over the edge of Mt. Winter.
    private static IEnumerator LeapOff()
    {
        Story.FilmTeach(4);
        yield return BallOn(new Vector3(158.5f, 73.5f, -127f), .8f);
        Story.Mood.Haze = .6f;
        Pilot.Go(V(158.5f, -127f), V(150f, -126f), V(138f, -119f), V(120f, -110f), V(84f, -86f), V(50f, -54f), V(20f, -30f));
        Pilot.Aim(-80f, 17f);
        Film.Roll("leapoff");
        yield return Until(() => Pilot.Position.x < 146f, 4f);
        Pilot.Jump(20f);
        yield return Seconds(6f);
    }

    /// The little light runs off when somebody comes rolling. When nobody does, it comes back by itself.
    private static IEnumerator Shy()
    {
        Story.Mood.Set(Mood.Kind.Frost, 0f);
        var spot = Story.NaturalGround(196f, -30f);
        yield return Ball(spot.x + 11f, spot.z, .6f);
        Pilot.Steers = false;
        Pilot.Sprint = false;
        var star = Story.Ember;
        star.Appear(spot + new Vector3(-.6f, .8f, 0f));
        var up = 2.7f;
        Eye.Follow(_ => (spot + new Vector3(.6f, 2.6f, -7.4f), spot + new Vector3(.6f, up, 0f)));
        yield return Seconds(3f);
        Film.Roll("shy");
        Pilot.Go(V(spot.x + 11f, spot.z), V(spot.x - 4f, spot.z));
        yield return Until(() => Position.x < spot.x + 4.2f, 3f);
        star.RunTo(spot + new Vector3(-16f, 1f, 2f));
        Sounds.Play("pop", .6f, 1.5f);
        yield return Until(() => Position.x < spot.x + .9f, 2f);
        Pilot.Stop();
        Pilot.Change((ref PlayerInput input) => { input = default; input.SwitchModePressed = true; });
        yield return Seconds(.7f);
        Story.FilmTurn(new Vector3(-1f, 0f, -.35f));
        yield return Seconds(.8f);
        star.transform.position = spot + new Vector3(14f, .8f, 1f);
        star.RunTo((Vector3) Position + new Vector3(1.9f, .8f, -.2f));
        yield return Seconds(.9f);
        Story.FilmTurn(new Vector3(1f, 0f, -.35f));
        Sounds.Play("shimmer", .4f);

        // Room for the name of the game.
        yield return Seconds(1.2f);
        for (var t = 0f; t < 1f; t += Time.deltaTime / 1.4f)
        {
            up = Mathf.Lerp(2.7f, 3.7f, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        yield return Seconds(2f);
        star.RunTo(spot + new Vector3(18f, .8f, 1f));
        Sounds.Play("pop", .5f, 1.6f);
        yield return Seconds(.6f);
        Pilot.Sprint = true;
        Pilot.Go(V(spot.x, spot.z), V(spot.x + 30f, spot.z + 1f));
        yield return Seconds(5f);
    }
}
