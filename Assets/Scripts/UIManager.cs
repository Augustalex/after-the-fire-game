using Core;

/// Short messages from the world to the player.
public class UIManager : MonoSingleton<UIManager>
{
    public void ShowTemporarySubtitle(string text) => Story.Instance.Hud.Hint(text);
}
