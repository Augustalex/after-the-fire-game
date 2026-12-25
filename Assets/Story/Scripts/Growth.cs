using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;

/// How ash and grass spread over the islands after the fires. It is painted on a map of the world, one spot a metre, and
/// Growth.hlsl turns that into ground. Plants wait for the green to reach them.
public class Growth : MonoBehaviour
{
    public enum Kind
    {
        Ash,
        Grass
    }

    private const int Side = 512;
    private const float Soft = 4.5f;

    /// The south-western corner of the map.
    private static readonly Vector2 Corner = new(-200f, -250f);
    private static readonly int Area = Shader.PropertyToID("_GrowthArea");
    private static readonly int GroundTexture = Shader.PropertyToID("Texture2D_379ad66efd224167b3e9d59d4717aa78");

    /// Notes that sound good together in any order.
    private static readonly float[] Notes = {1f, 1.125f, 1.25f, 1.5f, 1.667f, 2f, 1.5f, 1.25f};

    private class Wave
    {
        public Kind Kind;
        public RectInt Area;

        /// How far every spot is from where it starts, and how much will grow there in the end.
        public float[] Distance;
        public byte[] Limit;
        public float Speed;
        public float Front;
        public float End;
    }

    private static Growth _instance;
    private readonly List<Wave> _waves = new();
    private readonly List<(Transform plant, Vector3 size, float since)> _waiting = new();
    private Texture2D _map;
    private bool _changed;
    private float _nextNote;
    private int _note;

    public static bool IsBusy => _instance._waves.Count > 0 || _instance._waiting.Count > 0;

    public static void Create(Transform parent, global::Island island)
    {
        _instance = new GameObject("Growth").AddComponent<Growth>();
        _instance.transform.SetParent(parent);
        _instance._map = new Texture2D(Side, Side, TextureFormat.RG16, false, true) {wrapMode = TextureWrapMode.Clamp};
        var empty = _instance._map.GetRawTextureData<byte>();
        for (var i = 0; i < empty.Length; i++) empty[i] = 0;
        _instance._map.Apply();
        Shader.SetGlobalTexture("_GrowthMap", _instance._map);
        Shader.SetGlobalTexture("_GrowthAsh", island.ashMaterial.GetTexture(GroundTexture));
        Shader.SetGlobalTexture("_GrowthGrass", island.grassMaterial.GetTexture(GroundTexture));
        Shader.SetGlobalVector(Area, new Vector4(Corner.x, Corner.y, 1f / Side, 1f / Side));
    }

    private void OnDestroy()
    {
        Shader.SetGlobalVector(Area, Vector4.zero);
        Destroy(_map);
    }

    // ---- Spreading ------------------------------------------------------------------------------

    /// A round patch.
    public static void Patch(Kind kind, Vector3 middle, float radius, float seconds)
    {
        var size = Vector3.one * (radius + Soft) * 2f;
        _instance.Begin(kind, new Bounds(middle, size), new[] {middle}, radius, seconds);
    }

    /// Covers everything within the bounds, beginning at some places.
    public static void Cover(Kind kind, Bounds bounds, IEnumerable<Vector3> from, float seconds)
    {
        bounds.Expand(6f);
        _instance.Begin(kind, bounds, from.DefaultIfEmpty(bounds.center).ToArray(), float.MaxValue, seconds);
    }

    private void Begin(Kind kind, Bounds bounds, Vector3[] from, float radius, float seconds)
    {
        var min = Vector2Int.Max(Vector2Int.zero, Cell(bounds.min));
        var max = Vector2Int.Min(Vector2Int.one * (Side - 1), Cell(bounds.max));
        var wave = new Wave {Kind = kind, Area = new RectInt(min, max - min + Vector2Int.one)};
        var count = wave.Area.width * wave.Area.height;
        wave.Distance = new float[count];
        wave.Limit = new byte[count];
        for (var i = 0; i < count; i++)
        {
            var place = Corner + min + new Vector2(i % wave.Area.width + .5f, i / wave.Area.width + .5f);
            var nearest = float.MaxValue;
            foreach (var spot in from) nearest = Mathf.Min(nearest, (new Vector2(spot.x, spot.z) - place).sqrMagnitude);
            wave.Distance[i] = Mathf.Sqrt(nearest);
            wave.Limit[i] = (byte) (255f * Mathf.Clamp01((radius - wave.Distance[i]) / Soft + .5f));
            if (wave.Limit[i] > 0) wave.End = Mathf.Max(wave.End, wave.Distance[i]);
        }

        wave.End += Soft;
        wave.Speed = wave.End / Mathf.Max(.01f, seconds);
        if (Story.Instance.Restoring || seconds <= 0f) wave.Front = wave.End;
        Paint(wave);
        if (wave.Front < wave.End) _waves.Add(wave);
    }

    private static Vector2Int Cell(Vector3 place) => Vector2Int.FloorToInt(new Vector2(place.x, place.z) - Corner);

    private void Paint(Wave wave)
    {
        var map = _map.GetRawTextureData<byte>();
        for (var i = 0; i < wave.Distance.Length; i++)
        {
            var grown = (wave.Front - wave.Distance[i]) / Soft;
            if (grown <= 0f) continue;
            var value = (byte) Mathf.Min(wave.Limit[i], grown * 255f);
            var spot = ((wave.Area.y + i / wave.Area.width) * Side + wave.Area.x + i % wave.Area.width) * 2 + (int) wave.Kind;
            if (map[spot] < value) map[spot] = value;
        }

        _changed = true;
    }

    // ---- Plants ---------------------------------------------------------------------------------

    /// How green it is at a place, from 0 to 1.
    private float GreenAt(Vector3 place)
    {
        var cell = Cell(place);
        if (cell.x < 0 || cell.y < 0 || cell.x >= Side || cell.y >= Side) return 1f;
        return _map.GetRawTextureData<byte>()[(cell.y * Side + cell.x) * 2 + (int) Kind.Grass] / 255f;
    }

    /// Comes up out of the ground when the green gets there.
    public static void Sprout(Transform plant)
    {
        if (Story.Instance.Restoring) return;
        _instance._waiting.Add((plant, plant.localScale, Time.time));
        plant.localScale = Vector3.zero;
    }

    private void Update()
    {
        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            _waves[i].Front += _waves[i].Speed * Time.deltaTime;
            Paint(_waves[i]);
            if (_waves[i].Front >= _waves[i].End) _waves.RemoveAt(i);
        }

        if (_changed) _map.Apply(false);
        _changed = false;

        for (var i = _waiting.Count - 1; i >= 0; i--)
        {
            var (plant, size, since) = _waiting[i];
            if (plant && GreenAt(plant.position) < .6f && Time.time - since < 25f) continue;
            _waiting.RemoveAt(i);
            if (!plant) continue;
            plant.localScale = size;
            Props.Pop(plant.gameObject, .7f);
            if (Time.time < _nextNote) continue;
            _nextNote = Time.time + .13f;
            Sounds.Play("grow", .3f, Notes[_note++ % Notes.Length] * .8f, plant.position);
        }
    }
}
