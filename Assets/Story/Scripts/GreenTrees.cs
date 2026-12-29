using System.Linq;
using AfterTheFire;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

/// Hangs pine cones in the trees that still have one to give, so that it shows where they come from.
public class GreenTrees : MonoBehaviour
{
    private const float Reach = 45f;
    private const int Cones = 4;
    private const float Size = .75f;

    /// What a cone looks like.
    public static GameObject Cone { get; private set; }

    private Transform[] _cones;
    private Vector3 _size;
    private float _next;

    public static void Create(GameObject cone)
    {
        Cone = cone;
        var trees = new GameObject("Pine cones in the trees").AddComponent<GreenTrees>();
        trees._cones = Enumerable.Range(0, 48).Select(_ => trees.Hang(cone)).ToArray();
    }

    private Transform Hang(GameObject source)
    {
        var look = source.GetComponentInChildren<MeshRenderer>();
        var cone = new GameObject("Cone").transform;
        cone.SetParent(transform);
        cone.gameObject.AddComponent<MeshFilter>().sharedMesh = look.GetComponent<MeshFilter>().sharedMesh;
        cone.gameObject.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
        _size = look.transform.lossyScale * Size;
        cone.gameObject.SetActive(false);
        return cone;
    }

    private static bool IsRipe(in AfterTheFire.WildTree tree) =>
        World.DefaultGameObjectInjectionWorld.Time.ElapsedTime - tree.HarvestedAt > BallCollisionSystem.HarvestSeconds;

    private static (Vector3 place, Quaternion turn)[] Ripe(Vector3 from, float reach)
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(AfterTheFire.WildTree), typeof(LocalTransform));
        using var trees = query.ToComponentDataArray<AfterTheFire.WildTree>(Allocator.Temp);
        using var places = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        return Enumerable.Range(0, trees.Length)
            .Where(i => ((Vector3) places[i].Position - from).sqrMagnitude < reach * reach && IsRipe(trees[i]))
            .Select(i => ((Vector3) places[i].Position, (Quaternion) places[i].Rotation))
            .OrderBy(tree => (tree.Item1 - from).sqrMagnitude).ToArray();
    }

    /// Where to go for a pine cone: one that has fallen, or else the closest tree that still has one.
    public static Vector3? NearestCone(Vector3 from) => Fallen(from) ?? Nearest(from);

    /// A pine cone that lies on the ground nearby.
    public static Vector3? Fallen(Vector3 from)
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(Item), typeof(LocalTransform));
        using var items = query.ToComponentDataArray<Item>(Allocator.Temp);
        using var places = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        return Enumerable.Range(0, items.Length).Where(i => items[i].Kind == ItemKind.PineCone && !items[i].Collected)
            .Select(i => (Vector3) places[i].Position).Where(place => (place - from).magnitude < 30f)
            .OrderBy(place => (place - from).sqrMagnitude).Select(place => (Vector3?) place + Vector3.up).FirstOrDefault();
    }

    /// Where the closest tree with a pine cone stands.
    public static Vector3? Nearest(Vector3 from) =>
        Ripe(from, 200f).Select(tree => (Vector3?) tree.place + Vector3.up * 4.5f).FirstOrDefault();

    private void Update()
    {
        if (!GameWorld.IsAlive || (_next -= Time.deltaTime) > 0f) return;
        _next = .1f;
        var i = 0;
        Vector3 player = GameWorld.GetPlayer<LocalTransform>().Position;
        var ripe = Ripe(player, Reach);

        // They grow as the player comes closer, so that none of them appears or disappears.
        var trees = _cones.Length / Cones;
        var end = ripe.Length > trees ? (ripe[trees].place - player).magnitude : Reach;
        foreach (var (place, turn) in ripe.Take(trees))
            for (var k = 0; k < Cones; k++, i++)
            {
                _cones[i].localScale = _size * Mathf.Clamp01((end - (place - player).magnitude) / 8f);
                var way = turn * Quaternion.Euler(0f, k * 97f, 0f) * Vector3.forward;
                _cones[i].SetPositionAndRotation(place + way * (.6f + .15f * (k % 2)) + Vector3.up * (3f + .5f * k),
                    Quaternion.Euler(170f, k * 70f, 12f));
                _cones[i].gameObject.SetActive(true);
            }

        for (; i < _cones.Length; i++) _cones[i].gameObject.SetActive(false);
    }
}
