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
        smoke._smoke = Create(smoke.transform, 15f, 8f, 15f, .08f, new Color(.36f, .27f, .36f, .5f), new Color(.5f, .38f, .45f, .4f));

        // It gathers above the trees, where it doesn't hide what goes on between them.
        smoke._smoke.transform.localPosition = Vector3.up * 9f;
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
    public static void Hiss(Vector3 place, float delay = 0f)
    {
        var steam = Create(Story.Instance.transform, 1.4f, .3f, .9f, .06f, new Color(1f, 1f, 1f, .5f), new Color(.9f, .88f, .95f, .35f));
        steam.transform.position = place + Vector3.up * .5f;
        var emission = steam.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] {new ParticleSystem.Burst(delay, 18)});
        steam.Play();
        Destroy(steam.gameObject, 2f + delay);
    }

    /// A thin thread of smoke from something that was burning until just now.
    public static void Smoulder(Transform thing, float seconds)
    {
        var smoke = Create(Story.Instance.transform, 2.6f, .25f, .6f, .06f, new Color(.42f, .36f, .42f, .55f), new Color(.6f, .54f, .6f, .4f));
        smoke.transform.position = thing.position + Vector3.up * 2.5f;
        var main = smoke.main;
        main.loop = false;
        main.duration = seconds;
        main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 1.9f);
        var emission = smoke.emission;
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(7f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        smoke.Play();
        Destroy(smoke.gameObject, seconds + 3f);
    }

    /// Snow and splinters that fly up around something heavy.
    public static void Dust(Vector3 place, float radius, int count) =>
        Puff(place, radius, count, new Color(1f, .98f, 1f, .95f), new Color(.86f, .83f, .9f, .85f), .2f, .5f, 1.6f);

    public static void Ash(Vector3 place, float radius, int count) =>
        Puff(place, radius, count, new Color(.24f, .21f, .25f, .9f), new Color(.45f, .4f, .45f, .8f), .22f, .6f, 1.1f);

    public static void Dirt(Vector3 place) =>
        Puff(place, .35f, 14, new Color(.34f, .22f, .16f, 1f), new Color(.55f, .4f, .28f, 1f), .12f, .3f, 2.2f);

    /// Everything at once, outwards and a bit up.
    private static void Puff(Vector3 place, float radius, int count, Color dark, Color light, float small, float large, float speed)
    {
        if (Story.Instance.Restoring) return;
        var puff = Create(Story.Instance.transform, .9f, small, large, .1f, dark, light);
        puff.transform.position = place;
        var main = puff.main;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, 1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .5f, speed * 1.5f);
        main.gravityModifier = .12f;
        var shape = puff.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 62f;
        shape.radius = radius;
        var wind = puff.velocityOverLifetime;
        wind.enabled = false;
        var emission = puff.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] {new ParticleSystem.Burst(0f, count)});
        puff.Play();
        Destroy(puff.gameObject, 1.5f);
    }

    private void Update()
    {
        ShrinkCloseBy();
        if (Time.time < _nextLook || !GameWorld.IsAlive) return;
        _nextLook = Time.time + .5f;
        Look();
    }

    /// A pillar from afar, small flakes for whoever stands right under it.
    private void ShrinkCloseBy()
    {
        var eye = Camera.main;
        if (!eye) return;
        var away = Vector3.ProjectOnPlane(eye.transform.position - transform.position, Vector3.up).magnitude;
        var far = Mathf.InverseLerp(20f, 70f, away);
        _smoke.GetComponent<ParticleSystemRenderer>().maxParticleSize = Mathf.Lerp(.025f, .08f, far);
        _sparks.GetComponent<ParticleSystemRenderer>().maxParticleSize = Mathf.Lerp(.009f, .03f, far);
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
