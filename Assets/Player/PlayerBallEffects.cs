using AfterTheFire;
using DeformationSnow;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

/// Snow trail, rolling sound and landing effects of the ball. The ball itself is moved by BallMoveSystem.
public class PlayerBallEffects : MonoBehaviour
{
    public PlayerData data;
    public ParticleSystem snowParticles;
    public GameObject groundCollisionParticles;
    public Unity.Cinemachine.CinemachineImpulseSource _impulseSource;
    public AudioSource movementSfx;

    private EntityQuery _settings;

    private void Start() => _settings = GameWorld.Entities.CreateEntityQuery(typeof(BallSettings));

    private void Update()
    {
        if (!GameWorld.IsAlive) return;

        var releasing = GameWorld.GetPlayer<PlayerInput>().Release > 0f;
        var onSnow = GameWorld.GetPlayer<Ground>().IsOn(GroundType.Snow,
            World.DefaultGameObjectInjectionWorld.Time.ElapsedTime, _settings.GetSingleton<BallSettings>());
        var showTrail = onSnow || releasing && GameWorld.GetPlayer<Ball>().Growth > .01f;
        var speed = math.length(GameWorld.GetPlayer<PhysicsVelocity>().Linear);

        var trail = snowParticles.emission;
        trail.enabled = showTrail;
        trail.rateOverTime = !showTrail ? 0f : releasing ? 1000f : speed < 10f ? 0f : speed * 30f;
        movementSfx.volume = !showTrail ? 0f : speed * (speed < 3.5f ? .01f : .05f);
        movementSfx.pitch = Mathf.Clamp(speed * .05f, .5f, 1f);
    }

    public void Shake() => _impulseSource.GenerateImpulse();

    public void Burst(Vector3 position)
    {
        var burst = Instantiate(groundCollisionParticles, position, Quaternion.identity);
        Destroy(burst, 5f);
    }
}
