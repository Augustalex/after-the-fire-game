using System.Collections;
using AfterTheFire;
using UnityEngine;

/// The cauldron at home. Takes the beetles the player brings.
public class Pot : MonoBehaviour, IPlayerZone
{
    private const int MaxSize = 4;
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

    public void OnPlayerStay(PlayerMode mode)
    {
        if (!IsBusy && GameManager.Instance.playerInventory.GetWorms() > 0) StartCoroutine(AddBeetles());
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
        while (inventory.GetWorms() > 0)
        {
            inventory.ConsumeWorm();
            Beetles++;
            ShowStew();
            stewSplashParticles.Play();
            SfxManager.Instance.PlaySfx("splash", 1f, true);
            SfxManager.Instance.PlaySfxWithPitch("seedPickup", 1f, .92f + Beetles * .08f);
            yield return new WaitForSeconds(1f);
        }

        IsBusy = false;
    }

    private void ShowStew()
    {
        _animator.SetInteger(Size, Mathf.Min(MaxSize, Beetles));
        _bubbles.enabled = Beetles > 0;
        _bubbles.rateOverTime = Beetles;
    }
}
