using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using AfterTheFire;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

/// What is kept between sessions: how far each quest is, the state of the islands, and the shape of the snow.
[Serializable]
public class SaveGame
{
    private const int CurrentVersion = 3;

    [Serializable]
    public class QuestState
    {
        public string id;
        public int finished;
    }

    [Serializable]
    public class IslandRecord
    {
        public string name;
        public int treesPlanted;
        public DeadTreeState[] trees;
    }

    public int version = CurrentVersion;
    public uint seed;
    public Vector3 position;
    public int pineCones;
    public int beetles;
    public int logs;
    public int beetlesInPot;
    public string shownQuest;
    public QuestState[] quests = Array.Empty<QuestState>();
    public IslandRecord[] islands = Array.Empty<IslandRecord>();
    public Vector3[] plantedTrees = Array.Empty<Vector3>();

    /// The game that is being continued, or null for a new one.
    public static SaveGame Loaded { get; private set; }

    /// Seed of the world that is being played.
    public static uint Seed { get; set; }

    private static Task _writing = Task.CompletedTask;
    private static bool _forget;

#if UNITY_EDITOR
    /// Lets tests keep away from the real saved game. Survives entering play mode.
    public static string Folder
    {
        get => UnityEditor.SessionState.GetString("After the Fire save folder", Application.persistentDataPath);
        set => UnityEditor.SessionState.SetString("After the Fire save folder", value);
    }
#else
    /// A benchmark always plays a new game, and leaves the player's own saved game alone.
    private static readonly string Folder =
        System.Environment.GetEnvironmentVariable("ATF_BENCHMARK") is {Length: > 0} folder
            ? folder
            : Application.persistentDataPath;
#endif

    private static string StoryPath => Path.Combine(Folder, "story.json");
    private static string SnowPath => Path.Combine(Folder, "snow.bin");

    public int StepsFinished(string quest) => quests.FirstOrDefault(q => q.id == quest)?.finished ?? 0;

    // ---- Reading --------------------------------------------------------------------------------

