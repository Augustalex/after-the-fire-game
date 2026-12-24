using AfterTheFire;
using UnityEngine;
using Random = UnityEngine.Random;

/// A lost hedgehog out in the snow. Its body and position belong to an entity; this is the visible part.
public class WildNpc : MonoBehaviour, IPlayerZone
{
    private static readonly string[] Texts =
    {
        "Got lost? I think I've seen some signs around here, they usually point towards home.",
        "Did you know trees drop pine cones if you hit them with enough snow?"
    };

    private string _text;
    private Transform _player;

    private void Awake()
    {
        foreach (var body in GetComponents<Rigidbody>()) Destroy(body);
        foreach (var source in GetComponentsInChildren<Collider>()) source.enabled = false;
        _player = FindFirstObjectByType<PlayerModeController>().hogRoot.transform;
    }

    public void OnPlayerStay(PlayerMode mode)
    {
        if (mode != PlayerMode.Walking) return;
        _text ??= Texts[Random.Range(0, Texts.Length)];

        var direction = Vector3.ProjectOnPlane(_player.position - transform.position, Vector3.up);
        if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);
        UIManager.Instance.SetSubtitle(_text);
    }

    public void OnPlayerExit(PlayerMode mode)
    {
        _text = null;
        UIManager.Instance.ClearSubtitle();
    }
}
