using System.Collections;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

/// Puts story models into the world.
public static class Props
{
    private const float PopTime = .5f;
    private static float _fullSize = 1f;

    public static GameObject Add(string model, Vector3 position, float yaw = 0f, float scale = 1f, bool pop = true)
    {
        var prop = Object.Instantiate(Story.Instance.assets.Find(model), position, Quaternion.Euler(0f, yaw, 0f),
            Story.Instance.transform);
        prop.name = model;
        prop.transform.localScale = Vector3.one * scale;
        _fullSize = scale;
        if (pop) Pop(prop);
        return prop;
    }

    /// Adds a model on whatever is below, such as an island or the snow.
    public static GameObject Stand(string model, float x, float z, float yaw = 0f, float scale = 1f) =>
        Add(model, Ground(x, z), yaw, scale);

    /// A building or a trunk that stands in the way: a pillar as wide and high as given, in the units of the model.
    public static GameObject Solid(GameObject prop, float radius, float height)
    {
        // The shape has to be right from the start, also while the model still grows into place.
        var size = prop.transform.localScale;
        var layer = prop.layer;
        if (radius > 1f) prop.layer = Layers.BuildingNumber;
        prop.transform.localScale = Vector3.one * _fullSize;
        var shape = prop.AddComponent<UnityEngine.CapsuleCollider>();
        shape.radius = radius;
        shape.height = height + radius * 2f;
        shape.center = Vector3.up * (height * .5f);
        MakeSolid(shape);
        prop.transform.localScale = size;
        prop.layer = layer;
        return prop;
    }

    /// Something flat to stand on: a box, in the units of the model.
    public static GameObject Block(GameObject prop, Vector3 center, Vector3 size)
    {
        var shape = prop.AddComponent<UnityEngine.BoxCollider>();
        shape.center = center;
        shape.size = size;
        MakeSolid(shape);
        return prop;
    }

    private static void MakeSolid(UnityEngine.Collider shape)
    {
        shape.gameObject.AddComponent<SolidBody>().Entity =
            Object.FindFirstObjectByType<ProceduralLandscapeGenerator>().MakeSolid(shape);
        Object.Destroy(shape);
    }

    /// A round lump of snow, for snowmen.
    public static GameObject Snowball(Vector3 position, float diameter)
    {
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.Destroy(ball.GetComponent<UnityEngine.Collider>());
        ball.name = "Snowball";
        ball.GetComponent<MeshRenderer>().sharedMaterial = Story.Instance.assets.snow;
        ball.transform.SetParent(Story.Instance.transform);
        ball.transform.SetPositionAndRotation(position, UnityEngine.Random.rotation);
        ball.transform.localScale = Vector3.one * diameter;
        return ball;
    }

    /// Lets the thing grow into place with a bounce, unless a saved game is being restored.
    public static void Pop(GameObject thing, float seconds = PopTime)
    {
        if (!Story.Instance.Restoring) Story.Instance.StartCoroutine(Grow(thing.transform, thing.transform.localScale, seconds));
    }

    public static void Vanish(GameObject thing, float delay = 0f)
    {
        if (!thing) return;
        if (Story.Instance.Restoring) Object.Destroy(thing);
        else Story.Instance.StartCoroutine(Shrink(thing.transform, delay));
    }

    /// Flies in an arc from where it is, and spins on the way.
    public static void Fly(Transform thing, Vector3 to, Quaternion turn, float seconds, float height, System.Action landed = null,
        Vector3? size = null) =>
        Story.Instance.StartCoroutine(Throw(thing, () => to, turn, size ?? thing.localScale, seconds, height, landed));

    /// The thing that was just picked up jumps to the hedgehog and disappears there.
    public static void PickUp(ItemKind kind, Vector3 from)
    {
        var thing = Copy(kind);
        if (!thing) return;
        thing.transform.position = from;
        Story.Instance.StartCoroutine(Throw(thing.transform, Bag, UnityEngine.Random.rotation, thing.transform.localScale * .25f, .32f, 1.5f,
            () => Object.Destroy(thing)));
    }

