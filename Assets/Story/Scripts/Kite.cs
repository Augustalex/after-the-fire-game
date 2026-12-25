using System.Linq;
using AfterTheFire;
using Unity.Transforms;
using UnityEngine;

/// The kite that carries the hedgehog. BallMoveSystem flies, and this shows it: the cloth, the string, the tail, and the
/// warm air over the hearths.
public class Kite : MonoBehaviour
{
    private const int TailParts = 9;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private const float Length = 2.7f;

    private Transform _cloth;
    private LineRenderer _string;
    private LineRenderer _tail;
    private readonly Vector3[] _tailAt = new Vector3[TailParts];
    private float _out;
    private Vector3 _way = Vector3.forward;
    private float _lean;

    public static bool IsFlying => GameWorld.IsAlive && GameWorld.GetPlayer<Ball>().Gliding;

    /// How long it has been in the air.
    public float Flown { get; private set; }

    public static Kite Create(Vector3[] hearths)
    {
        var kite = new GameObject("KiteOfTheHedgehog").AddComponent<Kite>();
        kite.transform.SetParent(Story.Instance.transform);
        kite._cloth = Props.Add("Kite", Vector3.zero, 0f, 1f, false).transform;
        kite._cloth.SetParent(kite.transform);

        // The player always sees the shaded side, and the sun should shine through it.
        foreach (var part in kite._cloth.GetComponentsInChildren<Renderer>())
        foreach (var material in part.materials)
            material.SetColor(BaseColor, material.GetColor(BaseColor) * 1.75f);
        kite._string = kite.Line("String", .05f, .05f, Ui.Cream);
        kite._tail = kite.Line("Tail", .16f, .1f, new Color(.93f, .66f, .2f));
        kite._tail.positionCount = TailParts;
        foreach (var hearth in hearths) kite.Warm(hearth);
        kite.Hide();
        return kite;
    }

    private LineRenderer Line(string part, float from, float to, Color colour)
    {
        var line = new GameObject(part).AddComponent<LineRenderer>();
        line.transform.SetParent(transform);
        line.sharedMaterial = Story.Instance.assets.smoke;
        (line.startWidth, line.endWidth) = (from, to);
        line.startColor = line.endColor = colour;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return line;
    }

    /// Sparks that drift up show where the air rises.
    private void Warm(Vector3 hearth)
    {
        var air = new GameObject("WarmAir").AddComponent<ParticleSystem>();
        air.transform.SetParent(transform);
        air.transform.SetPositionAndRotation(hearth + Vector3.up * 2.5f, Quaternion.Euler(-90f, 0f, 0f));
        var main = air.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(.14f, .32f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .8f, .4f, .8f), new Color(1f, 1f, 1f, .5f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = air.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 3f;
        shape.radius = 2.2f;
        var swirl = air.velocityOverLifetime;
        swirl.enabled = true;
        swirl.orbitalZ = 1.1f;
        var shrink = air.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .1f));
        var emission = air.emission;
        emission.rateOverTime = 9f;
        air.GetComponent<ParticleSystemRenderer>().sharedMaterial = Story.Instance.assets.smoke;
    }

    private void Hide()
    {
        _cloth.gameObject.SetActive(false);
        _string.enabled = _tail.enabled = false;
    }

    private void LateUpdate()
    {
        if (!GameWorld.IsAlive) return;
        var flying = IsFlying;
        Flown = flying ? Flown + Time.deltaTime : 0f;
        if (flying && _out <= 0f)
        {
            Sounds.Vary("cloth", .7f);
            Sounds.Vary("whoosh", .3f, .8f);
        }

        var was = _out;
        _out = Mathf.MoveTowards(_out, flying ? 1f : 0f, Time.deltaTime / (flying ? .22f : .15f));
        if (_out <= 0f)
        {
            if (was > 0f) Hide();
            return;
        }

        Vector3 player = GameWorld.GetPlayer<LocalToWorld>().Position;
        Vector3 velocity = GameWorld.GetPlayer<Unity.Physics.PhysicsVelocity>().Linear;
        var radius = GameWorld.GetPlayer<LocalTransform>().Scale * .5f;
        var flat = new Vector3(velocity.x, 0f, velocity.z);
        if (flat.magnitude > 1f)
        {
            var turn = Vector3.SignedAngle(_way, flat, Vector3.up);
            _lean = Mathf.Lerp(_lean, Mathf.Clamp(-turn * 1.6f, -38f, 38f), Time.deltaTime * 6f);
            _way = Vector3.Slerp(_way, flat.normalized, 1f - Mathf.Exp(-Time.deltaTime * 6f)).normalized;
        }

        // Above and a little ahead, tilted into the wind like a sail.
        var grown = 1f - (1f - _out) * (1f - _out);
        var flutter = Mathf.Sin(Time.time * 9f) * 2.5f + Mathf.Sin(Time.time * 5.3f) * 2f;
        var place = player + Vector3.up * (radius + Length * grown) + _way * (.9f * grown);
        var facing = Quaternion.LookRotation(_way) * Quaternion.Euler(52f + flutter, 0f, _lean);
        _cloth.gameObject.SetActive(true);
        _cloth.SetPositionAndRotation(place, facing);
        _cloth.localScale = Vector3.one * (1.25f * grown);

        _string.enabled = _tail.enabled = true;
        _string.positionCount = 3;
        _string.SetPosition(0, place + facing * new Vector3(0f, .9f, 0f));
        _string.SetPosition(1, player + Vector3.up * radius * .8f);
        _string.SetPosition(2, place + facing * new Vector3(0f, -1.3f, 0f));

        // The tail follows, one piece after the other.
        var end = place + facing * new Vector3(0f, -1.85f * grown, 0f);
        for (var i = 0; i < TailParts; i++)
        {
            if (was <= 0f) _tailAt[i] = end;
            var before = i == 0 ? end : _tailAt[i - 1];
            var wish = _tailAt[i] + new Vector3(Mathf.Sin(Time.time * 7f - i) * .5f, -1.2f, Mathf.Cos(Time.time * 6f - i) * .5f) * Time.deltaTime;
            _tailAt[i] = before + Vector3.ClampMagnitude(wish - before, i == 0 ? 0f : .34f);
            _tail.SetPosition(i, _tailAt[i]);
        }
    }
}
