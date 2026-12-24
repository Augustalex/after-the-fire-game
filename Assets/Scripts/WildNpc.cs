using AfterTheFire;
using UnityEngine;

/// A wandering hedgehog out in the snow. Its body and position belong to an entity; this is the visible part.
public class WildNpc : MonoBehaviour, IPlayerZone
{
    private void Awake()
    {
        foreach (var body in GetComponents<Rigidbody>()) Destroy(body);
        foreach (var source in GetComponentsInChildren<Collider>()) source.enabled = false;
    }

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (mode == PlayerMode.Walking) Story.Instance.MeetWanderer(transform);
        else TutorialManager.Instance.ApproachedNpc();
    }
}
