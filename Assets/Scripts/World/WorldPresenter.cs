using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

/// Shows what happened in the entity world: sounds, particles, camera shake, texts and animated characters.
[DefaultExecutionOrder(-50)]
public class WorldPresenter : MonoBehaviour
{
    private readonly Dictionary<Entity, WildNpc> _npcs = new();
    private Dictionary<Entity, DeadTree> _deadTrees;
    private Dictionary<Entity, Island> _islands;
    private ProceduralLandscapeGenerator _source;
    private PlayerModeController _player;
    private PlayerBallEffects _ball;
    private PlayerInventory _inventory;
    private TreePlanter _planter;
    private SnowCamera _camera;
    private EntityQuery _npcBodies;

    public void Setup(ProceduralLandscapeGenerator source)
    {
        _source = source;
        _player = FindFirstObjectByType<PlayerModeController>();
        _ball = _player.ballRoot.GetComponent<PlayerBallEffects>();
        _inventory = _player.GetComponent<PlayerInventory>();
        _planter = _player.GetComponent<TreePlanter>();
        _islands = FindObjectsByType<Island>().ToDictionary(i => i.Entity);
        _deadTrees = _islands.Values.SelectMany(i => i.trees).ToDictionary(t => t.Entity);
        _npcBodies = GameWorld.Entities.CreateEntityQuery(typeof(WildNpcBody));
    }

    private void LateUpdate()
    {
        if (!GameWorld.IsAlive) return;
        UpdateNpcs();
        _player.SyncWithEntity();
        UpdateDeadTrees();

        foreach (var change in Drain<GameEvent>()) Show(change);
        foreach (var change in Drain<ZoneEvent>())
        {
            if (ZoneProxy.Find(change.Zone) is not { } listener) continue;
            if (change.Change == ZoneChange.Entered) listener.OnPlayerEnter(change.Mode);
            else listener.OnPlayerExit(change.Mode);
        }
    }

    /// Handlers may change entities, which would invalidate the buffer, so take a copy first.
    private static T[] Drain<T>() where T : unmanaged, IBufferElementData
    {
        var buffer = GameWorld.Entities.GetBuffer<T>(GameWorld.Player);
        if (buffer.Length == 0) return System.Array.Empty<T>();
        var events = buffer.AsNativeArray().ToArray();
        buffer.Clear();
        return events;
    }

    /// Lost hedgehogs are skinned and animated, which Entities can't draw, so each gets a GameObject.
    private void UpdateNpcs()
    {
        if (_npcBodies.CalculateEntityCount() == _npcs.Count) return;
        using var entities = _npcBodies.ToEntityArray(Allocator.Temp);
        foreach (var entity in entities)
        {
            if (_npcs.ContainsKey(entity)) continue;
            var body = GameWorld.Entities.GetComponentData<LocalTransform>(entity);
            var npc = Instantiate(_source.wildNpcTemplate, body.Position, body.Rotation).GetComponent<WildNpc>();
            _npcs[entity] = npc;
            ZoneProxy.Register(entity, npc);
        }
    }

    private void UpdateDeadTrees()
    {
        foreach (var (entity, tree) in _deadTrees.ToArray())
        {
            if (!GameWorld.Entities.Exists(entity))
            {
                _deadTrees.Remove(entity);
                tree.BreakUp();
                Destroy(tree.gameObject);
            }
            else if (tree.Shaking)
            {
                tree.transform.rotation = GameWorld.Entities.GetComponentData<LocalTransform>(entity).Rotation;
                tree.Shaking = GameWorld.Entities.GetComponentData<Sway>(entity).Active ||
                               GameWorld.Entities.GetComponentData<AfterTheFire.DeadTree>(entity).IsFalling;
            }
        }
    }

