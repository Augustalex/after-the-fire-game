using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using UnityEngine.Rendering;

namespace AfterTheFire
{
    // ---- Settings -------------------------------------------------------------------------------

    /// Shape of the untouched landscape. Filled from GenerationData.
    public struct SnowSettings : IComponentData
    {
        public float HeightOffset;
        public float CellNoiseScale;
        public float PerlinNoiseScale;
        public float PerlinNoiseAmplitude;
        public float PerlinNoiseOffset;
        public Unity.Collections.FixedList512Bytes<SnowDrift> Drifts;
    }

    /// Snow that the wind has piled up against an island. A way up where the cliffs are too high to jump.
    public struct SnowDrift
    {
        public float2 Foot;
        public float2 Top;
        public float Height;
        public float Width;

        /// Lies out in the open and is round. Adds to the snow that is there anyway.
        public bool IsDune;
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

        /// The long side of a log.
        public float3 LogAxis;
    }

    /// Movement tuning, copied from the PlayerData asset, and the skills the player has learned.
    public struct BallSettings : IComponentData
    {
        public float RollSpeed, SprintSpeed, BuildSpeed, DigSpeed, Acceleration, TurnAcceleration, Braking, AirAcceleration;
        public float RiseGravity, FallGravity, JumpHeight, SlamJumpHeight, JumpBuffer, CoyoteTime, SlamSpeed;
        public float HitStunTime, HitBounce;

        /// Shares of the roll and sprint speeds. Lower for those who steer with a thumb.
        public float2 Pace;

        public float TopSpeed(bool sprint) => sprint ? SprintSpeed * Pace.y : RollSpeed * Pace.x;

        public float MaxScale;
        public bool CanSlam;
        public bool CanThrow;

        /// Has a kite. Warm air rises from these places, and carries it up.
        public bool CanGlide;
        public Unity.Collections.FixedList128Bytes<float3> WarmAir;
    }

    // ---- Snow -----------------------------------------------------------------------------------

    public struct SnowTile : IComponentData
    {
        public int2 Cell;
        public BatchMeshID Mesh;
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

        /// Someone is talking to the player, who waits.
        public bool Busy;
        public double LastTurnedToBall;
        public double LastStartedWalking;
    }

    /// Written by the input bridge, read by the simulation.
    public struct PlayerInput : IComponentData
    {
        public float2 Move;
        public float Release;
        public bool Dig;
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

        /// True during the step in which the ball comes down.
        public bool Landed;

        /// Speed into the ground when the ball came down.
        public float Impact;

        /// Distance between the ball and the surface. Negative when it is pressed in.
        public float Gap;
        public float3 Normal;

        /// Rock whose edges have been evened out. The ball doesn't bump into them.
        public bool IsSmooth;
        public double LeftAt;
        public double JumpedAt;
    }

    public struct Ball : IComponentData
    {
        public bool Visible;
        public bool Jumping;

        /// The last thing the ball touched was flat enough to jump from.
        public bool Firm;

        /// Has kicked off from a sheer wall. Only once, until it finds firm ground again.
        public bool Kicked;

        /// Diving towards the ground.
        public bool Slamming;
        public double SlammedAt;
        public double JumpRequestedAt;
        public double ThrewAt;
        public float StunTime;
        public float StartScale;

        /// Cubic metres of loose snow rolled up in the ball.
        public float Snow;

        /// The spines are grinding away the snow below.
        public bool Digging;

        /// The way the ball last rolled.
        public float2 Heading;

        /// Where the ball last pressed the snow. The track goes from there to where the ball is now.
        public float3 PressedAt;

        /// How much of the ramp under construction there was snow for. The ball waits for the rest.
        public float BuildPace;

        /// The ramp that is being built rises steadily from where it began, straight on under the ball.
        public bool Ramping;
        public float2 RampWay;
        public float RampHeight;

        /// Fills up holes before anything else, also shallow ones.
        public bool Levelling;

        /// 0 for a bare ball, 1 at full size. Follows from Snow.
        public float Growth;

        /// Out of snow while the key was still held. Until it is let go, the ball just rolls.
        public bool Emptied;

        /// Hangs below the kite.
        public bool Gliding;

        /// Velocity going into the physics step, for judging how hard a hit was.
        public float3 IncomingVelocity;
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

        /// Towards whoever shook it, so that the cone lands where they can see it.
        public float3 DropWay;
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

        /// Which way a felled tree goes over, and how far it can go before it lies on the ground.
        public float3 FallWay;
        public float FallTo;
        public float FallAngle;
        public float FallSpeed;

        /// How long it has been lying there.
        public float LyingFor;

        public bool IsFalling => State == DeadTreeState.Felled && !LogsDropped;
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

        /// How long it has been lying on the ground.
        public float LyingFor;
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
        DeadTreeLanded,
        ItemCollected,
        IslandFertile,
        IslandGreen,
        TreePlanted,
        Jumped,
        Slammed,
        SnowballThrown,
        SnowballLanded
    }

    /// Something the presentation layer should show or play. Lives on the player entity.
    [InternalBufferCapacity(16)]
    public struct GameEvent : IBufferElementData
    {
        public GameEventType Type;
        public Entity Source;
        public float3 Position;
        public float Strength;

        /// What the ball was on.
        public GroundType Ground;
    }
}
