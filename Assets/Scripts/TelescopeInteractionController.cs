using AfterTheFire;
using UnityEngine;

/// The telescope on Mt. Winter. Press the key to look at the stars, and once more to stop.
public class TelescopeInteractionController : MonoBehaviour, IPlayerZone
{
    private SkyQuad _sky;
    private bool _telescopeOn;
    private bool _isNear;

    private void Awake() => _sky = GetComponentInChildren<SkyQuad>();

    private void Start()
    {
        _sky.SetFadedOut();
        Story.Instance.Offers.Add((What, Toggle));
    }

    /// There is nothing to see until the lens is back.
    private string What()
    {
        if (!_isNear || !Story.Instance.Knows("knows the truth")) return null;
        if (Story.Instance.Knows("counts stars")) return "Press {use} to count shooting stars";
        return _telescopeOn ? "Press {use} to stop looking" : "Press {use} to look at the stars";
    }

    private void Toggle()
    {
        if (Story.Instance.Knows("counts stars")) Story.Instance.LookForStars();
        else if (_telescopeOn) TurnOff();
        else TurnOn();
    }

    private void TurnOn()
    {
        _telescopeOn = true;
        CameraModeController.Instance.SetToTelescopeCamera();
        _sky.FadeIn();
    }

    public void TurnOff()
    {
        if (!_telescopeOn) return;

        _telescopeOn = false;
        CameraModeController.Instance.SetToPlayerCamera();
        _sky.FadeOut();
    }

    public void OnPlayerEnter(PlayerMode mode) => _isNear = mode == PlayerMode.Walking;

    public void OnPlayerExit(PlayerMode mode)
    {
        if (mode != PlayerMode.Walking) return;
        _isNear = false;
        TurnOff();
    }
}
