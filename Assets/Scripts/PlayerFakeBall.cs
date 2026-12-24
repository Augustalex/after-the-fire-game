using UnityEngine;

/// The visible snow around the hedgehog. The camera follows this object.
public class PlayerFakeBall : MonoBehaviour
{
    private MeshRenderer _renderer;

    private void Awake() => _renderer = GetComponent<MeshRenderer>();

    public void Show(Vector3 position, Quaternion rotation, float scale, bool visible)
    {
        transform.SetPositionAndRotation(position, rotation);
        transform.localScale = Vector3.one * scale;
        _renderer.enabled = visible;
    }
}
