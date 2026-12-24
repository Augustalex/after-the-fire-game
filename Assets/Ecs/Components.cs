using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using UnityEngine.Rendering;

namespace AfterTheFire
{
    // ---- Settings -------------------------------------------------------------------------------

    /// Shape and behaviour of the snow. Filled from GenerationData and SnowDeformationData.
    public struct SnowSettings : IComponentData
    {
        public float HeightOffset;
        public float CellNoiseScale;
        public float PerlinNoiseScale;
        public float PerlinNoiseAmplitude;
        public float PerlinNoiseOffset;

        /// How deep the ball can dig.
        public float SnowDepth;

        /// How far ahead of the ball the snow gives way, in fixed steps.
        public float LookAheadSteps;

        /// The visible snow trails the collision snow by this many steps, which hides jitter.
        public int RenderLag;
    }

    /// Entity prefabs and limits for the endless world.
    public struct WorldSettings : IComponentData
    {
        public Entity SnowTile;
        public Entity IceTile;
        public Entity WaySign;
        public Entity WildNpc;
        public int ViewDistance;
        public int MaxTilesPerFrame;
        public uint Seed;
    }

    public struct TreePrefab : IBufferElementData
    {
        public Entity Value;
    }

    public struct TinyIslandPrefab : IBufferElementData
    {
        public Entity Value;
        public float Height;
        public quaternion Rotation;
    }

    public struct ItemPrefabs : IComponentData
    {
        public Entity PineCone;
        public Entity Log;
    }

    /// Movement tuning, copied from the PlayerData asset.
    public struct BallSettings : IComponentData
    {
        public float ShiftBoost, Speed, StartBoost, MinSpeed;
        public float InAirDrag, OnIceDrag, HighSpeedDrag, HighSpeedDragThreshold, BoostDrag, MovingDrag, StillDrag;
        public float Gravity, GravityMultiplierBase, GravityMultiplierExponent, GravityMultiplierMax;
        public float InitialJumpForce, JumpTime, JumpForce, JumpDirectionalPush, MinTimeBetweenJumps, CoyoteTime;
        public float IceMovementMultiplier, IceMinRandomMotion, IceMaxRandomMotion;
        public float TreeHitStunTime, HitTreeReturnForce;
        public BlobAssetReference<SampledCurve> JumpCurve;
    }

    /// An AnimationCurve sampled at even steps between 0 and 1, so Burst can read it.
    public struct SampledCurve
    {
        public BlobArray<float> Samples;

        public float Evaluate(float t)
        {
            var position = math.saturate(t) * (Samples.Length - 1);
            var index = math.min((int) position, Samples.Length - 2);
            return math.lerp(Samples[index], Samples[index + 1], position - index);
        }
    }

    // ---- Snow -----------------------------------------------------------------------------------

    public struct SnowTile : IComponentData
    {
        public int2 Cell;
        public BatchMeshID Mesh;
    }

    /// Current height of each vertex. This is what the ball collides with.
    [InternalBufferCapacity(0)]
    public struct SnowHeight : IBufferElementData
    {
        public float Value;
    }

    /// Height of each vertex before the ball dug into it.
    [InternalBufferCapacity(0)]
    public struct SnowOriginalHeight : IBufferElementData
    {
        public float Value;
    }

    /// Ring of recent height snapshots waiting to be shown.
    [InternalBufferCapacity(0)]
    public struct SnowSnapshot : IBufferElementData
    {
        public float Value;
    }

    public struct SnowSnapshotState : IComponentData
    {
        public int First;
        public int Count;

        /// The ball has left, so show what's queued without waiting for more.
        public bool Draining;
    }

    /// Enabled while the tile's visible mesh is out of date.
    public struct SnowMeshDirty : IComponentData, IEnableableComponent
    {
    }

    /// Owns the tile's collider blob so it is freed with the tile.
    public struct SnowColliderOwner : ICleanupComponentData
    {
        public BlobAssetReference<Collider> Value;
    }

    // ---- Player ---------------------------------------------------------------------------------

    public enum PlayerMode : byte
    {
        Ball,
        Walking
    }

    /// Singleton on the player.
    public struct Player : IComponentData
    {
        public PlayerMode Mode;
        public bool InIntro;
        public double LastTurnedToBall;
        public double LastStartedWalking;
    }