    public static void Load()
    {
        Loaded = null;
        _forget = false;
        if (!File.Exists(StoryPath)) return;
        try
        {
            var saved = JsonUtility.FromJson<SaveGame>(File.ReadAllText(StoryPath));
            if (saved is {version: 2}) saved.UpgradeFrom2();
            if (saved is {version: CurrentVersion}) Loaded = saved;
            else Debug.LogWarning("The saved game is from another version, so a new game starts.");
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"The saved game can't be read, so a new game starts. {problem.Message}");
        }
    }

    /// Some quests have got other steps since version 2.
    private void UpgradeFrom2()
    {
        version = 3;
        foreach (var quest in quests)
            quest.finished = quest.id switch
            {
                "carpenter" when quest.finished >= 12 => quest.finished + 2,
                "carpenter" when quest.finished >= 10 => quest.finished + 1,
                "mountain" when quest.finished >= 8 => quest.finished - 2,
                "mountain" when quest.finished >= 6 => 6,
                _ => quest.finished
            };
    }

    public static void RestoreSnow(WorldStreamingSystem world)
    {
        world.ClearTracks();
        if (Loaded == null || !File.Exists(SnowPath)) return;
        try
        {
            using var reader = new BinaryReader(new GZipStream(File.OpenRead(SnowPath), CompressionMode.Decompress));
            var tiles = reader.ReadInt32();
            for (var i = 0; i < tiles; i++)
            {
                var tile = new int2(reader.ReadInt32(), reader.ReadInt32());
                var track = new ushort[reader.ReadInt32()];
                for (var k = 0; k < track.Length; k++) track[k] = reader.ReadUInt16();
                world.RestoreTrack(tile, track);
            }
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"The saved tracks can't be read, so the snow is fresh. {problem.Message}");
        }
    }

    public void RestoreWorld(IEnumerable<global::Island> views)
    {
        var entities = GameWorld.Entities;
        foreach (var view in views)
        {
            var record = islands.FirstOrDefault(i => i.name == view.name);
            if (record == null) continue;
            var island = view.State;
            island.TreesPlanted = record.treesPlanted;
            for (var i = 0; i < Mathf.Min(record.trees.Length, view.trees.Count); i++)
            {
                if (record.trees[i] == DeadTreeState.Burning) continue;
                island.TreesExtinguished++;
                var entity = view.trees[i].Entity;
                view.trees[i].PutOut();
                if (record.trees[i] == DeadTreeState.Felled)
                {
                    // WorldPresenter removes the model of a tree that is gone.
                    entities.DestroyEntity(entity);
                    continue;
                }

                var tree = entities.GetComponentData<AfterTheFire.DeadTree>(entity);
                tree.State = record.trees[i];
                entities.SetComponentData(entity, tree);
            }

            entities.SetComponentData(view.Entity, island);
        }

        GameWorld.SetPlayer(new AfterTheFire.Inventory {PineCones = pineCones, Beetles = beetles, Logs = logs});
        GameManager.Instance.playerInventory.Refresh();
        Pot.Instance.Restore(beetlesInPot);
        var planter = UnityEngine.Object.FindFirstObjectByType<TreePlanter>();
        foreach (var tree in plantedTrees) planter.ShowPlanted(tree);

        // Everything has already grown.
        foreach (var view in views)
        {
            var island = view.State;
            if (island.TreesExtinguished < island.TreesTotal) continue;
            view.ShowFertile();
            if (island.TreesPlanted >= island.TreesNeeded) view.ShowGreen(plantedTrees);
        }
    }

    // ---- Writing --------------------------------------------------------------------------------

    public static void Write(Story story, IEnumerable<global::Island> views)
    {
        if (_forget) return;
        var entities = GameWorld.Entities;
        var inventory = GameWorld.GetPlayer<AfterTheFire.Inventory>();

        // Things that still lie around would be gone, so they go in the bag.
        using var lying = entities.CreateEntityQuery(typeof(Item), typeof(LocalTransform))
            .ToComponentDataArray<Item>(Unity.Collections.Allocator.Temp);
        using var falling = entities.CreateEntityQuery(typeof(AfterTheFire.DeadTree))
            .ToComponentDataArray<AfterTheFire.DeadTree>(Unity.Collections.Allocator.Temp);
        var save = new SaveGame
        {
            seed = Seed, position = GameWorld.GetPlayer<LocalTransform>().Position,
            pineCones = inventory.PineCones + lying.Count(item => item.Kind == ItemKind.PineCone && !item.Collected),
            logs = inventory.Logs + lying.Count(item => item.Kind == ItemKind.Log && !item.Collected) +
                   falling.Count(tree => tree.IsFalling) * SwaySystem.LogsPerTree,
            beetles = inventory.Beetles, beetlesInPot = Pot.Instance.Beetles, shownQuest = story.Shown?.Id,
            quests = story.Quests.Select(q => new QuestState {id = q.Id, finished = q.Finished}).ToArray(),
            islands = views.Select(Record).ToArray(),
            plantedTrees = UnityEngine.Object.FindFirstObjectByType<TreePlanter>().Planted.ToArray()
        };
        var json = JsonUtility.ToJson(save);
        var world = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<WorldStreamingSystem>();
        var tracks = new Dictionary<int2, ushort[]>(world.CollectTracks());

        // Paths come from Unity, which only answers on the main thread.
        var (storyPath, snowPath) = (StoryPath, SnowPath);
        _writing = _writing.ContinueWith(_ =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storyPath)!);
            Replace(snowPath, file => WriteSnow(file, tracks));
            Replace(storyPath, file =>
            {
                using var writer = new StreamWriter(file);
                writer.Write(json);
            });
        }).ContinueWith(task => Debug.LogWarning($"Couldn't save the game: {task.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted).ContinueWith(_ => { });
    }

    /// Waits until everything is on disk.
    public static void Finish() => _writing.Wait();

    /// Starts over from nothing.
    public static void Delete()
    {
        Finish();
        _forget = true;
        Loaded = null;
        File.Delete(StoryPath);
        File.Delete(SnowPath);
    }

    private static IslandRecord Record(global::Island view) => new()
    {
        name = view.name, treesPlanted = view.State.TreesPlanted,
        trees = view.trees.Select(tree => tree && GameWorld.Entities.Exists(tree.Entity)
            ? GameWorld.Entities.GetComponentData<AfterTheFire.DeadTree>(tree.Entity).State
            : DeadTreeState.Felled).ToArray()
    };

    private static void WriteSnow(Stream file, Dictionary<int2, ushort[]> tracks)
    {
        using var writer = new BinaryWriter(new GZipStream(file, System.IO.Compression.CompressionLevel.Fastest));
        writer.Write(tracks.Count);
        foreach (var (tile, track) in tracks)
        {
            writer.Write(tile.x);
            writer.Write(tile.y);
            writer.Write(track.Length);
            foreach (var value in track) writer.Write(value);
        }
    }

    /// A crash while writing leaves the old file alone.
    private static void Replace(string path, Action<Stream> write)
    {
        var fresh = path + ".new";
        using (var file = File.Create(fresh)) write(file);
        if (File.Exists(path)) File.Replace(fresh, path, null);
        else File.Move(fresh, path);
    }
}
