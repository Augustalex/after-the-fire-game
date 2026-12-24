using UnityEngine;

/// A camera position for scenes. It drifts slowly, so that nothing looks frozen, and can glide in from where the camera was.
public class Viewpoint : MonoBehaviour
{
    private Vector3 _from;
    private Vector3 _at;
    private Vector3 _drift;
    private Vector3 _oldPosition;
    private Quaternion _oldRotation;
    private float _glide;
    private float _age;

    public void Set(Vector3 from, Vector3 at, Vector3 drift, float glide)
    {
        (_oldPosition, _oldRotation) = (Camera.main.transform.position, Camera.main.transform.rotation);
        (_from, _at, _drift, _glide, _age) = (from, at, drift, glide, 0f);
        Update();
    }

    /// Where it looks, for following something.
    public void LookAt(Vector3 at) => _at = at;

    private void Update()
    {
        _age += Time.deltaTime;
        var position = _from + _drift * _age;
        var rotation = Quaternion.LookRotation(_at - position);
        var t = _glide <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, _age / _glide);
        transform.SetPositionAndRotation(Vector3.Lerp(_oldPosition, position, t), Quaternion.Slerp(_oldRotation, rotation, t));
    }
}
