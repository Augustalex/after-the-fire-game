using UnityEngine;

public class BeetleCounterAnimationEvents : MonoBehaviour
{
    /// Called at the end of the animation of a beetle flying into the bag. The beetle has already been counted.
    public void AnimIncreaseBugWithOne() => gameObject.SetActive(false);
}
