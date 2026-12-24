using AfterTheFire;
using System;
using UnityEngine;
using UnityEngine.Serialization;

public class NpcIdle : MonoBehaviour, IPlayerZone
{
    [SerializeField] private string quest1Instructions =
        "We need # beetles to finish our stew! Maybe check with our neighbours?";

    [SerializeField] private string quest1Success = "Look! Everyone came to our party to thank you for helping them!";

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (mode == PlayerMode.Ball) TutorialManager.Instance.ApproachedNpc();
        else NpcCamera.Instance.FocusOnNpc(transform);
    }

    public void OnPlayerStay(PlayerMode mode)
    {
        if (mode != PlayerMode.Walking) return;
        var game = GameManager.Instance;
        var left = game.quest1BeetlesToCollect - game.Quest1Progress;
        UIManager.Instance.SetSubtitle(game.Quest1AllBeetlesCollected
            ? quest1Success
            : quest1Instructions.Replace("#", left.ToString()));
    }

    public void OnPlayerExit(PlayerMode mode)
    {
        NpcCamera.Instance.Reset();
        UIManager.Instance.ClearSubtitle();
    }
}
