using AfterTheFire;
using System;
using System.Collections;
using System.Collections.Generic;
using quests;
using TMPro;
using UnityEngine;

public class BridgeSign : MonoBehaviour, IPlayerZone
{
    public BridgeQuestComponent npcBridgeQuest;
    
    public TMP_Text count;
    
    private Bridge _bridge;
    
    void Start()
    {
        _bridge = GetComponentInParent<Bridge>();
    }

    void Update()
    {
        count.text = $"x{npcBridgeQuest.WoodNeeded()}";
    }

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (!npcBridgeQuest.Completed()) return;

        SfxManager.Instance.PlaySfx("seedPickup", 0.6f);
        _bridge.Toggle();
        SfxManager.Instance.PlaySfx("splash", 0.6f);
        Destroy(gameObject);
    }
}
