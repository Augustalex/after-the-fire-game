using AfterTheFire;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

/// Coarse snow around the tiles that are loaded, so that nobody sees the world end when the air is clear.
/// It has the same hills as the real snow, but there is no way to get there: the real snow is always loaded first.
public class FarSnow : MonoBehaviour
{
    /// In tiles from the middle.
    private const int Reach = 46;
    private const int Side = Reach * 2 + 2;

    /// Hides the seam. The hills between two corners can be a bit lower than the real ones.
    private const float Sink = .35f;

    /// Covers the ice, which would look like dark holes from far away.
    private const float Lowest = SnowField.Floor + .15f;

    private NativeArray<SnowVertex> _vertices;
    private Mesh _mesh;
    private int2 _center = int.MaxValue;

    [BurstCompile]
    private struct ShapeJob : IJobParallelFor
    {
        public int2 Center;
        public SnowSettings Settings;
        [WriteOnly] public NativeArray<SnowVertex> Vertices;

        public void Execute(int i)
        {
            var corner = new int2(i % Side, i / Side) - Reach;
            var spot = (float2) (Center + corner) * SnowField.TileSize;
            var slope = new float2(HeightAt(spot + new float2(1f, 0f)) - HeightAt(spot - new float2(1f, 0f)),
                HeightAt(spot + new float2(0f, 1f)) - HeightAt(spot - new float2(0f, 1f)));
            Vertices[i] = new SnowVertex
            {
                Position = new float3(corner.x * SnowField.TileSize, math.max(HeightAt(spot) - Sink, Lowest),
                    corner.y * SnowField.TileSize),
                Normal = math.normalize(new float3(-slope.x, 2f, -slope.y))
            };
        }

        private float HeightAt(float2 spot) => SnowMath.GroundHeight(spot, Settings);
    }

    public static void Create(Transform parent, Material snow, int viewDistance)
    {
        var far = new GameObject("Far snow").AddComponent<FarSnow>();
        far.transform.SetParent(parent);
        far._mesh = CreateMesh(viewDistance);
        far._vertices = new NativeArray<SnowVertex>(Side * Side, Allocator.Persistent);
        far.gameObject.AddComponent<MeshFilter>().sharedMesh = far._mesh;
        var look = far.gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterial = snow;
        look.shadowCastingMode = ShadowCastingMode.Off;
    }

    /// Squares as big as the tiles, with a hole where the real ones are.
    private static Mesh CreateMesh(int viewDistance)
    {
        var indices = new NativeList<ushort>(Side * Side * 6, Allocator.Temp);
        for (var z = 0; z < Side - 1; z++)
        for (var x = 0; x < Side - 1; x++)
        {
            if (math.cmax(math.abs(new int2(x, z) - Reach)) <= viewDistance) continue;
            var i = z * Side + x;
            indices.Add((ushort) i);
            indices.Add((ushort) (i + Side));
            indices.Add((ushort) (i + 1));
            indices.Add((ushort) (i + 1));
            indices.Add((ushort) (i + Side));
            indices.Add((ushort) (i + Side + 1));
        }

        var mesh = new Mesh {name = "Far snow", hideFlags = HideFlags.DontSave};
        mesh.MarkDynamic();
        mesh.SetVertexBufferParams(Side * Side, SnowVertex.Layout);
        mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
        mesh.SetIndexBufferData(indices.AsArray(), 0, 0, indices.Length);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(Side * SnowField.TileSize, 120f, Side * SnowField.TileSize));
        return mesh;
    }

    /// Follows whatever the real snow is loaded around.
    private void LateUpdate()
    {
        if (!GameWorld.IsAlive) return;
        var center = SnowField.Tile(Story.LoadedAround.xz);
        if (math.all(center == _center)) return;
        _center = center;
        new ShapeJob {Center = center, Settings = Story.Instance.SnowSettings, Vertices = _vertices}
            .Schedule(_vertices.Length, 256).Complete();
        _mesh.SetVertexBufferData(_vertices, 0, 0, _vertices.Length, 0, SnowMesh.Fast);
        transform.position = new Vector3(center.x, 0f, center.y) * SnowField.TileSize;
    }

    private void OnDestroy()
    {
        if (_vertices.IsCreated) _vertices.Dispose();
        Destroy(_mesh);
    }
}
