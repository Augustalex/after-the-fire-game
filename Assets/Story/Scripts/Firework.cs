using UnityEngine;

/// Sparks: a trail behind a rocket and bursts in the sky.
public static class Firework
{
    private static readonly Color[] Colours =
    {
        new(1f, .75f, .3f), new(1f, .45f, .5f), new(.5f, .85f, 1f), new(.75f, .65f, 1f), new(.6f, 1f, .65f)
    };

    public static void Burst(Vector3 position, int colour, float size = 1f)
    {
        var sparks = Create("Burst", position, Colours[colour % Colours.Length]);
        var main = sparks.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(11f * size, 14f * size);
        main.startSize = new ParticleSystem.MinMaxCurve(.35f * size, .6f * size);
        main.gravityModifier = .35f;
        var drag = sparks.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.dampen = .06f;
        drag.limit = 1.5f;
        sparks.Emit(170);
        Object.Destroy(sparks.gameObject, 3f);
    }

    /// Follows the rocket until it is destroyed.
    public static void Trail(Transform rocket)
    {
        var sparks = Create("Trail", rocket.position, Colours[0]);
        sparks.transform.SetParent(rocket, true);
        var main = sparks.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
        main.startSpeed = 1.5f;
        main.startSize = new ParticleSystem.MinMaxCurve(.2f, .5f);
        main.gravityModifier = .3f;
        var emission = sparks.emission;
        emission.enabled = true;
        emission.rateOverTime = 90f;
        emission.rateOverDistance = 5f;
        sparks.Play();
    }

    private static ParticleSystem Create(string name, Vector3 position, Color colour)
    {
        var sparks = new GameObject(name).AddComponent<ParticleSystem>();
        sparks.transform.SetParent(Story.Instance.transform);
        sparks.transform.position = position;
        sparks.Stop();
        var main = sparks.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.startColor = new ParticleSystem.MinMaxGradient(colour, Color.Lerp(colour, Color.white, .6f));
        var emission = sparks.emission;
        emission.enabled = false;
        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .1f;
        var shrink = sparks.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
        sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = Story.Instance.Mood.Flake;
        return sparks;
    }
}