    private void Show(GameEvent change)
    {
        var volume = change.Strength * .05f;
        var onIce = change.Ground == GroundType.Ice;
        switch (change.Type)
        {
            case GameEventType.Landed when onIce:
                HitIce(change.Position, change.Strength / 30f);
                break;
            case GameEventType.Landed:
                _ball.Burst(change.Position);
                ShakeCamera(change.Strength * .025f);
                SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", Mathf.Min(.25f, change.Strength * .012f), .7f);
                break;
            case GameEventType.Jumped:
                if (onIce)
                {
                    Sounds.Vary("tick", .4f);
                    break;
                }

                SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .12f, change.Strength > 1f ? 1.5f : 1.8f);
                break;
            case GameEventType.Slammed when onIce:
                HitIce(change.Position, 1.2f);
                ShakeCamera(.9f);
                break;
            case GameEventType.Slammed:
                _ball.Burst(change.Position, 1f + change.Strength * .4f);
                ShakeCamera(.5f + change.Strength * .15f);
                SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .7f, .55f);
                SfxManager.Instance.PlaySfxWithPitch("collideWithTree", .25f, .45f);
                break;
            case GameEventType.SnowballThrown:
                SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .15f, 2.2f);
                break;
            case GameEventType.SnowballLanded:
                _ball.Burst(change.Position, .6f);
                SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .25f, 1.4f);
                break;
            case GameEventType.SnowBurst:
                _ball.Burst(change.Position);
                break;
            case GameEventType.HitHard:
                SfxManager.Instance.PlaySfxWithPitch("collideWithTree", change.Strength * .01f, .2f);
                break;
            case GameEventType.BecameBall:
                _player.ShowBall();
                _ball.Burst(change.Position);
                break;
            case GameEventType.StartedWalking:
                _player.ShowWalking();
                break;
            case GameEventType.IntroEnded:
                CameraModeController.Instance.SetToPlayerCamera();
                break;

            case GameEventType.TreeConeReleased:
                ShakeCamera(.35f);
                SfxManager.Instance.PlaySfx("collideWithTreeSeedDrop");
                TutorialManager.Instance.ShookTree();
                break;
            case GameEventType.TreeAlreadyHarvested:
                ShakeCamera(.35f);
                SfxManager.Instance.PlaySfx("collideWithTree", volume, true);
                TutorialManager.Instance.AlreadyCollectedPineCone();
                break;
            case GameEventType.TreeHitTooSoftly:
                TutorialManager.Instance.HitTree();
                SfxManager.Instance.PlaySfx("collideWithTree", volume, true);
                break;
            case GameEventType.SignHit:
                ShakeCamera(.35f);
                SfxManager.Instance.PlaySfx("collideWithTree", volume, true);
                break;

            case GameEventType.FireExtinguished:
                _deadTrees[change.Source].PutOut();
                SfxManager.Instance.PlaySfx("collideWithTreeFire", .6f, true);
                _ball.Burst(change.Position);
                break;
            case GameEventType.FireHitWithoutSnow:
                _deadTrees[change.Source].Shake();
                SfxManager.Instance.PlaySfx("collideWithTree", volume, true);
                break;
            case GameEventType.DeadTreeFelled:
                _deadTrees[change.Source].Fell();
                SfxManager.Instance.PlaySfx("collideWithTree", volume, true);
                break;
            case GameEventType.DeadTreeLanded:
                _deadTrees[change.Source].Land(change.Strength);
                ShakeCamera(.2f + change.Strength * .15f);
                break;

            case GameEventType.ItemCollected:
                SfxManager.Instance.PlaySfx("seedPickup", .6f);
                _inventory.ShowPickedUp((ItemKind) (int) change.Strength);
                Props.PickUp((ItemKind) (int) change.Strength, change.Position);
                break;
            case GameEventType.TreePlanted:
                _planter.ShowPlanted(change.Position);
                _inventory.Refresh();
                break;
            case GameEventType.IslandFertile:
                _islands[change.Source].ShowFertile();
                break;
            case GameEventType.IslandGreen:
                _islands[change.Source].ShowGreen(_planter.Planted);
                break;
        }
    }

    /// Clear ice rings. When something lands really hard it cracks.
    private void HitIce(Vector3 position, float strength)
    {
        ShakeCamera(strength * .7f);
        var hard = strength > .75f;
        Sounds.Vary(hard ? "crack" : "ice", Mathf.Clamp(strength * 1.1f, .2f, .9f));
        if (strength > .45f) IceCracks.Add(position, .6f + strength * 1.5f);
    }

    private void ShakeCamera(float strength)
    {
        // The camera is set up after the world.
        if (!_camera) _camera = FindFirstObjectByType<SnowCamera>();
        if (_camera) _camera.Shake(strength);
    }
}
