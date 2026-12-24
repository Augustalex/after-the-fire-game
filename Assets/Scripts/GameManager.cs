using Core;
using UnityEngine;

/// Points at the things in the scene that many scripts need.
public class GameManager : MonoSingleton<GameManager>
{
    public PlayerInventory playerInventory;
    public PlayerModeController player;
}
