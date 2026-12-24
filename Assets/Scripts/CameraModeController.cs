using System.Collections;
using System.Collections.Generic;

using Core;
using UnityEngine;

public class CameraModeController : MonoSingleton<CameraModeController>
{
    [SerializeField] private Unity.Cinemachine.CinemachineVirtualCamera introCamera;

    [SerializeField] private Unity.Cinemachine.CinemachineVirtualCamera playerCamera;

    [SerializeField] private Unity.Cinemachine.CinemachineVirtualCamera telescopeCamera;

    [SerializeField] private Unity.Cinemachine.CinemachineVirtualCamera npcCamera;

    /// SnowCamera steers this camera, so the parts that Cinemachine would steer it with have to go.
    protected override void CustomAwake()
    {
        foreach (var part in playerCamera.GetComponentsInChildren<Unity.Cinemachine.CinemachineComponentBase>())
            DestroyImmediate(part);
        foreach (var part in playerCamera.GetComponents<Unity.Cinemachine.CinemachineExtension>()) part.enabled = false;
        playerCamera.Follow = null;
        playerCamera.LookAt = null;
        playerCamera.gameObject.AddComponent<SnowCamera>();
    }

    public void SetToPlayerCamera()
    {
        if (introCamera)
        {
            introCamera.Priority = 0;
        }

        if (telescopeCamera)
        {
            telescopeCamera.Priority = 0;
        }

        if (npcCamera)
        {
            npcCamera.Priority = 0;
        }

        playerCamera.Priority = 1;
    }

    public void SetToTelescopeCamera()
    {
        if (introCamera)
        {
            introCamera.Priority = 0;
        }

        if (playerCamera)
        {
            playerCamera.Priority = 0;
        }

        if (npcCamera)
        {
            npcCamera.Priority = 0;
        }

        telescopeCamera.Priority = 1;
    }

    public void SetToNpcCamera()
    {
        if (introCamera)
        {
            introCamera.Priority = 0;
        }

        if (playerCamera)
        {
            playerCamera.Priority = 0;
        }

        if (telescopeCamera)
        {
            telescopeCamera.Priority = 0;
        }

        npcCamera.Priority = 1;
    }
}