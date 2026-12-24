using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics;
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
        public float2 Uv;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };
    }

    public static class SnowMesh
    {
        public const MeshUpdateFlags Fast = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
                                            MeshUpdateFlags.DontResetBoneBounds;

        /// Bounds that hold at any dig depth, so they never need recalculating.
        public static readonly Bounds Bounds = new Bounds(
            new Vector3(SnowMath.TileSize / 2f, 0f, SnowMath.TileSize / 2f),
            new Vector3(SnowMath.TileSize, 60f, SnowMath.TileSize));

        public static Mesh Create(NativeArray<ushort> indices)
        {
            var mesh = new Mesh {name = "Snow tile", hideFlags = HideFlags.DontSave};
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(SnowMath.VertexCount, SnowVertex.Layout);
            mesh.SetIndexBufferParams(SnowMath.IndexCount, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Fast);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length) {bounds = Bounds}, Fast);
            mesh.bounds = Bounds;
            return mesh;
        }

        public static NativeArray<ushort> CreateIndices(Allocator allocator)
        {
            var indices = new NativeArray<ushort>(SnowMath.IndexCount, allocator);
            var i = 0;
            for (var z = 0; z < SnowMath.Side - 1; z++)
            for (var x = 0; x < SnowMath.Side - 1; x++)
            {
                var corner = z * SnowMath.Side + x;
                indices[i++] = (ushort) corner;
                indices[i++] = (ushort) (corner + SnowMath.Side);
                indices[i++] = (ushort) (corner + SnowMath.Side + 1);
                indices[i++] = (ushort) corner;
                indices[i++] = (ushort) (corner + SnowMath.Side + 1);
                indices[i++] = (ushort) (corner + 1);
            }

            return indices;
        }

        /// Writes one tile's vertices, with the same area-weighted normals as Mesh.RecalculateNormals.
        public static void Build(NativeSlice<float> heights, NativeSlice<SnowVertex> vertices)
        {
            for (var i = 0; i < SnowMath.VertexCount; i++)
            {
                var offset = new float2(i % SnowMath.Side, i / SnowMath.Side) * SnowMath.VertexSpacing;
                vertices[i] = new SnowVertex
                {
                    Position = new float3(offset.x, heights[i], offset.y),
                    Uv = offset - SnowMath.PivotOffset
                };
            }

            for (var z = 0; z < SnowMath.Side - 1; z++)
            for (var x = 0; x < SnowMath.Side - 1; x++)
            {
                var a = z * SnowMath.Side + x;
                var b = a + SnowMath.Side;
                AddTriangle(vertices, a, b, b + 1);
                AddTriangle(vertices, a, b + 1, a + 1);
            }

            for (var i = 0; i < SnowMath.VertexCount; i++)
            {
                var vertex = vertices[i];
                vertex.Normal = math.normalizesafe(vertex.Normal, math.up());
                vertices[i] = vertex;
            }
        }

        private static void AddTriangle(NativeSlice<SnowVertex> vertices, int a, int b, int c)
        {
            var origin = vertices[a].Position;
            var normal = math.cross(vertices[b].Position - origin, vertices[c].Position - origin);
            Accumulate(vertices, a, normal);
            Accumulate(vertices, b, normal);
            Accumulate(vertices, c, normal);
        }

        private static void Accumulate(NativeSlice<SnowVertex> vertices, int index, float3 normal)
        {
            var vertex = vertices[index];
            vertex.Normal += normal;
            vertices[index] = vertex;
        }
    }

    /// Generates untouched tiles: heights, collider and mesh vertices, one tile per index.
    [BurstCompile]
    public struct GenerateTilesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<int2> Cells;
        [ReadOnly] public NativeArray<bool> HasHeights;
        public SnowSettings Settings;

        [NativeDisableParallelForRestriction] public NativeArray<float> Heights;
        [NativeDisableParallelForRestriction] public NativeArray<SnowVertex> Vertices;
        public NativeArray<Unity.Entities.BlobAssetReference<Collider>> Colliders;

        public void Execute(int tile)
        {
            var heights = Heights.GetSubArray(tile * SnowMath.VertexCount, SnowMath.VertexCount);
            if (!HasHeights[tile])
            {
                var pivot = (float2) Cells[tile] * SnowMath.TileSize;
                for (var i = 0; i < SnowMath.VertexCount; i++)
                    heights[i] = SnowMath.GroundHeight(pivot + SnowMath.VertexOffset(i), Settings);
            }

            SnowMesh.Build(heights, Vertices.Slice(tile * SnowMath.VertexCount, SnowMath.VertexCount));
            Colliders[tile] = SnowTiles.CreateCollider(heights);
        }
    }

    [BurstCompile]
    public struct BuildVerticesJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> Heights;
        [NativeDisableParallelForRestriction] public NativeArray<SnowVertex> Vertices;

        public void Execute(int tile) => SnowMesh.Build(
            Heights.Slice(tile * SnowMath.VertexCount, SnowMath.VertexCount),
            Vertices.Slice(tile * SnowMath.VertexCount, SnowMath.VertexCount));
    }
}
