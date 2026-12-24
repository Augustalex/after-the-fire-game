using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// The pause menu: what there is to do, how to do it, and the settings.
public class Journal : MonoBehaviour
{
    private const float HoldToRestart = 2f;
    private static readonly string[] Pages = {"JOURNAL", "CONTROLS", "SETTINGS"};

    private const string Controls =
        "Roll            WASD / LS\n" +
        "Look            Mouse / RS\n" +
        "Faster          Shift / RT\n" +
        "Jump            Space / A\n" +
        "Lay snow        Ctrl / LT\n" +
        "Stand up, talk  E / B\n" +
        "Plant a cone    Q / X\n" +
        "Switch quest    Tab / D-pad up";

    private const string DiveControl = "\nDive            E / B in the air";
    private const string ThrowControl = "\nThrow snow      Q / X";

    private GameObject _root;
    private TMP_Text _title;
    private TMP_Text _body;
    private TMP_Text _hint;
    private int _page;
    private int _volume = 10;
    private float _held;

    public bool IsOpen => _root && _root.activeSelf;

    public void Build(Transform canvas)
    {
        var frame = Ui.Box("Journal", canvas, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-16f, -12f), Ui.Paper);
        _root = frame.gameObject;
        Ui.Box("Fill", frame, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-2f, -2f), Ui.Ink);
        _title = Ui.Text("Title", frame, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -8f), new Vector2(-20f, 10f), Ui.Gold,
            TextAlignmentOptions.Top);
        _body = Ui.Text("Body", frame, Vector2.zero, Vector2.one, new Vector2(0f, -3f), new Vector2(-20f, -42f), Ui.Paper);
        _hint = Ui.Text("Hint", frame, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 6f), new Vector2(-20f, 8f), Ui.Faded,
            TextAlignmentOptions.Bottom);
        _volume = PlayerPrefs.GetInt("MusicVolume", 10);
        SetVolume(0);
        _root.SetActive(false);
    }

    public void Toggle()
    {
        if (!IsOpen && Story.Instance.InScene) return;
        _root.SetActive(!IsOpen);
        _root.transform.SetAsLastSibling();
        Time.timeScale = IsOpen ? 0f : 1f;
        _page = 0;
        _held = 0f;
        Refresh();
    }

    private void Update()
    {
        if (!IsOpen) return;
        var keys = Keyboard.current;
        var pad = Gamepad.current;
        bool Pressed(Key a, Key b, System.Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> button) =>
            keys != null && (keys[a].wasPressedThisFrame || keys[b].wasPressedThisFrame) ||
            pad != null && button(pad).wasPressedThisFrame;

        if (Pressed(Key.D, Key.RightArrow, p => p.dpad.right)) _page = (_page + 1) % Pages.Length;
        if (Pressed(Key.A, Key.LeftArrow, p => p.dpad.left)) _page = (_page + Pages.Length - 1) % Pages.Length;
        if (_page == 2)
        {
            if (Pressed(Key.W, Key.UpArrow, p => p.dpad.up)) SetVolume(1);
            if (Pressed(Key.S, Key.DownArrow, p => p.dpad.down)) SetVolume(-1);
            if (Pressed(Key.Q, Key.Q, p => p.buttonNorth)) Quit();
            var restarting = keys != null && keys.nKey.isPressed || pad != null && pad.buttonWest.isPressed;
            _held = restarting ? _held + Time.unscaledDeltaTime : 0f;
            if (_held > HoldToRestart) Restart();
        }

        Refresh();
    }

    private void SetVolume(int change)
    {
        _volume = Mathf.Clamp(_volume + change, 0, 10);
        PlayerPrefs.SetInt("MusicVolume", _volume);
        SfxManager.Instance.musicMixer.SetFloat("musicVolume", _volume == 0 ? -80f : Mathf.Log10(_volume / 10f) * 20f);
    }

    private static void Quit()
    {
        Story.Instance.SaveNow();
        SaveGame.Finish();
        Application.Quit();
    }

    /// Throws the saved game away and begins again in a new world.
    public static void Restart()
    {
        SaveGame.Delete();
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    private void Refresh()
    {
        _title.text = $"< {Pages[_page]} >";
        _hint.text = "A/D: turn page   I: close";
        _body.text = _page switch
        {
            0 => ListQuests(),
            1 => Controls + (Story.Instance.CanDive ? DiveControl : "") + (Story.Instance.CanThrow ? ThrowControl : ""),
            _ => $"Music  {new string('#', _volume)}{new string('-', 10 - _volume)}\nW/S to change\n\n" +
                 "Q: save and quit\n\nThe game saves by itself.\n\n" +
                 (_held > 0f ? $"Starting over {new string('.', (int) (_held * 6f))}" : "Hold N to start over")
        };
    }

    private static string ListQuests()
    {
        var text = new StringBuilder();
        foreach (var quest in Story.Instance.Quests.Where(q => q.IsVisible))
        {
            var progress = quest.Current.Progress is { } p ? " " + p : "";
            text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Ui.Gold)}>{quest.Name}</color>\n{quest.Current.Title}{progress}\n");
        }

        var done = string.Join(", ", Story.Instance.Quests.Where(q => q.IsDone).Select(q => q.Name));
        if (done != "") text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Ui.Faded)}>Done: {done}</color>");
        return text.Length == 0 ? "Nothing to do but play in the snow." : text.ToString();
    }
}
