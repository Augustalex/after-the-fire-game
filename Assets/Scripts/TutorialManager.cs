using Core;

public class TutorialManager : MonoSingleton<TutorialManager>
{
    private bool _approachedNpc;
    private bool _pickedUpPineCone;
    private bool _collectedLogs;
    private bool _shookTree;
    private bool _noMorePineCones;
    private bool _jumpedHighUp;

    /// Says what was missing, every time.
    public void HitTree()
    {
        var tooSmall = GameWorld.GetPlayer<AfterTheFire.Ball>().Growth < AfterTheFire.BallCollisionSystem.GrowthToShakeTree;
        UIManager.Instance.ShowTemporarySubtitle(tooSmall
            ? "Too light to shake the tree. Roll up a bigger ball"
            : "Not hard enough. Take a longer run-up");
    }

    public void ShookTree()
    {
        if (_shookTree) return;
        _shookTree = true;
        UIManager.Instance.ShowTemporarySubtitle("A pine cone fell down! Roll over it to pick it up");
    }
    
    public void AlreadyCollectedPineCone()
    {
        if (_noMorePineCones) return;
        _noMorePineCones = true;
        UIManager.Instance.ShowTemporarySubtitle("No more pine cones in this tree");
    }

    public void CollectedLogs()
    {
        if (_collectedLogs) return;
        _collectedLogs = true;
        UIManager.Instance.ShowTemporarySubtitle("These logs look useful");
    }

    public void PickedUpPineCone()
    {
        if (_pickedUpPineCone) return;
        _pickedUpPineCone = true;
        UIManager.Instance.ShowTemporarySubtitle("A pine cone! Stand up on an island that burned and press {throw} to plant it");
    }

    public void ApproachedNpc()
    {
        if (_approachedNpc) return;
        _approachedNpc = true;
        UIManager.Instance.ShowTemporarySubtitle("Press {use} to stand up and talk");
    }

    public void JumpedHighUp()
    {
        if (_jumpedHighUp) return;
        _jumpedHighUp = true;
        UIManager.Instance.ShowTemporarySubtitle("Thin air! Jumps go higher");
    }
}
