using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

/// The map in the book, drawn with ink from the real shape of the islands.
public class WorldMap
{
    private const float MetresPerPixel = 1.9f;
    private static readonly Vector2 Corner = new(-176f, -236f);

    /// Name, middle, reach, and the island it belongs to.
    public static readonly (string name, Vector2 middle, float reach, string island)[] Places =
    {
        ("Home", new Vector2(4f, -20f), 42f, null), ("Carpenter's Island", new Vector2(-87f, 65f), 44f, "Island_1"),
        ("The Gallery", new Vector2(-96f, 137f), 44f, "Island_2"), ("Tiny Hill", new Vector2(101f, 93f), 62f, "Island_3"),
        ("Mt. Winter", new Vector2(147f, -129f), 94f, "Island_4")
    };

    private readonly int _width;
    private readonly int _height;
    private float[] _heights;

    public Texture2D Picture { get; }

    public WorldMap(int width, int height)
    {
        _width = width;
        _height = height;
        Picture = new Texture2D(width, height, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
    }

    /// Where a place in the world is on the picture, from its lower left corner.
    public static Vector2 Spot(Vector3 place) => (new Vector2(place.x, place.z) - Corner) / MetresPerPixel;

    /// Looks at the islands from above.
    private void Measure()
    {
        _heights = new float[_width * _height];
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        GameWorld.Entities.CompleteAllTrackedJobs();
        var physics = query.GetSingleton<PhysicsWorldSingleton>();
        for (var y = 0; y < _height; y++)
        for (var x = 0; x < _width; x++)
        {
            var place = Corner + new Vector2(x + .5f, y + .5f) * MetresPerPixel;
            if (!Places.Any(p => (p.middle - place).sqrMagnitude < p.reach * p.reach)) continue;
            var ray = new RaycastInput
            {
                Start = new float3(place.x, 120f, place.y), End = new float3(place.x, -4f, place.y),
                Filter = Layers.Query(Layers.Island)
            };
            if (physics.CastRay(ray, out var hit)) _heights[y * _width + x] = math.max(.1f, hit.Position.y + 4f);
        }
    }

    public void Draw(System.Func<string, IslandState?> stateOf)
    {
        if (_heights == null) Measure();
        var pixels = new Color32[_width * _height];
        var states = Places.Select(p => p.island == null ? IslandState.LushGreens : stateOf(p.island) ?? IslandState.OnFire).ToArray();
        for (var y = 0; y < _height; y++)
        for (var x = 0; x < _width; x++)
            pixels[y * _width + x] = Shade(x, y, states);
        Picture.SetPixels32(pixels);
        Picture.Apply();
    }

    private float HeightAt(int x, int y) => x < 0 || y < 0 || x >= _width || y >= _height ? 0f : _heights[y * _width + x];

    private Color Shade(int x, int y, IslandState[] states)
    {
        var height = HeightAt(x, y);
        if (height <= 0f)
        {
            // A line around the shore, and a dotted one further out, as on old maps.
            var near = HeightAt(x + 1, y) > 0f || HeightAt(x - 1, y) > 0f || HeightAt(x, y + 1) > 0f || HeightAt(x, y - 1) > 0f;
            if (near) return Ui.Ink;
            var far = HeightAt(x + 4, y) > 0f || HeightAt(x - 4, y) > 0f || HeightAt(x, y + 4) > 0f || HeightAt(x, y - 4) > 0f;
            return far && (x + y) % 3 == 0 ? new Color(.55f, .63f, .7f, .8f) : Color.clear;
        }

        var place = Corner + new Vector2(x, y) * MetresPerPixel;
        var island = Enumerable.Range(0, Places.Length).OrderBy(i => (Places[i].middle - place).sqrMagnitude / Places[i].reach).First();
        var colour = states[island] switch
        {
            IslandState.LushGreens => new Color(.6f, .72f, .45f),
            IslandState.OnFire => new Color(.85f, .58f, .42f),
            _ => new Color(.76f, .7f, .62f)
        };

        // Contour lines on the slopes.
        const float step = 7f;
        var level = Mathf.Floor(height / step);
        var line = Mathf.Floor(HeightAt(x, y - 1) / step) < level || Mathf.Floor(HeightAt(x + 1, y) / step) < level;
        return line ? Color.Lerp(colour, Ui.Ink, .45f) : colour;
    }
}
