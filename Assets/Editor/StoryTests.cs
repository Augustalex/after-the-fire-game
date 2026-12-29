using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using AfterTheFire;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using Items = AfterTheFire.Inventory;
using PlayerInput = AfterTheFire.PlayerInput;
using static PlayBot;

/// Plays each chapter from beginning to end. A chapter starts from a saved game in which the earlier ones are done.
public class StoryTests
{
    private const int Done = 999;


    private static SaveGame Saved(string test) => test switch
    {
        nameof(EveryFriendCanBeReached) or nameof(TwinsBecomeFriends) => Save(("home", Done)),
        nameof(HousesDontBlockTheWay) => Save(("home", Done), ("carpenter", Done), ("gallery", Done), ("twins", Done),
            ("hill", Done), ("mountain", Done), ("stew", Done)),
        nameof(TinyHillCanBeFinished) or nameof(GreenHasItsOwnMusic) => Save(("home", Done), ("carpenter", Done)),
        nameof(MountainCanBeFinished) =>
            Save(("home", Done), ("carpenter", Done), ("gallery", Done), ("twins", Done), ("hill", Done)),
        nameof(FrostEndsInSpring) => Save(("home", Done), ("carpenter", Done), ("gallery", Done), ("twins", Done), ("hill", Done),
            ("mountain", Done), ("stew", Done)),
        nameof(EverybodyGoesHome) or nameof(GiantPineCanBeFelled) or nameof(VioletTreeGrows) or nameof(GreatRaceCanBeWon) or
            nameof(StarsCanBeCaught) => Everything(),
        nameof(NothingAppearsWhileFlying) => Everything(("pine", Done), ("violet", Done), ("race", Done), ("stars", Done), ("kite", Done)),
        nameof(KiteCanBeFlown) => Everything(("pine", Done), ("violet", Done), ("race", Done), ("stars", Done)),
        nameof(BridgeIsBuiltWhenThePlayerSaysSo) => Save(("home", Done), ("carpenter", Done), ("gallery", Done), ("hill", Done),
            ("twins", 3)),
        nameof(GameIsSavedAndContinued) or nameof(StartingOverGivesANewGame) =>
            Save(("home", Done), ("carpenter", Done), ("hill", 8)),
        _ => null
    };

    private static SaveGame Save(params (string id, int finished)[] quests) => new()
    {
        seed = 7, position = new Vector3(6f, 1.5f, -22f),
        quests = quests.Select(q => new SaveGame.QuestState {id = q.id, finished = q.finished}).ToArray()
    };

    /// The whole story is over.
    private static SaveGame Everything(params (string id, int finished)[] later) => Save(new[]
    {
        ("home", Done), ("carpenter", Done), ("gallery", Done), ("twins", Done), ("hill", Done), ("mountain", Done), ("stew", Done),
        ("frost", Done)
    }.Concat(later).ToArray());

    [UnitySetUp]
    public IEnumerator Play()
    {
        OpenGame(Saved(TestContext.CurrentContext.Test.MethodName));
        yield return new UnityEngine.TestTools.EnterPlayMode();
        yield return WaitForStart();
    }