    private static Vector3 Bag() => (Vector3) GameWorld.GetPlayer<Unity.Transforms.LocalToWorld>().Position + Vector3.up * .4f;

    /// A log or a cone to look at, without anything to bump into.
    public static GameObject Copy(ItemKind kind)
    {
        var model = kind == ItemKind.Log ? Object.FindFirstObjectByType<TemplateLibrary>()?.logTemplate : GreenTrees.Cone;
        if (!model) return null;
        var copy = new GameObject(kind.ToString());
        copy.transform.SetParent(Story.Instance.transform);
        foreach (var look in model.GetComponentsInChildren<MeshRenderer>())
        {
            var part = new GameObject("Look").transform;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = look.GetComponent<MeshFilter>().sharedMesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
            part.SetParent(copy.transform, false);
            part.localPosition = model.transform.InverseTransformPoint(look.transform.position);
            part.localRotation = Quaternion.Inverse(model.transform.rotation) * look.transform.rotation;
            part.localScale = look.transform.lossyScale;
        }

        return copy;
    }

    /// Falls over backwards, lies there for a moment and is gone.
    public static void KnockOver(GameObject thing)
    {
        if (thing) Story.Instance.StartCoroutine(FallBack(thing.transform));
    }

    /// Bounces, because somebody touched it.
    public static void Bump(GameObject thing)
    {
        if (thing) Story.Instance.StartCoroutine(Wobble(thing.transform, thing.transform.localScale));
    }

    /// The highest solid ground at a spot. Works before the snow there has been loaded.
    public static Vector3 Ground(float x, float z)
    {
        var height = Mathf.Max(SnowField.Floor, SnowMath.GroundHeight(new float2(x, z), Story.Instance.SnowSettings));
        var snow = GameWorld.Snow;
        if (snow.IsLoaded(new float2(x, z))) height = Mathf.Max(SnowField.Floor, snow.HeightAt(new float2(x, z)));
        if (IslandBelow(x, z, out var island)) height = Mathf.Max(height, island);
        return new Vector3(x, height, z);
    }

    public static bool IslandBelow(float x, float z, out float height)
    {
        height = 0f;
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        if (!query.TryGetSingleton<PhysicsWorldSingleton>(out var physics)) return false;
        if (!physics.CastRay(new RaycastInput
            {
                Start = new float3(x, 120f, z), End = new float3(x, -4f, z), Filter = Layers.Query(Layers.Island)
            }, out var hit)) return false;
        height = hit.Position.y;
        return true;
    }

    private static IEnumerator Grow(Transform thing, Vector3 size, float seconds)
    {
        for (var t = 0f; t < 1f && thing; t += Time.deltaTime / seconds)
        {
            // Overshoots a little before it settles.
            var s = t - 1f;
            thing.localScale = size * (1f + s * s * (2.7f * s + 1.7f));
            yield return null;
        }

        if (thing) thing.localScale = size;
    }

    private static IEnumerator Throw(Transform thing, System.Func<Vector3> to, Quaternion turn, Vector3 size, float seconds,
        float height, System.Action landed)
    {
        var (from, start, before) = (thing.position, thing.rotation, thing.localScale);
        var axis = UnityEngine.Random.onUnitSphere;
        for (var t = 0f; t < 1f && thing; t += Time.deltaTime / seconds)
        {
            thing.position = Vector3.Lerp(from, to(), t) + Vector3.up * (4f * t * (1f - t) * height);
            thing.rotation = Quaternion.Slerp(start, turn, t) * Quaternion.AngleAxis((1f - t) * 360f, axis);
            thing.localScale = Vector3.Lerp(before, size, t);
            yield return null;
        }

        if (thing)
        {
            thing.SetPositionAndRotation(to(), turn);
            thing.localScale = size;
        }

        landed?.Invoke();
    }

