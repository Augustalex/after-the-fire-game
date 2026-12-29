using System.Collections.Generic;
using AfterTheFire;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

/// All the snow in the world as it lies untouched, with a hole wherever the real tiles are drawn. It never moves, and its hills
/// are the same as the real ones, so nobody sees where one becomes the other, not even from up in the air.
public class FarSnow : MonoBehaviour
{
    private const int TilesPerPiece = 10;
    private const int SquaresPerTile = 4;
    private const int Side = TilesPerPiece * SquaresPerTile + 1;
    private const float Spacing = SnowField.TileSize / SquaresPerTile;
    private const float PieceSize = SnowField.TileSize * TilesPerPiece;

    /// Pieces from the middle of the world to beyond the last snow.
    private const int Reach = 6;

    /// The hills between two corners can be a bit lower than the real ones, so it lies a bit deeper.
    private const float Sink = .08f;

    /// Snow closer than this to the ice would flicker through it.
    private const float BareIce = .04f;

    private class Piece
    {
        public Mesh Mesh;
        public bool Changed;
    }

    private readonly Dictionary<int2, Piece> _pieces = new();
    private readonly HashSet<int2> _holes = new();
    private readonly List<int2> _gone = new();
    private int _version = -1;

    [BurstCompile]
    private struct HillsJob : IJobParallelFor
    {
        public SnowSettings Settings;
        [WriteOnly] public NativeArray<SnowVertex> Vertices;

        public void Execute(int i)
        {
            const float near = .5f;
            var piece = i / (Side * Side);
            i -= piece * Side * Side;
            var corner = new float2(i % Side, i / Side) * Spacing;
            var spot = (float2) PieceAt(piece) * PieceSize + corner;
            var slope = new float2(HeightAt(spot + new float2(near, 0f)) - HeightAt(spot - new float2(near, 0f)),
                HeightAt(spot + new float2(0f, near)) - HeightAt(spot - new float2(0f, near)));
            var height = HeightAt(spot) - Sink;
            if (height < SnowField.Floor + BareIce) height -= BareIce * 6f;
            Vertices[piece * Side * Side + i] = new SnowVertex
            {
                Position = new float3(corner.x, height, corner.y),
                Normal = math.normalize(new float3(-slope.x, 2f * near, -slope.y))
            };
        }

        private float HeightAt(float2 spot) => SnowMath.GroundHeight(spot, Settings);
    }

    private static int2 PieceAt(int i) => new int2(i % (Reach * 2), i / (Reach * 2)) - Reach;

    public static void Create(Transform parent, Material snow)
    {
        var far = new GameObject("Far snow").AddComponent<FarSnow>();
        far.transform.SetParent(parent);
        far.Build(snow);
    }

    private void Build(Material snow)
    {
        const int count = Reach * Reach * 4;
        const int corners = Side * Side;
        using var vertices = new NativeArray<SnowVertex>(count * corners, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        new HillsJob {Settings = Story.Instance.SnowSettings, Vertices = vertices}.Schedule(vertices.Length, 256).Complete();
        for (var i = 0; i < count; i++)
        {
            var piece = vertices.GetSubArray(i * corners, corners);
            if (!HasSnow(piece)) continue;
            var mesh = new Mesh {name = "Far snow", hideFlags = HideFlags.DontSave};
            mesh.SetVertexBufferParams(corners, SnowVertex.Layout);
            mesh.SetVertexBufferData(piece, 0, 0, corners, 0, SnowMesh.Fast);
            mesh.SetIndexBufferParams((Side - 1) * (Side - 1) * 6, IndexFormat.UInt16);
            mesh.bounds = new Bounds(new Vector3(PieceSize / 2f, 0f, PieceSize / 2f), new Vector3(PieceSize, 120f, PieceSize));
            Place(mesh, PieceAt(i), snow);
        }
    }

    private static bool HasSnow(NativeArray<SnowVertex> piece)
    {
        foreach (var vertex in piece)
            if (vertex.Position.y > SnowField.Floor)
                return true;
        return false;
    }

    private void Place(Mesh mesh, int2 at, Material snow)
    {
        var part = new GameObject("Piece");
        part.transform.SetParent(transform);
        part.transform.position = new Vector3(at.x, 0f, at.y) * PieceSize;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var look = part.AddComponent<MeshRenderer>();
        look.sharedMaterial = snow;
        look.shadowCastingMode = ShadowCastingMode.Off;
        _pieces[at] = new Piece {Mesh = mesh, Changed = true};
    }

    /// Runs after tiles have come or gone, and before anything is drawn.
    private void LateUpdate()
    {
        if (!GameWorld.IsAlive || Story.Streaming.TilesVersion == _version) return;
        _version = Story.Streaming.TilesVersion;
        foreach (var tile in Story.Streaming.Tiles)
            if (_holes.Add(tile))
                Change(tile);

        _gone.Clear();
        foreach (var tile in _holes)
            if (!Story.Streaming.HasTile(tile))
                _gone.Add(tile);
        foreach (var tile in _gone)
        {
            _holes.Remove(tile);
            Change(tile);
        }

        foreach (var (at, piece) in _pieces)
            if (piece.Changed)
                Cut(at, piece);
    }

    private void Change(int2 tile)
    {
        if (_pieces.TryGetValue((int2) math.floor((float2) tile / TilesPerPiece), out var piece)) piece.Changed = true;
    }

    /// Draws every tile of a piece except those where the real snow is.
    private void Cut(int2 at, Piece piece)
    {
        piece.Changed = false;
        using var indices = new NativeArray<ushort>((Side - 1) * (Side - 1) * 6, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
        var writable = indices;
        var count = 0;
        for (var tz = 0; tz < TilesPerPiece; tz++)
        for (var tx = 0; tx < TilesPerPiece; tx++)
        {
            if (_holes.Contains(at * TilesPerPiece + new int2(tx, tz))) continue;
            for (var z = tz * SquaresPerTile; z < (tz + 1) * SquaresPerTile; z++)
            for (var x = tx * SquaresPerTile; x < (tx + 1) * SquaresPerTile; x++)
            {
                var i = z * Side + x;
                writable[count++] = (ushort) i;
                writable[count++] = (ushort) (i + Side);
                writable[count++] = (ushort) (i + Side + 1);
                writable[count++] = (ushort) i;
                writable[count++] = (ushort) (i + Side + 1);
                writable[count++] = (ushort) (i + 1);
            }
        }

        if (count > 0) piece.Mesh.SetIndexBufferData(indices, 0, 0, count, SnowMesh.Fast);
        piece.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, count) {bounds = piece.Mesh.bounds}, SnowMesh.Fast);
    }

    private void OnDestroy()
    {
        foreach (var piece in _pieces.Values) Destroy(piece.Mesh);
    }
}
