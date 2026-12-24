using AfterTheFire;
using Unity.Entities;

/// Shortcuts from MonoBehaviours to the entity world.
public static class GameWorld
{
    public static Entity Player;

    public static bool IsAlive => World.DefaultGameObjectInjectionWorld is {IsCreated: true} && Player != Entity.Null;
    public static EntityManager Entities => World.DefaultGameObjectInjectionWorld.EntityManager;

    /// The snow around the player. Only valid until the next frame, because the grid slides along.
    public static SnowField Snow
    {
        get
        {
            Entities.CompleteAllTrackedJobs();
            using var query = Entities.CreateEntityQuery(typeof(SnowField));
            return query.GetSingleton<SnowField>();
        }
    }

    public static T GetPlayer<T>() where T : unmanaged, IComponentData => Entities.GetComponentData<T>(Player);
    public static void SetPlayer<T>(T value) where T : unmanaged, IComponentData => Entities.SetComponentData(Player, value);
}

/// Implemented by scripts that react to the player entering an area. Replaces OnTriggerEnter, Stay and Exit.
public interface IPlayerZone
{
    void OnPlayerEnter(PlayerMode mode)
    {
    }

    void OnPlayerStay(PlayerMode mode)
    {
    }

    void OnPlayerExit(PlayerMode mode)
    {
    }
}
