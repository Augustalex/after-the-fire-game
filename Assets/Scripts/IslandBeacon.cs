using AfterTheFire;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class IslandBeacon : MonoBehaviour, IPlayerZone
{
    public enum IslandTag
    {
        Home,
        Island_1,
        ArtistIsland,
        Island_2,
        Island_3
    }

    public IslandTag islandTag;
    private IslandInfo _islandInfo;

    private void Awake() => _islandInfo = GetComponentInParent<IslandInfo>();

    public static IslandBeacon Find(IslandTag tag) =>
        FindObjectsByType<IslandBeacon>().FirstOrDefault(beacon => beacon.islandTag == tag);

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (mode == PlayerMode.Ball) IslandWelcomeScreenController.Instance.Show(_islandInfo);
    }
}
