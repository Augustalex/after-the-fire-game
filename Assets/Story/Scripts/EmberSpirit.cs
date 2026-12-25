using AfterTheFire;
using Unity.Transforms;
using UnityEngine;

/// The little star that fell. Hovers, flees, and rides on top of the snowball.
public class EmberSpirit : MonoBehaviour
{
    private const float RunSpeed = 24f;

    private Vector3 _place;
    private bool _riding;

    public bool IsMoving => !_riding && (transform.position - _place).sqrMagnitude > .3f;

    public static EmberSpirit Create()
    {
        var ember = Instantiate(Story.Instance.assets.Find("Ember"), Story.Instance.transform).AddComponent<EmberSpirit>();
        ember.name = "Ember";
        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(ember.transform, false);
        light.color = new Color(1f, .6f, .25f);
        light.range = 11f;
        light.intensity = 7f;
        ember.gameObject.SetActive(false);
        return ember;
    }

    public void Appear(Vector3 place)
    {
        var wasGone = !gameObject.activeSelf;
        gameObject.SetActive(true);
        _riding = false;
        _place = place;
        if (!wasGone && !Story.Instance.Restoring) return;
        transform.position = place;
        transform.localScale = Vector3.one;
        Props.Pop(gameObject);
    }

    public void RunTo(Vector3 place)
    {
        _riding = false;
        _place = place;
    }

    public void Ride() => _riding = true;

    /// Fades away like a spark.
    public void Leave()
    {
        if (gameObject.activeSelf && !Story.Instance.Restoring) Firework.Sparkle(transform.position, 0, 12);
        gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        var position = transform.position;
        if (_riding && GameWorld.IsAlive)
        {
            var player = GameWorld.GetPlayer<LocalToWorld>().Position;
            var radius = GameWorld.GetPlayer<LocalTransform>().Scale * .5f;
            _place = (Vector3) player + Vector3.up * (radius + .55f);
            position = Vector3.Lerp(position, _place, 1f - Mathf.Exp(-Time.deltaTime * 18f));
        }
        else
        {
            var target = _place + Vector3.up * (Mathf.Sin(Time.time * 2.5f) * .15f);
            var step = Mathf.Min(RunSpeed, (target - position).magnitude * 6f) * Time.deltaTime;
            position = Vector3.MoveTowards(position, target, step);
        }

        transform.position = position;
        if (!Camera.main) return;

        var toCamera = Camera.main.transform.position - position;
        var yaw = Mathf.Atan2(toCamera.x, toCamera.z) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, yaw, Mathf.Sin(Time.time * 4f) * 8f);
    }
}
