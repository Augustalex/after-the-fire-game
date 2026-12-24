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

    public static GameObject Add(string model, Vector3 position, float yaw = 0f, float scale = 1f)
    {
        var prop = Object.Instantiate(Story.Instance.assets.Find(model), position, Quaternion.Euler(0f, yaw, 0f),
            Story.Instance.transform);
        prop.name = model;
        prop.transform.localScale = Vector3.one * scale;
        _fullSize = scale;
        Pop(prop);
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
        Object.FindFirstObjectByType<ProceduralLandscapeGenerator>().MakeSolid(shape);
        Object.Destroy(shape);
        prop.transform.localScale = size;
        prop.layer = layer;
        return prop;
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
        Pop(ball);
        return ball;
    }

    /// Lets the thing grow into place with a bounce, unless a saved game is being restored.
    public static void Pop(GameObject thing)
    {
        if (!Story.Instance.Restoring) Story.Instance.StartCoroutine(Grow(thing.transform, thing.transform.localScale));
    }

    public static void Vanish(GameObject thing)
    {
        if (!thing) return;
        if (Story.Instance.Restoring) Object.Destroy(thing);
        else Story.Instance.StartCoroutine(Shrink(thing.transform, thing.transform.localScale));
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

    private static IEnumerator Grow(Transform thing, Vector3 size)
    {
        for (var t = 0f; t < 1f && thing; t += Time.deltaTime / PopTime)
        {
            // Overshoots a little before it settles.
            var s = t - 1f;
            thing.localScale = size * (1f + s * s * (2.7f * s + 1.7f));
            yield return null;
        }

        if (thing) thing.localScale = size;
    }

    private static IEnumerator Shrink(Transform thing, Vector3 size)
    {
        for (var t = 1f; t > 0f && thing; t -= Time.deltaTime / .3f)
        {
            thing.localScale = size * t;
            yield return null;
        }

        if (thing) Object.Destroy(thing.gameObject);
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
    private void Update() => transform.Rotate(degrees * Time.deltaTime, Space.Self);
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
