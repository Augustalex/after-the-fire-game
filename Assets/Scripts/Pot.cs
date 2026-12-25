using System.Collections;
using AfterTheFire;
using Unity.Transforms;
using UnityEngine;

/// The cauldron at home. Takes the beetles the player brings.
public class Pot : MonoBehaviour
{
    private const int MaxSize = 4;
    private const float Reach = 4f;
    private static readonly int Size = Animator.StringToHash("Size");

    [SerializeField] private ParticleSystem stewParticles;
    [SerializeField] private ParticleSystem stewSplashParticles;
    [SerializeField] private ParticleSystem fireworks;

    private Animator _animator;
    private ParticleSystem.EmissionModule _bubbles;

    public static Pot Instance { get; private set; }

    /// How many beetles are in the stew.
    public int Beetles { get; private set; }
    public bool IsBusy { get; private set; }

    private void Awake()
    {
        Instance = this;
        _animator = GetComponentInChildren<Animator>();
        _bubbles = stewParticles.emission;
        ShowStew();
    }

    public void Restore(int beetles)
    {
        Beetles = beetles;
        ShowStew();
    }

    /// The player is close enough to throw something in.
    public bool IsNear => ((Vector3) GameWorld.GetPlayer<LocalToWorld>().Position - transform.position).magnitude < Reach;

    public void TakeBeetles()
    {
        if (!IsBusy) StartCoroutine(AddBeetles());
    }

    /// The flames under the pot.
    public void SetFire(bool burning)
    {
        foreach (var fire in GetComponentsInChildren<ParticleSystem>(true))
        {
            if (fire.name != "Fire Particle") continue;
            if (burning) fire.Play();
            else fire.Stop();
        }
    }

    public void LaunchFireworks() => fireworks.Play();

    private IEnumerator AddBeetles()
    {
        IsBusy = true;
        var inventory = GameManager.Instance.playerInventory;
        var inside = transform.position + Vector3.up * .9f;
        yield return Story.Instance.HandOver(inventory.GetWorms(), () =>
        {
            inventory.ConsumeWorm();
            return Props.Add("Beetle", inside, 0f, 1f, false);
        }, _ => (inside, Quaternion.identity), inside, (_, beetle) => Splash(beetle));
        IsBusy = false;
    }

    private void Splash(GameObject beetle)
    {
        Destroy(beetle);
        Beetles++;
        ShowStew();
        stewSplashParticles.Play();
        SfxManager.Instance.PlaySfx("splash", 1f, true);
        Sounds.Play("grow", .5f, .8f + Beetles * .15f);
    }

    private void ShowStew()
    {
        _animator.SetInteger(Size, Mathf.Min(MaxSize, Beetles));
        _bubbles.enabled = Beetles > 0;
        _bubbles.rateOverTime = Beetles;
    }
}