    private static IEnumerator FallBack(Transform thing)
    {
        var upright = thing.rotation;
        var speed = 5f;
        for (var angle = 0f; angle < 88f || speed > 60f;)
        {
            if (!thing) yield break;
            speed += Mathf.Sin((angle + 12f) * Mathf.Deg2Rad) * 1100f * Time.deltaTime;
            angle += speed * Time.deltaTime;
            if (angle >= 88f)
            {
                Smoke.Dust(thing.position - thing.forward, .6f, 6);
                Sounds.Vary("knock", .4f, .8f, thing.position);
                (angle, speed) = (88f, speed * -.25f);
                if (speed > -40f) break;
            }

            thing.rotation = upright * Quaternion.Euler(-angle, 0f, 0f);
            yield return null;
        }

        if (thing) Vanish(thing.gameObject, 1.2f);
    }

    private static IEnumerator Wobble(Transform thing, Vector3 size)
    {
        for (var t = 0f; t < 1f && thing; t += Time.deltaTime / .6f)
        {
            var swing = Mathf.Sin(t * 19f) * (1f - t) * (1f - t) * .22f;
            thing.localScale = Vector3.Scale(size, new Vector3(1f - swing * .5f, 1f + swing, 1f - swing * .5f));
            yield return null;
        }

        if (thing) thing.localScale = size;
    }

    private static IEnumerator Shrink(Transform thing, float delay)
    {
        for (; delay > 0f; delay -= Time.deltaTime) yield return null;
        if (!thing) yield break;

        // A fire would go on flickering at its full size.
        if (thing.GetComponent<Flickering>() is { } flickering) flickering.enabled = false;
        var size = thing.localScale;
        for (var t = 1f; t > 0f && thing; t -= Time.deltaTime / .3f)
        {
            thing.localScale = size * t;
            yield return null;
        }

        if (thing) Object.Destroy(thing.gameObject);
    }
}

/// What the ball bumps into goes away together with the thing.
public class SolidBody : MonoBehaviour
{
    public Unity.Entities.Entity Entity;

    private void OnDestroy()
    {
        if (GameWorld.IsAlive && GameWorld.Entities.Exists(Entity)) GameWorld.Entities.DestroyEntity(Entity);
    }
}

/// Bobs up and down and turns, so that it is easy to spot.
public class Floating : MonoBehaviour
{
    public float height = .25f;
    public float spin = 60f;
    private Vector3 _rest;

    private void Start() => _rest = transform.position;
    public void MoveTo(Vector3 position) => _rest = position;

    private void Update()
    {
        transform.position = _rest + Vector3.up * (Mathf.Sin(Time.time * 2.4f) * height);
        transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
    }
}

public class Spinning : MonoBehaviour
{
    public Vector3 degrees = new(0f, 0f, 40f);

    /// How long it takes to get going.
    public float easeIn;
    private float _age;

    private void Update()
    {
        _age += Time.deltaTime;
        var speed = easeIn <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, _age / easeIn);
        transform.Rotate(degrees * (speed * Time.deltaTime), Space.Self);
    }
}

/// Flickers like a fire.
public class Flickering : MonoBehaviour
{
    /// The size to flicker around. Whoever lets the fire pop up has to set it, because it starts from nothing.
    public Vector3 Size { get; set; }

    private Light _light;
    private float _intensity;

    private void Awake() => Size = transform.localScale;

    private void Start()
    {
        _light = GetComponentInChildren<Light>();
        if (_light) _intensity = _light.intensity;
    }

    private void Update()
    {
        var flicker = Mathf.PerlinNoise(Time.time * 7f, transform.position.x);
        transform.localScale = Vector3.Scale(Size, new Vector3(1f, .85f + flicker * .35f, 1f));
        if (_light) _light.intensity = _intensity * (.8f + flicker * .4f);
    }
}