    [UnityTearDown]
    public IEnumerator Stop()
    {
        CloseGame();
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [OneTimeTearDown]
    public void CleanUp() => ForgetSaveFolder();

    [UnityTest, Timeout(300000)]
    public IEnumerator HomeTeachesTheBasics()
    {
        yield return Finish("home");
        Assert.IsTrue(Story.Instance.Knows("sent out"));
        yield return null;
        Assert.AreEqual("carpenter", Story.Instance.Shown.Id, "Bo comes first");
        Assert.IsFalse(Quest("mountain").IsVisible, "Mt. Winter is for later");
        Give((ref Items i) => i.Beetles = 4);
        yield return Finish("stew");
        Assert.AreEqual(4, Pot.Instance.Beetles);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator TwinsBecomeFriends()
    {
        Assert.IsFalse(Quest("gallery").IsVisible, "The Gallery opens when Bo is done");
        yield return Finish("carpenter");
        yield return Finish("gallery");
        yield return Finish("twins");
        Assert.IsTrue(Quest("carpenter").IsDone, "The carpenter's quest should be finished");
        Assert.IsTrue(Quest("gallery").IsDone, "The Gallery's quest should be finished");
        Assert.IsTrue(Quest("twins").IsDone, "The twins should have talked");
        Assert.IsTrue(UnityEngine.Object.FindFirstObjectByType<Bridge>().bridgeToggle.activeSelf, "The bridge should be built");
        Assert.AreEqual(2, GameWorld.GetPlayer<Items>().Beetles);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator BridgeIsBuiltWhenThePlayerSaysSo()
    {
        var bridge = UnityEngine.Object.FindFirstObjectByType<Bridge>();
        var step = (BringLogs) Quest("twins").Current;
        Give((ref Items i) => i.Logs = step.Amount);
        yield return StandAt(step.Place + Vector3.up);
        yield return Seconds(2f);
        Assert.IsFalse(bridge.bridgeToggle.activeSelf, "Nothing should happen by itself");
        Assert.AreEqual(step.Amount, GameWorld.GetPlayer<Items>().Logs);
        yield return PressUse();
        yield return WaitFor(() => bridge.bridgeToggle.activeSelf, 10f, "the bridge to be built");
        Assert.AreEqual(0, GameWorld.GetPlayer<Items>().Logs);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator GreenSpreadsSlowly()
    {
        var island = UnityEngine.Object.FindObjectsByType<global::Island>().First(i => i.name == "Island_1");
        var map = (Texture2D) Shader.GetGlobalTexture("_GrowthMap");
        long Green() => map.GetRawTextureData<byte>().Where((_, i) => i % 2 == 1).Sum(spot => (long) spot);
        island.ShowGreen(new[] {island.islandMesh.bounds.center});
        var (began, before, steps) = (Time.time, Green(), 0);
        while (Growth.IsBusy)
        {
            yield return Seconds(.5f);
            var now = Green();
            Assert.GreaterOrEqual(now, before);
            if (now > before) steps++;
            before = now;
            Assert.Less(Time.time - began, 15f, "The green should get everywhere in the end");
        }

        Assert.Greater(steps, 5, "The green should spread bit by bit");
    }

    /// The main tune makes room, the big chord comes when the whole island is green, and after some quiet the tune comes back.
    [UnityTest, Timeout(240000)]
    public IEnumerator GreenHasItsOwnMusic()
    {
        var hill = Quest("hill");
        while (hill.Current is not PlantTrees) yield return Finish("hill", hill.Finished + 1);
        yield return WaitFor(() => !Story.Instance.InScene, 60f, "the scene to end");
        var main = SfxManager.Instance.GetComponentsInChildren<AudioSource>(true).First(source => source.loop);
        var island = ((PlantTrees) hill.Current).Island;
        Assert.IsNull(Story.Instance.Music.Tune, "The main tune should play while trees are planted");
        Assert.IsFalse(Story.Instance.Music.IsPerforming);
        Dialogue.AutoAdvance = false;
        // Music plays in real time.
        Time.captureFramerate = 0;
        yield return Finish("hill", hill.Finished + 1);
        yield return WaitFor(() => island.IsGreen, 5f, "the last cone");
        var began = Time.time;
        Assert.IsTrue(Story.Instance.Music.IsPerforming, "The music should begin with the last cone");
        yield return Seconds(2.2f);
        Assert.IsTrue(Story.Instance.InScene, "The camera should be there before the green");
        Assert.AreEqual(0f, main.volume, "The main tune should be silent, so that the two don't clash");
        yield return WaitFor(() => !Growth.IsBusy, 12f, "the green to get everywhere");
        Assert.AreEqual(9.41f, Time.time - began, .5f, "The big chord comes after 9.41 s, see Art/green_music.py");
        yield return WaitFor(() => !Story.Instance.Music.IsPerforming, 25f, "the music to die away");
        var ended = Time.time;
        yield return WaitFor(() => main.volume > 0f, 20f, "the main tune to come back");
        Assert.AreEqual(12f, Time.time - ended, .5f, "There should be some peace and quiet first");
        yield return Seconds(3f);
        Assert.That(main.volume, Is.InRange(.3f, .7f), "It should come back slowly");
        yield return Seconds(4f);
        Assert.Greater(main.volume, 0f);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator TinyHillCanBeFinished()
    {
        yield return Finish("hill");
        Assert.IsTrue(Quest("hill").IsDone);
        Assert.AreEqual(1, GameWorld.GetPlayer<Items>().Beetles);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator MountainCanBeFinished()
    {
        yield return Finish("mountain");
        Assert.IsTrue(Quest("mountain").IsDone);
        Assert.IsTrue(Story.Instance.Knows("knows the truth"));
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator FrostEndsInSpring()
    {
        yield return Finish("frost");
        Assert.IsTrue(Quest("frost").IsDone);
        Assert.AreEqual(Mood.Kind.Spring, Story.Instance.Mood.Current);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator EverybodyGoesHome()
    {
        var homes = new[] {(Cast.Bo, "Island_1"), (Cast.Saga, "Island_2"), (Cast.Tuva, "Island_3"), (Cast.Ture, "Island_4")};
        yield return Finish("afterwards");
        Assert.IsTrue(Quest("afterwards").IsDone);
        var islands = UnityEngine.Object.FindObjectsByType<global::Island>();
        foreach (var (friend, home) in homes)
        {
            var island = islands.First(i => i.name == home).islandMesh.bounds;
            var place = friend.Body.transform.position;
            Assert.IsTrue(Mathf.Abs(place.x - island.center.x) < island.extents.x && Mathf.Abs(place.z - island.center.z) < island.extents.z,
                $"{friend.Name} should be on {home}, but is at {place}");
        }

        yield return null;
        foreach (var id in new[] {"pine", "violet", "race", "stars"}) Assert.IsTrue(Quest(id).IsVisible, $"{id} should be open now");
        Assert.IsFalse(Quest("kite").IsVisible, "The present is still a secret");
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator GiantPineCanBeFelled()
    {
        yield return Finish("afterwards");
        yield return Finish("pine");
        Assert.IsTrue(Quest("pine").IsDone);
        Assert.IsTrue(Story.Instance.Knows("kite frame"));
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator VioletTreeGrows()
    {
        yield return Finish("afterwards");
        yield return Finish("violet");
        Assert.IsTrue(Quest("violet").IsDone);
        Assert.AreEqual(1, Story.Instance.transform.Cast<Transform>().Count(thing => thing.name == "VioletTree"));
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator GreatRaceCanBeWon()
    {
        yield return Finish("afterwards");
        yield return Finish("race");
        Assert.IsTrue(Quest("race").IsDone);
        Assert.IsTrue(Cast.Friends.All(friend => friend.Body.gameObject.activeSelf), "Everybody should be back home after the race");
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator StarsCanBeCaught()
    {
        yield return Finish("afterwards");
        yield return Finish("stars");
        Assert.IsTrue(Quest("stars").IsDone);
        Assert.AreEqual(Mood.Kind.Spring, Story.Instance.Mood.Current);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator KiteCanBeFlown()
    {
        Assert.IsFalse(Story.Instance.CanFly, "Nobody has given the kite away yet");
        yield return Finish("afterwards");
        yield return Finish("kite");
        Assert.IsTrue(Quest("kite").IsDone);
        Assert.IsTrue(Story.Instance.CanFly);
    }

    /// Whatever stands on the snow has to be there before the haze lets anybody see it.
    [UnityTest, Timeout(300000)]
    public IEnumerator NothingAppearsWhileFlying()
    {
        // Spring takes a while to get here.
        yield return Seconds(8f);
        yield return BecomeBall();
        var known = new System.Collections.Generic.HashSet<Unity.Entities.Entity>();
        var closest = float.MaxValue;
        var come = 0;
        MoveBall(new float3(-60f, 60f, 100f), new float3(16f, 0f, 9f), 1f);
        for (var (start, end) = (Time.time + 1f, Time.time + 10f); Time.time < end;)
        {
            // The first second is for loading the world where the flight begins.
            var first = Time.time < start;
            using (var query = Entities.CreateEntityQuery(typeof(AfterTheFire.WildTree), typeof(Unity.Transforms.LocalTransform)))
            using (var trees = query.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (var tree in trees)
                {
                    if (!known.Add(tree) || first) continue;
                    come++;
                    var place = Entities.GetComponentData<Unity.Transforms.LocalTransform>(tree).Position;
                    closest = math.min(closest, math.distance(place.xz, Position.xz));
                }

            Press((ref PlayerInput i) =>
            {
                i.Move = new float2(.87f, .49f);
                i.Jump = true;
            });
            yield return null;
        }

        var sight = Story.Streaming.Sight;
        Debug.Log($"TEST flying: {come} new trees, the closest {closest:0} m away, and one can see {sight:0} m");
        Assert.IsTrue(Kite.IsFlying, $"They should still be in the air, not at {Position}");
        Assert.Greater(sight, 150f, "The air should be clear in spring");
        Assert.Greater(come, 0, "There should be more trees further on");
        Assert.Greater(closest, sight - 5f);
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator GameIsSavedAndContinued()
    {
        Assert.AreEqual(8, Quest("hill").Finished, "The quest should continue where it was");
        Assert.IsTrue(Story.Instance.CanThrow, "Skills learned earlier should be kept");
        Give((ref Items i) => i.Logs = 5);
        yield return BecomeBall();
        MoveBall(OnSnow(), new float3(9f, 0f, 0f), 1.5f);
        yield return Seconds(1.5f);
        var place = Position;
        Story.Instance.SaveNow();
        SaveGame.Finish();

        SaveGame.Load();
        Assert.AreEqual(7u, SaveGame.Loaded.seed);
        Assert.AreEqual(5, SaveGame.Loaded.logs);
        Assert.AreEqual(8, SaveGame.Loaded.StepsFinished("hill"));
        Assert.Less(math.distance(place, SaveGame.Loaded.position), .5f);

        // The snow comes back in the shape it had.
        var streaming = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<WorldStreamingSystem>();
        var before = streaming.CollectTracks().ToDictionary(t => t.Key, t => t.Value);
        Assert.Greater(before.Count, 0, "The ball should have left tracks");
        SaveGame.RestoreSnow(streaming);
        var after = streaming.CollectTracks();
        foreach (var (tile, track) in before)
        {
            Assert.IsTrue(after.ContainsKey(tile), $"Tile {tile} should be saved");
            for (var i = 0; i < track.Length; i += 97) Assert.AreEqual(track[i], after[tile][i], .01f);
        }
    }

    [UnityTest, Timeout(300000)]
    public IEnumerator EveryFriendCanBeReached([ValueSource(nameof(Friends))] string name)
    {
        yield return ClimbTo(name, Cast.Find(name).Body.transform.position, name == "Ture" ? 90f : 60f);
    }

    /// There is a path up Mt. Winter, with jumps in it. Going straight for the top shouldn't get anybody there.
    [UnityTest, Timeout(300000)]
    public IEnumerator MountainNeedsThePath([Values(0f, 90f, 180f, 270f)] float side)
    {
        var top = Cast.Ture.Body.transform.position;
        var highest = 0f;
        for (var i = 0; i < 3; i++)
        {
            var way = Quaternion.Euler(0f, side + i * 30f, 0f) * Vector3.forward;
            yield return ClimbStraightTo(top, top + way * 75f, 14f, height => highest = Mathf.Max(highest, height));
        }

        Debug.Log($"TEST straight up Mt. Winter from {side}: {highest:0} m");
        Assert.Less(highest, 40f, "Nobody should get up there without the path");
    }

    /// What the friends have built is solid, so it has to stand beside the way up.
    [UnityTest, Timeout(300000)]
    public IEnumerator HousesDontBlockTheWay([Values("Bo", "Tuva", "Ture")] string name)
    {
        yield return ClimbTo(name, Cast.Find(name).Body.transform.position, name == "Ture" ? 90f : 60f);
    }

    private static readonly string[] Friends = {"Maj", "Bo", "Saga", "Tuva", "Ture"};

    [UnityTest, Timeout(100000)]
    public IEnumerator StartingOverGivesANewGame()
    {
        yield return BecomeBall();
        MoveBall(OnSnow(), new float3(9f, 0f, 0f), 1.5f);
        yield return Seconds(1f);
        var old = Story.Instance;
        Journal.Restart();
        yield return WaitFor(() => !old && GameWorld.IsAlive && Story.Instance && Story.Instance.IsReady, 15f, "a new game");
        Assert.AreEqual(0, Quest("hill").Finished, "The quests should begin again");
        Assert.IsFalse(Story.Instance.CanThrow, "Skills should have to be learned again");
        Assert.IsNull(SaveGame.Loaded);

        // The new world works like the old one.
        yield return Finish("home", 3);
        Assert.GreaterOrEqual(Quest("home").Finished, 3);
    }

    [UnityTest, Timeout(60000)]
    public IEnumerator EveryLineFitsInTheBox()
    {
        yield return null;
        var problems = System.IO.Directory.GetFiles("Assets/Story/Chapters", "*.cs").Append("Assets/Story/Scripts/IceStorm.cs")
            .SelectMany(System.IO.File.ReadAllLines)
            .SelectMany(line => System.Text.RegularExpressions.Regex.Matches(line, "\"((?:[^\"\\\\]|\\\\.)*)\"")
                .Select(match => match.Groups[1].Value))
            .Select(text => Dialogue.Split(text).words).Where(words => words.Length > Dialogue.MaxLetters).ToArray();
        Assert.IsEmpty(problems, "Too long: " + string.Join("\n", problems));
    }
}

public class SaveGameTests
{
    /// The step numbers moved when the quests about snowbanks were replaced.
    [TestCase("carpenter", 6, 6)]
    [TestCase("carpenter", 9, 9)]
    [TestCase("carpenter", 11, 12)]
    [TestCase("carpenter", 13, 15)]
    [TestCase("mountain", 5, 5)]
    [TestCase("mountain", 7, 6)]
    [TestCase("mountain", 9, 7)]
    [TestCase("hill", 9, 9)]
    public void OldSavedGamesGoOn(string quest, int before, int after)
    {
        var folder = System.IO.Path.GetFullPath("Temp/TestOldSave");
        System.IO.Directory.CreateDirectory(folder);
        SaveGame.Folder = folder;
        var file = System.IO.Path.Combine(folder, "story.json");
        try
        {
            System.IO.File.WriteAllText(file, JsonUtility.ToJson(new SaveGame
                {version = 2, quests = new[] {new SaveGame.QuestState {id = quest, finished = before}}}));
            SaveGame.Load();
            Assert.IsNotNull(SaveGame.Loaded, "The old game should be read");
            Assert.AreEqual(after, SaveGame.Loaded.StepsFinished(quest));
        }
        finally
        {
            System.IO.File.Delete(file);
            SaveGame.Load();
            ForgetSaveFolder();
        }
    }
}
