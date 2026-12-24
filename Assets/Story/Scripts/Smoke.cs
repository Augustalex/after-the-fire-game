using AfterTheFire;
using UnityEngine;

/// A pillar of smoke over a burning island. It shows through the haze, so that the fires can be seen from everywhere.
/// It gets thinner with every fire that goes out.
public class Smoke : MonoBehaviour
{
    private const float PerSecond = 7f;

    private global::Island _island;
    private ParticleSystem _smoke;
    private ParticleSystem _sparks;
    private float _nextLook;

    public static void RiseFrom(global::Island island)
    {
        var middle = Vector3.zero;
        foreach (var tree in island.trees) middle += tree.transform.position / island.trees.Count;
        var smoke = new GameObject($"Smoke over {island.name}").AddComponent<Smoke>();
        smoke.transform.SetParent(Story.Instance.transform);
        smoke.transform.position = middle - Vector3.up * 3f;
        smoke._island = island;
        foreach (var tree in island.trees) SetAlight(tree);
        smoke._smoke = Create(smoke.transform, 15f, 8f, 15f, .1f, new Color(.36f, .27f, .36f, .5f), new Color(.5f, .38f, .45f, .4f));
        smoke._sparks = Create(smoke.transform, 4f, .5f, 1.4f, .03f, new Color(1f, .5f, .15f, .9f), new Color(1f, .75f, .3f, .9f));
        smoke.Look();
        foreach (var system in new[] {smoke._smoke, smoke._sparks})
        {
            system.Simulate(16f, true, true);
            system.Play();
        }
    }

    /// Flames up the trunk. They go out together with the tree.
    private static void SetAlight(global::DeadTree tree)
    {
        if (!tree || tree.IsOut) return;
        for (var i = 0; i < 4; i++)
        {
            var around = Quaternion.Euler(0f, i * 130f, 0f) * Vector3.forward * (.45f - i * .08f);
            var flame = Object.Instantiate(Story.Instance.assets.Find("Flame"), tree.transform);
            flame.transform.position = tree.transform.position + tree.transform.up * (i * 1.5f) + around;
            flame.transform.rotation = Quaternion.Euler(0f, i * 90f, 0f);
            var parent = tree.transform.lossyScale;
            flame.transform.localScale = new Vector3(1f / parent.x, 1f / parent.y, 1f / parent.z) * (2.3f - i * .4f);
            flame.AddComponent<Flickering>();
            tree.Flames.Add(flame);
        }
    }

    /// Steam from a fire that was just put out.
    public static void Hiss(Vector3 place)
    {
        var steam = Create(Story.Instance.transform, 1.4f, .5f, 1.3f, .1f, new Color(1f, 1f, 1f, .9f), new Color(.9f, .88f, .95f, .8f));
        steam.transform.position = place + Vector3.up * .5f;
        var emission = steam.emission;
        emission.enabled = false;
        steam.Emit(26);
        Destroy(steam.gameObject, 2f);
    }

    private void Update()
    {
        if (Time.time < _nextLook || !GameWorld.IsAlive) return;
        _nextLook = Time.time + .5f;
        Look();
    }

    private void Look()
    {
        var state = _island.State;
        var burning = state.TreesTotal == 0 ? 1f : 1f - (float) state.TreesExtinguished / state.TreesTotal;
        if (state.State != IslandState.OnFire) burning = 0f;
        var hidden = Story.Instance.Mood.Current == Mood.Kind.Midnight;
        _smoke.GetComponent<ParticleSystemRenderer>().enabled = !hidden;
        _sparks.GetComponent<ParticleSystemRenderer>().enabled = !hidden;
        Set(_smoke, burning > 0f ? Mathf.Lerp(.35f, 1f, burning) * PerSecond : 0f);
        Set(_sparks, burning * 9f);
    }

    private static void Set(ParticleSystem system, float rate)
    {
        var emission = system.emission;
        emission.rateOverTime = rate;
    }

    private static ParticleSystem Create(Transform parent, float life, float small, float large, float largest,
        Color dark, Color light)
    {
        var system = new GameObject("Puffs").AddComponent<ParticleSystem>();
        system.transform.SetParent(parent, false);
        system.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        system.Stop();
        var main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = life;
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.8f, 5.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(small, large);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(dark, light);
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = small * .7f;
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .45f), new Keyframe(.6f, 1f), new Keyframe(1f, .5f)));
        var fade = system.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] {new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f)},
            new[] {new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .04f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0f, 1f)});
        fade.color = gradient;
        var wind = system.velocityOverLifetime;
        wind.enabled = true;
        wind.space = ParticleSystemSimulationSpace.World;
        wind.x = new ParticleSystem.MinMaxCurve(1.1f);
        wind.y = new ParticleSystem.MinMaxCurve(0f);
        wind.z = new ParticleSystem.MinMaxCurve(.5f);
        var renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Story.Instance.assets.smoke;

        // Close by the puffs would fill the screen.
        renderer.maxParticleSize = largest;
        return system;
    }
}
