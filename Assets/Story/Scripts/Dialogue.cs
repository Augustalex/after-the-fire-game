using System.Collections;
using TMPro;
using UnityEngine;

/// The box in which characters talk. The hedgehog stands still while it is open.
public class Dialogue : MonoBehaviour
{
    private const float LettersPerSecond = 48f;
    private const int LettersPerSound = 3;

    /// Lines longer than this don't fit in the box.
    public const int MaxLetters = 132;

    /// Turns the pages by itself, for tests.
    public static bool AutoAdvance;

    private GameObject _box;
    private TMP_Text _name;
    private TMP_Text _text;
    private GameObject _next;

    public bool IsOpen { get; private set; }

    /// When the last conversation ended.
    public float ClosedAt { get; private set; } = -10f;

    public void Build(Transform canvas)
    {
        var frame = Ui.Box("Dialogue", canvas, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 8f), new Vector2(-12f, 60f),
            Ui.Paper);
        frame.pivot = new Vector2(.5f, 0f);
        _box = frame.gameObject;
        Ui.Box("Fill", frame, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-2f, -2f), Ui.Ink);
        _name = Ui.Text("Name", frame, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -6f), new Vector2(-16f, 10f), Ui.Gold);
        _text = Ui.Text("Text", frame, Vector2.zero, Vector2.one, new Vector2(0f, -8f), new Vector2(-16f, -24f), Ui.Paper);
        var next = Ui.Text("Next", frame, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-6f, 5f), new Vector2(40f, 8f),
            Ui.Gold, TextAlignmentOptions.BottomRight);
        next.text = "E";
        _next = next.gameObject;
        _box.SetActive(false);
    }

    /// Lines look like "Bo: Mind the paint!". Lines without a name are thoughts.
    public IEnumerator Say(params string[] lines)
    {
        Open();
        foreach (var line in lines)
        {
            var (speaker, words) = Split(line);
            _name.text = speaker?.Name ?? "";
            _name.color = speaker?.Color ?? Ui.Faded;
            _text.color = speaker == null ? Ui.Faded : Ui.Paper;
            _text.text = words;
            _text.maxVisibleCharacters = 0;
            _next.SetActive(false);
            yield return null;

            var shown = 0f;
            var lastSound = 0;
            while (shown < words.Length && !Ui.ConfirmPressed && !AutoAdvance)
            {
                shown += Time.unscaledDeltaTime * LettersPerSecond;
                _text.maxVisibleCharacters = (int) shown;
                if (speaker != null && (int) shown >= lastSound + LettersPerSound)
                {
                    lastSound = (int) shown;
                    SfxManager.Instance.PlaySfxWithPitch("seedPickup", .06f, speaker.Pitch * Random.Range(.92f, 1.08f));
                }

                yield return null;
            }

            _text.maxVisibleCharacters = int.MaxValue;
            _next.SetActive(true);
            yield return null;
            while (!Ui.ConfirmPressed && !AutoAdvance) yield return null;
        }

        Close();
    }

    public static (Person speaker, string words) Split(string line)
    {
        var colon = line.IndexOf(": ", System.StringComparison.Ordinal);
        return colon > 0 && Cast.Find(line[..colon]) is { } speaker ? (speaker, line[(colon + 2)..]) : (null, line);
    }

    private void Open()
    {
        IsOpen = true;
        _box.SetActive(true);
        Story.Instance.HoldPlayer(true);
    }

    private void Close()
    {
        IsOpen = false;
        ClosedAt = Time.time;
        _box.SetActive(false);
        Story.Instance.HoldPlayer(false);
    }
}
