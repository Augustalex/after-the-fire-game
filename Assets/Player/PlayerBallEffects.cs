using AfterTheFire;
using DeformationSnow;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

/// Snow trail, rolling sound and landing effects of the ball. The ball itself is moved by BallMoveSystem.
public class PlayerBallEffects : MonoBehaviour
{
    public PlayerData data;
    public ParticleSystem snowParticles;
    public GameObject groundCollisionParticles;
    public AudioSource movementSfx;

    private void Update()
    {
        if (!GameWorld.IsAlive) return;

        var releasing = GameWorld.GetPlayer<PlayerInput>().Release > 0f;
        var digging = GameWorld.GetPlayer<Ball>().Digging;
        var onSnow = GameWorld.GetPlayer<Ground>().IsOn(GroundType.Snow);
        var showTrail = onSnow || releasing && GameWorld.GetPlayer<Ball>().Growth > .01f;
        var speed = math.length(GameWorld.GetPlayer<PhysicsVelocity>().Linear);

        var trail = snowParticles.emission;
        trail.enabled = showTrail;
        trail.rateOverTime = !showTrail ? 0f : releasing ? 700f : digging ? 400f : speed < 10f ? 0f : speed * 30f;
        if (digging) speed = Mathf.Max(speed, 14f);
        movementSfx.volume = !showTrail ? 0f : speed * (speed < 3.5f ? .01f : .05f);
        movementSfx.pitch = Mathf.Clamp(speed * .05f, .5f, 1f);
    }

    public void Burst(Vector3 position, float size = 1f)
    {
        var burst = Instantiate(groundCollisionParticles, position, Quaternion.identity);
        burst.transform.localScale *= size;
        Destroy(burst, 5f);
    }
}
