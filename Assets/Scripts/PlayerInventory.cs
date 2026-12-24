using System;
using AfterTheFire;
using UnityEngine;
using Items = AfterTheFire.Inventory;

/// Gives quests and UI access to the inventory on the player entity.
public class PlayerInventory : MonoBehaviour
{
    public event Action Updated;

    private void Update()
    {
        if (!CheatEngine.Instance.Cheating()) return;
        if (Input.GetKeyDown(KeyCode.F)) GameManager.Instance.OnIslandCompleted();
        if (Input.GetKeyDown(KeyCode.X)) RegisterPickedUpWorm();
        if (Input.GetKeyDown(KeyCode.Z)) Change((ref Items i) => i.Logs++);
        if (Input.GetKeyDown(KeyCode.C)) Change((ref Items i) => i.PineCones++);
    }

    public int GetCones() => State.PineCones;
    public int GetLogs() => State.Logs;
    public int GetWorms() => State.Beetles;

    /// The simulation has already counted the item.
    public void ShowPickedUp(ItemKind kind)
    {
        if (kind == ItemKind.Log) TutorialManager.Instance.CollectedLogs();
        else TutorialManager.Instance.PickedUpPineCone();
        Refresh();
    }

    public void RegisterPickedUpWorm()
    {
        // This starts an animation that ends by calling IncreaseBugWithOne
        UIManager.Instance.GetABug();
        SfxManager.Instance.PlaySfx("gettingBug");
    }

    public void IncreaseBugWithOne() => Change((ref Items i) => i.Beetles++);

    public void ConsumeWorm() => Change((ref Items i) => i.Beetles--);

    public int ConsumeWoodUpToAmount(int amount)
    {
        var taken = Math.Min(GetLogs(), amount);
        Change((ref Items i) => i.Logs -= taken);
        return taken;
    }

    public void Refresh() => Updated?.Invoke();

    private static Items State => GameWorld.IsAlive ? GameWorld.GetPlayer<Items>() : default;

    private delegate void Edit(ref Items inventory);

    private void Change(Edit edit)
    {
        var inventory = GameWorld.GetPlayer<Items>();
        edit(ref inventory);
        GameWorld.SetPlayer(inventory);
        Refresh();
    }
}
