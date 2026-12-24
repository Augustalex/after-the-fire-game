using AfterTheFire;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TelescopeInteractionController : MonoBehaviour, IPlayerZone
{
    private SkyQuad _sky;
    private bool _telescopeOn;

    void Awake()
    {
        _sky = GetComponentInChildren<SkyQuad>();
    }

    private void Start()
    {
        _sky.SetFadedOut();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.T))
        {
            if (_telescopeOn)
            {
                TurnOff();
            }
            else
            {
                TurnOn();
            }
        }
    }

    private void TurnOn()
    {
        if (_telescopeOn) return;
        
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

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (mode == PlayerMode.Walking) TurnOn();
        else TurnOff();
    }

    public void OnPlayerExit(PlayerMode mode)
    {
        if (mode == PlayerMode.Walking) TurnOff();
    }
}
