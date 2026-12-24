using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Collider = Unity.Physics.Collider;
using Mesh = UnityEngine.Mesh;

namespace AfterTheFire
{
    [StructLayout(LayoutKind.Sequential)]
    public struct SnowVertex
    {
        public float3 Position;
        public float3 Normal;

        /// x is how packed the snow is, y how deep it lies below untouched snow.
        public float2 State;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };
    }

    public static class SnowMesh
    {
        /// Vertices along one side of a tile. The last row is the first row of the next tile.
        public const int Side = SnowField.CellsPerTile + 1;
        public const int VertexCount = Side * Side;
        public const int IndexCount = (Side - 1) * (Side - 1) * 6;

        public const MeshUpdateFlags Fast = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
                                            MeshUpdateFlags.DontResetBoneBounds;

        /// Bounds that hold however the snow is dug or piled, so they never need recalculating.
        public static readonly Bounds Bounds = new Bounds(
            new Vector3(SnowField.TileSize / 2f, 10f, SnowField.TileSize / 2f),
            new Vector3(SnowField.TileSize, 60f, SnowField.TileSize));

        public static Mesh Create(NativeArray<ushort> indices)
        {
            var mesh = new Mesh {name = "Snow tile", hideFlags = HideFlags.DontSave};
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(VertexCount, SnowVertex.Layout);
            mesh.SetIndexBufferParams(IndexCount, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Fast);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length) {bounds = Bounds}, Fast);
            mesh.bounds = Bounds;
            return mesh;
        }

        public static NativeArray<ushort> CreateIndices(Allocator allocator)
        {
            var indices = new NativeArray<ushort>(IndexCount, allocator);
            var i = 0;
            for (var z = 0; z < Side - 1; z++)
            for (var x = 0; x < Side - 1; x++)
            {
                var corner = z * Side + x;
                indices[i++] = (ushort) corner;
                indices[i++] = (ushort) (corner + Side);
                indices[i++] = (ushort) (corner + Side + 1);
                indices[i++] = (ushort) corner;
                indices[i++] = (ushort) (corner + Side + 1);
                indices[i++] = (ushort) (corner + 1);
            }

            return indices;
        }
    }

    /// Fills the grid with fresh snow, one tile per index.
    [BurstCompile]
    public struct FillTilesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int2> Tiles;
        public SnowSettings Settings;
        [NativeDisableParallelForRestriction] public NativeArray<float> Height;
        [NativeDisableParallelForRestriction] public NativeArray<float> Base;
        [NativeDisableParallelForRestriction] public NativeArray<float> Packed;

        public void Execute(int tile)
        {
            var corner = Tiles[tile] * SnowField.CellsPerTile;
            for (var z = 0; z < SnowField.CellsPerTile; z++)
            for (var x = 0; x < SnowField.CellsPerTile; x++)
            {
                var vertex = corner + new int2(x, z);
                var i = SnowField.Index(vertex);
                Height[i] = Base[i] = SnowMath.GroundHeight(SnowField.World(vertex), Settings);
                Packed[i] = 0f;
            }
        }
    }

    [BurstCompile]
    public struct BuildVerticesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int2> Tiles;
        [ReadOnly] public SnowField Field;
        [NativeDisableParallelForRestriction] [WriteOnly] public NativeArray<SnowVertex> Vertices;

        public void Execute(int tile)
        {
            var corner = Tiles[tile] * SnowField.CellsPerTile;
            for (var z = 0; z < SnowMesh.Side; z++)
            for (var x = 0; x < SnowMesh.Side; x++)
            {
                var vertex = corner + new int2(x, z);
                var i = SnowField.Index(vertex);
                Vertices[tile * SnowMesh.VertexCount + z * SnowMesh.Side + x] = new SnowVertex
                {
                    Position = new float3(x * SnowField.Spacing, Field.Height[i], z * SnowField.Spacing),
                    Normal = Field.ReliefNormalAt(vertex),
                    State = new float2(Field.Packed[i], Field.Base[i] - Field.Height[i])
                };
            }
        }
    }

    [BurstCompile]
    public struct BuildCollidersJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int2> Tiles;
        [ReadOnly] public SnowField Field;
        public NativeArray<Unity.Entities.BlobAssetReference<Collider>> Colliders;

        public void Execute(int tile) => Colliders[tile] = SnowTiles.CreateCollider(Field, Tiles[tile]);
    }
}
