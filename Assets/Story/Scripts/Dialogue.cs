using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// What characters say, on scraps of paper held up beside whoever is talking. The hedgehog stands still meanwhile.
[DefaultExecutionOrder(100)]
public class Dialogue : MonoBehaviour
{
    private const float LettersPerSecond = 52f;
    private const int LettersPerSound = 3;
    private const float MaxWidth = 176f;
    private const float Edge = 8f;
    private const float HeadHeight = 1.75f;

    /// The first pages show which key turns them.
    private const int PagesWithKey = 8;

    /// Lines longer than this make the scrap too tall.
    public const int MaxLetters = 132;

    /// Turns the pages by itself, for tests.
    public static bool AutoAdvance;

    private RectTransform _scrap;
    private Paper _paper;
    private RectTransform _tail;
    private TMP_Text _name;
    private TMP_Text _text;
    private TMP_Text _next;
    private Person _speaker;
    private int _pagesTurned;
    private float _shownAt;

    public bool IsOpen { get; private set; }

    /// When the last conversation ended.
    public float ClosedAt { get; private set; } = -10f;

    public void Build(Transform canvas)
    {
        _scrap = Ui.Box("Dialogue", canvas, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(MaxWidth, 40f));
        _scrap.pivot = new Vector2(.5f, 0f);
        _paper = Paper.Add(_scrap, Ui.Cream, 3);
        _tail = Ui.Picture("Tail", _scrap, Vector2.zero, Vector2.zero, new Vector2(11f, 8f), Ui.Draw(
            "###########",
            ".#########o",
            "..#######o.",
            "...#####o..",
            "....####o..",
            ".....##o...",
            "......#o...",
            "......o....")).rectTransform;
        _tail.pivot = new Vector2(.5f, 1f);
        _tail.GetComponent<RawImage>().color = Ui.Cream;
        _name = Ui.Text("Name", _scrap, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -5f), new Vector2(-16f, 10f), Ui.Ink);
        _text = Ui.Text("Text", _scrap, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Ui.Ink);
        _next = Ui.Text("Next", _scrap, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-5f, 2f), new Vector2(40f, 10f), Ui.Red,
            TextAlignmentOptions.BottomRight);
        _scrap.gameObject.SetActive(false);
    }

    /// Lines look like "Bo: Mind the paint!". Lines without a name are thoughts.
    public IEnumerator Say(params string[] lines)
    {
        Open();
        foreach (var line in lines)
        {
            var (speaker, words) = Split(line);
            words = Ui.Keys(words);
            Write(speaker, words);
            _text.maxVisibleCharacters = 0;
            _next.text = "";
            yield return null;

            var letters = _text.textInfo.characterCount;
            var shown = 0f;
            var lastSound = 0;
            while (shown < letters && !Ui.ConfirmPressed && !AutoAdvance)
            {
                var before = (int) shown;
                shown += Time.deltaTime * LettersPerSecond * Pace(before);
                _text.maxVisibleCharacters = (int) shown;
                if (speaker != null && (int) shown >= lastSound + LettersPerSound)
                {
                    lastSound = (int) shown;
                    SfxManager.Instance.PlaySfxWithPitch("seedPickup", .06f, speaker.Pitch * Random.Range(.92f, 1.08f));
                }

                yield return null;
            }

            _text.maxVisibleCharacters = int.MaxValue;
            _next.text = _pagesTurned < PagesWithKey ? (TouchControls.IsUsed ? Ui.Paint("TAP", Ui.Red) : Ui.Keys("{use}")) + " \u25bc" : "\u25bc";
            yield return null;
            while (!Ui.ConfirmPressed && !AutoAdvance) yield return null;
            _pagesTurned++;
        }

        Close();
    }

    /// Takes a breath after a sentence.
    private float Pace(int letter)
    {
        if (letter < 1 || letter >= _text.textInfo.characterCount) return 1f;
        return _text.textInfo.characterInfo[letter - 1].character switch {'.' or '!' or '?' => .16f, ',' => .35f, _ => 1f};
    }

    public static (Person speaker, string words) Split(string line)
    {
        var colon = line.IndexOf(": ", System.StringComparison.Ordinal);
        return colon > 0 && Cast.Find(line[..colon]) is { } speaker ? (speaker, line[(colon + 2)..]) : (null, line);
    }

    /// Cuts the paper to the size of the text.
    private void Write(Person speaker, string words)
    {
        _speaker = speaker;
        _shownAt = Time.time;
        _name.text = speaker?.Name ?? "";
        _name.color = Color.Lerp(speaker?.Color ?? Ui.Faded, Ui.Ink, .42f);
        _text.text = words;
        var above = speaker == null ? 7f : 16f;
        var widest = speaker == null ? MaxWidth * 1.35f : MaxWidth;
        var wanted = _text.GetPreferredValues(words, widest, 0f);
        var width = Mathf.Ceil(Mathf.Clamp(wanted.x + 1f, 42f, widest));
        var height = Mathf.Ceil(_text.GetPreferredValues(words, width, 0f).y);
        _scrap.sizeDelta = new Vector2(width + 18f, height + above + 14f);
        _text.rectTransform.offsetMin = new Vector2(9f, 0f);
        _text.rectTransform.offsetMax = new Vector2(-7f, -above);
        _text.ForceMeshUpdate();
        _paper.Fit(_scrap.sizeDelta);
        PlaceScrap();
    }

    private void LateUpdate()
    {
        if (!IsOpen) return;
        PlaceScrap();

        // Pops up quickly, in whole pixels.
        var pop = Mathf.Clamp01((Time.time - _shownAt) / .12f);
        _scrap.anchoredPosition -= new Vector2(0f, Mathf.Round((1f - pop) * 5f));
        _next.rectTransform.anchoredPosition = new Vector2(-5f, Mathf.Repeat(Time.unscaledTime, .9f) < .45f ? 2f : 3f);
    }

    /// Over the head of who is talking if they can be seen, and else at the bottom of the screen.
    private void PlaceScrap()
    {
        var canvas = Ui.Canvas.rect.size;
        var edge = Ui.Edge;
        var size = _scrap.sizeDelta;
        var spot = Vector2.zero;
        var visible = Ui.Curtain < .5f && _speaker?.Place is { } place && Ui.Locate(place + Vector3.up * HeadHeight, out spot) &&
                      spot.x > edge.left + Edge && spot.x < canvas.x - edge.right - Edge && spot.y > 20f && spot.y < canvas.y + 20f;
        _tail.gameObject.SetActive(visible);
        if (!visible)
        {
            _scrap.anchoredPosition = new Vector2(Mathf.Round(canvas.x * .5f), 22f);
            return;
        }

        // The scrap leans to the side of the speaker where there is room, so that faces stay visible.
        var half = size.x * .5f;
        var x = Mathf.Clamp(spot.x, edge.left + Edge + half, canvas.x - edge.right - Edge - half);
        var y = Mathf.Clamp(spot.y + 9f, 20f, canvas.y - Edge - size.y);
        _scrap.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(y));
        _tail.anchoredPosition = new Vector2(Mathf.Round(Mathf.Clamp(spot.x - x + half, 14f, size.x - 14f)), 2f);
        _tail.gameObject.SetActive(spot.y + 9f <= y + 12f);
    }

    private void Open()
    {
        IsOpen = true;
        _scrap.gameObject.SetActive(true);
        Story.Instance.HoldPlayer(true);
    }

    private void Close()
    {
        IsOpen = false;
        ClosedAt = Time.time;
        _scrap.gameObject.SetActive(false);
        Story.Instance.HoldPlayer(false);
    }
}