    /// Written by the input bridge, read by the simulation.
    public struct PlayerInput : IComponentData
    {
        public float2 Move;
        public float Release;
        public bool Sprint;
        public bool Jump;

        // One-shot presses. The system that handles one clears it.
        public bool JumpPressed;
        public bool SwitchModePressed;
        public bool SprintPressed;
        public bool UsePressed;
    }

    public enum GroundType : byte
    {
        Other,
        Snow,
        Ice
    }

    public struct Ground : IComponentData
    {
        public GroundType Type;
        public bool Touching;
        public bool WasTouching;
        public double LeftAt;
        public double JumpedAt;
    }

    public struct Ball : IComponentData
    {
        public bool Moving;
        public bool JumpHeld;
        public bool JumpStarted;
        public bool MaxSizeReached;
        public bool Visible;
        public float MoveTime;
        public float BoostTime;
        public float StopDelay;
        public float StunTime;
        public double JumpRequestedAt;
        public float StartScale;

        /// Velocity going into the physics step, for judging how hard a hit was.
        public float3 IncomingVelocity;

        /// 0 for a bare ball, 1 at full size.
        public float Growth;
        public Random Random;
    }

    /// The hedgehog on foot. Replaces ThirdPersonController and CharacterController.
    public struct Hog : IComponentData
    {
        public float3 Position;
        public quaternion Rotation;
        public float VerticalSpeed;
        public float Radius;
        public float3 Center;
        public bool Grounded;
    }

    // ---- World objects --------------------------------------------------------------------------

    /// What a body is. Replaces the GameObject tags the scripts compared against.
    public enum SurfaceKind : byte
    {
        Other,
        Snow,
        Ice,
        Island,
        Tree,
        WaySign,
        Player
    }

    public struct Surface : IComponentData
    {
        public SurfaceKind Kind;
    }

    /// Knocks an object back and forth after a hit.
    public struct Sway : IComponentData
    {
        public quaternion Rest;
        public quaternion From;
        public float TimeLeft;
        public byte Next;
        public byte Count;
        public FixedList128Bytes<quaternion> Swings;

        public bool Active => Next < Count;
        public int Remaining => Count - Next;
    }

    public struct WildTree : IComponentData
    {
        public double HarvestedAt;
        public bool ConePending;
        public Random Random;
    }

    public enum DeadTreeState : byte
    {
        Burning,
        Dead,
        Felled
    }

    public struct DeadTree : IComponentData
    {
        public DeadTreeState State;
        public Entity Island;
        public bool LogsDropped;
        public Random Random;
    }

    /// One arm of a way sign. It turns towards its target when the sign is placed.
    public struct SignArm : IComponentData
    {
        public float3 Target;
    }

    /// A lost hedgehog. Its animated model is a GameObject that the presentation layer creates.
    public struct WildNpcBody : IComponentData
    {
    }

    public enum ItemKind : byte
    {
        PineCone,
        Log
    }

    public struct Item : IComponentData
    {
        public ItemKind Kind;
        public bool Collected;
    }

    /// Per-instance shader value for the cracks in the ice.
    [MaterialProperty("_CrackLevel")]
    public struct IceCrackLevel : IComponentData
    {
        public float Value;
    }

    public enum IslandState : byte
    {
        OnFire,
        FertileSoil,
        LushGreens
    }

    public struct Island : IComponentData
    {
        public IslandState State;
        public int TreesTotal;
        public int TreesExtinguished;
        public int TreesNeeded;
        public int TreesPlanted;
        public float GreensDelay;
    }

    public struct Inventory : IComponentData
    {
        public int PineCones;
        public int Beetles;
        public int Logs;
    }

    // ---- Events ---------------------------------------------------------------------------------

    public enum GameEventType : byte
    {
        Landed,
        SnowBurst,
        HitHard,
        BecameBall,
        StartedWalking,
        IntroEnded,
        TreeShaken,
        TreeConeReleased,
        TreeAlreadyHarvested,
        TreeHitTooSoftly,
        SignHit,
        FireExtinguished,
        FireHitWithoutSnow,
        DeadTreeFelled,
        ItemCollected,
        IslandFertile,
        IslandGreen,
        TreePlanted
    }

    /// Something the presentation layer should show or play. Lives on the player entity.
    [InternalBufferCapacity(16)]
    public struct GameEvent : IBufferElementData
    {
        public GameEventType Type;
        public Entity Source;
        public float3 Position;
        public float Strength;
    }
}
