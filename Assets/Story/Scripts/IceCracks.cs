using UnityEngine;

/// Stars of cracks where something heavy has landed on the ice. Ice.shader draws them.
public static class IceCracks
{
    private const int Most = 24;
    private const float Biggest = 5.5f;

    private static readonly int StarsId = Shader.PropertyToID("_IceStars");
    private static readonly int CountId = Shader.PropertyToID("_IceStarCount");
    private static readonly Vector4[] Stars = new Vector4[Most];
    private static int _count, _next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        _count = _next = 0;
        Send();
    }

    /// Hitting the same place again makes the star that is there bigger.
    public static void Add(Vector3 position, float size)
    {
        var at = new Vector2(position.x, position.z);
        for (var i = 0; i < _count; i++)
        {
            if ((new Vector2(Stars[i].x, Stars[i].y) - at).magnitude > .4f + Stars[i].z * .25f) continue;
            Stars[i].z = Mathf.Min(Biggest, Stars[i].z + size * .4f);
            Send();
            return;
        }

        Stars[_next] = new Vector4(at.x, at.y, size, Random.Range(0f, 6.28f));
        _next = (_next + 1) % Most;
        _count = Mathf.Max(_count, _next == 0 ? Most : _next);
        Send();
    }

    private static void Send()
    {
        Shader.SetGlobalVectorArray(StarsId, Stars);
        Shader.SetGlobalInteger(CountId, _count);
    }
}
