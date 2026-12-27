using System.Collections;
using System.Linq;
using System.Text;
using AfterTheFire;
using TMPro;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UI;

/// What is on the screen while playing: a note with the current quest, a marker that points the way, the minimap, what is
/// in the bag, and big news.
public class QuestHud : MonoBehaviour
{
    private const float Margin = 18f;
    private const float NoteWidth = 168f;

    /// The note shows the whole plan for a while when something changes, and then folds up.
    private const float UnfoldedFor = 9f;
    private const float MapRadius = 30f;

    private GameObject _root;
    private RectTransform _note;
    private Paper _paper;
    private TMP_Text _text;
    private RectTransform _marker;
    private RectTransform _arrow;
    private OutlinedText _distance;
    private Transform _map;
    private RectTransform _marks;
    private Camera _mapCamera;
    private RectTransform _mapPlayer;
    private RawImage[] _mapMarks;
    private GameObject[] _bag;
    private OutlinedText[] _bagCounts;
    private RectTransform _news;
    private Paper _newsPaper;
    private TMP_Text _newsTitle;
    private TMP_Text _newsText;
    private RectTransform _hint;
    private Paper _hintPaper;
    private TMP_Text _hintText;
    private float _hintUntil;
    private float _hintOut;
    private string _hintSaid;
    private CanvasGroup _fade;
    private Coroutine _celebration;
    private float _unfoldedUntil;
    private float _ticked = -10f;
    private float _hidden = 1f;

    // ---- Setup ----------------------------------------------------------------------------------

    public void Build(Transform canvas)
    {
        _root = Ui.Box("Hud", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
        _fade = _root.AddComponent<CanvasGroup>();
        var corner = new Vector2(0f, 1f);
        _note = Ui.Box("Note", _root.transform, corner, corner, new Vector2(10f, -10f), new Vector2(NoteWidth, 40f));
        _paper = Paper.Add(_note, Ui.Cream, 11);
        _text = Ui.Text("Text", _note, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-16f, -12f), Ui.Ink);
        BuildMarker();
        BuildMap();
        BuildBag();

        _news = Ui.Box("News", canvas, new Vector2(.5f, .72f), new Vector2(.5f, .72f), Vector2.zero, new Vector2(240f, 50f));
        _newsPaper = Paper.Add(_news, Ui.Cream, 23);
        _newsTitle = Ui.Text("Title", _news, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -8f), new Vector2(-10f, 20f), Ui.Red,
            TextAlignmentOptions.Top, 2);
        _newsText = Ui.Text("Text", _news, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-16f, -16f), Ui.Ink,
            TextAlignmentOptions.Bottom);
        _news.gameObject.SetActive(false);

        _hint = Ui.Box("Hint", canvas, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0f, 16f), new Vector2(100f, 20f));
        _hintPaper = Paper.Add(_hint, Ui.Worn, 31);
        _hintText = Ui.Text("Text", _hint, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-18f, 0f), Ui.Ink,
            TextAlignmentOptions.Center);
        _hint.gameObject.SetActive(false);
        _root.SetActive(false);
    }

    private void BuildMarker()
    {
        _marker = Ui.Box("Marker", _root.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        _marker.pivot = Vector2.one * .5f;
        var arrow = Ui.Picture("Arrow", _marker, Vector2.one * .5f, Vector2.zero, new Vector2(11f, 9f), Ui.Draw(
            ".ooooooooo.",
            "o#########o",
            "o#########o",
            ".o#######o.",
            "..o#####o..",
            "...o###o...",
            "....o#o....",
            ".....o.....",
            "..........."));
        arrow.color = Ui.Sun;
        _arrow = arrow.rectTransform;
        _distance = OutlinedText.Add("Distance", _marker, Vector2.one * .5f, new Vector2(0f, 11f), new Vector2(60f, 12f), Ui.Snow);
    }

    /// The minimap of the original game moves over to this canvas.
    private void BuildMap()
    {
        var old = GameObject.Find("InGameGUI").GetComponentsInChildren<RawImage>(true).First(image => image.name == "Minimap");
        _map = old.transform.parent.parent;
        _map.SetParent(_root.transform, false);
        var place = (RectTransform) _map;
        place.anchorMin = place.anchorMax = place.pivot = Vector2.one;
        place.anchoredPosition = new Vector2(-12f, -12f);
        place.localScale = Vector3.one * (MapRadius * 2f / place.rect.width);
        _mapCamera = FindObjectsByType<Camera>().First(camera => camera.name == "MinimapCamera");

        var marks = _marks = Ui.Box("Marks", _root.transform, Vector2.one, Vector2.one, new Vector2(-12f, -12f), Vector2.one * MapRadius * 2f);
        var dot = Ui.Draw(".ooo.", "o###o", "o###o", "o###o", ".ooo.");
        _mapMarks = Enumerable.Range(0, 6)
            .Select(_ => Ui.Picture("Mark", marks, Vector2.one * .5f, Vector2.zero, Vector2.one * 5f, dot)).ToArray();
        var player = Ui.Picture("Player", marks, Vector2.one * .5f, Vector2.zero, new Vector2(7f, 7f),
            Ui.Draw("...o...", "..o#o..", "..o#o..", ".o###o.", ".o###o.", "o##o##o", ".oo.oo."));
        player.color = new Color(1f, .5f, .6f);
        _mapPlayer = player.rectTransform;
    }

    private void BuildBag()
    {
        var icons = Story.Instance.assets.icons;
        _bag = new GameObject[icons.Length];
        for (var i = 0; i < icons.Length; i++)
        {
            var size = new Vector2(icons[i].width, icons[i].height);
            var item = Ui.Picture(icons[i].name, _root.transform, Vector2.zero, Vector2.zero, size, icons[i]);
            item.rectTransform.pivot = Vector2.zero;
            _bag[i] = item.gameObject;
        }

        _bagCounts = icons.Select((_, i) => OutlinedText.Add("Count", _bag[i].transform, new Vector2(1f, 0f), new Vector2(6f, 5f),
            new Vector2(24f, 12f), Ui.Snow)).ToArray();
    }

    // ---- The beetle -----------------------------------------------------------------------------

    private int _beetlesInTheAir;

    /// What the beetle does while it is held up, from the original game: how far it leans, where it is and how big.
    private static readonly AnimationCurve Lean = Curve(0f, 0f, .48f, -6.2f, .67f, 6.2f, .78f, 12.4f, .95f, 11.9f, 1.27f, -8.8f,
        1.33f, -10.8f, 1.57f, -11.4f, 1.67f, 17f, 1.72f, 26.9f, 2.1f, 26.6f, 2.17f, 0f);
    private static readonly AnimationCurve Sideways = Curve(0f, 0f, .67f, 33.8f, 1.27f, -51.3f, 1.65f, 0f);
    private static readonly AnimationCurve Up = Curve(0f, 31.7f, .17f, 35.8f, .38f, 35f, 1.67f, 35f);
    private static readonly AnimationCurve Wide = Curve(0f, 20f, .1f, 46f, .17f, 52f, .38f, 50f, 1.6f, 50f, 1.7f, 65f, 1.8f, 46f);
    private static readonly AnimationCurve High = Curve(0f, 20f, .1f, 40f, .17f, 52f, .38f, 50f, 1.6f, 50f, 1.7f, 38f, 1.8f, 62f);

    private static AnimationCurve Curve(params float[] keys)
    {
        var curve = new AnimationCurve();
        for (var i = 0; i < keys.Length; i += 2) curve.AddKey(keys[i], keys[i + 1]);
        for (var i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }

    /// Held up for everybody to see, and then it hops into the bag.
    public void CatchBeetle()
    {
        _beetlesInTheAir++;
        Story.Instance.StartCoroutine(HoldUpBeetle());
    }

    private IEnumerator HoldUpBeetle()
    {
        const float held = 1.72f;
        const float flight = .5f;
        var story = Story.Instance;
        while (story.Dialogue.IsOpen || story.InScene || story.HasShows || _news.gameObject.activeSelf) yield return null;
        SfxManager.Instance.PlaySfx("gettingBug");
        var beetle = Ui.Picture("Beetle", Ui.Canvas, Vector2.one * .5f, Vector2.zero, Vector2.zero, story.assets.icons[0]);
        beetle.rectTransform.pivot = new Vector2(.5f, 1f);
        var words = OutlinedText.Add("Words", Ui.Canvas, Vector2.one * .5f, new Vector2(0f, -48f), new Vector2(300f, 24f), Ui.Sun, 2);
        words.Value = "A beetle for the stew!";
        for (var t = 0f; t < held; t += Time.deltaTime)
        {
            beetle.rectTransform.anchoredPosition = new Vector2(Sideways.Evaluate(t), Up.Evaluate(t)) * 2f;
            beetle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Lean.Evaluate(t));
            beetle.rectTransform.sizeDelta = new Vector2(Wide.Evaluate(t), High.Evaluate(t)) * 2f;
            words.Alpha = Mathf.Min(t / .15f, (held - t) / .15f);
            yield return null;
        }

        Destroy(words.gameObject);
        Sounds.Play("whoosh", .4f, 1.3f);
        var from = beetle.rectTransform.anchoredPosition;
        var size = beetle.rectTransform.sizeDelta;
        var to = BagSpot(0) - Ui.Canvas.rect.size * .5f + new Vector2(10f, 20f);
        for (var t = 0f; t < 1f; t += Time.deltaTime / flight)
        {
            var arc = Vector2.up * (4f * t * (1f - t) * 46f);
            beetle.rectTransform.anchoredPosition = Vector2.Lerp(from, to, t * t) + arc;
            beetle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(26f, 380f, t));
            beetle.rectTransform.sizeDelta = Vector2.Lerp(size, Vector2.one * 20f, t);
            yield return null;
        }

        Destroy(beetle.gameObject);
        _beetlesInTheAir--;
        _beetleLanded = Time.time;
        Sounds.Play("pop", .6f, 1.4f);
    }

    private float _beetleLanded = -10f;

    // ---- News and hints -------------------------------------------------------------------------

    /// A quest moved on.
    public void Announce(Quest quest)
    {
        _ticked = Time.time;
        Unfold();
    }

    public bool IsUnfolded => Time.time < _unfoldedUntil;
    public void Unfold() => _unfoldedUntil = Time.time + UnfoldedFor;

    /// The first line is the headline.
    public void Celebrate(string news, float seconds = 4.5f, bool duringScene = false)
    {
        if (_celebration != null) StopCoroutine(_celebration);
        _celebration = StartCoroutine(ShowNews(Ui.Keys(news), seconds, duringScene));
    }

    private IEnumerator ShowNews(string news, float seconds, bool duringScene)
    {
        _news.gameObject.SetActive(false);
        while (Story.Instance.Dialogue.IsOpen || (Story.Instance.InScene || Story.Instance.HasShows) && !duringScene) yield return null;
        var split = news.IndexOf('\n');
        _newsTitle.text = split < 0 ? news : news[..split];
        _newsText.text = split < 0 ? "" : news[(split + 1)..];
        var text = _newsText.text == "" ? Vector2.zero : _newsText.GetPreferredValues(_newsText.text);
        _news.sizeDelta = new Vector2(Mathf.Ceil(Mathf.Max(_newsTitle.GetPreferredValues(_newsTitle.text).x, text.x) + 28f),
            Mathf.Ceil(text.y + (text.y > 0f ? 42f : 34f)));
        _newsPaper.Fit(_news.sizeDelta);
        _news.gameObject.SetActive(true);
        for (var t = 0f; t < seconds; t += Time.deltaTime)
        {
            // Drops in from above and is pulled away again.
            var away = Mathf.Max(1f - t / .25f, 1f - (seconds - t) / .25f, 0f);
            _news.anchoredPosition = new Vector2(0f, Mathf.Round(away * away * 130f));
            yield return null;
        }

        _news.gameObject.SetActive(false);
    }

    /// Something small to know, right now.
    public void Hint(string text, float seconds = 5f)
    {
        _hintUntil = Time.time + seconds;
        var said = Ui.Keys(text);
        if (said == _hintSaid) return;
        _hintSaid = said;
        _hintText.text = said;
        var size = _hintText.GetPreferredValues(_hintText.text, HintRoom().wide, 0f);
        _hint.sizeDelta = new Vector2(Mathf.Ceil(size.x + 22f), Mathf.Ceil(size.y + 11f));
        _hintPaper.Fit(_hint.sizeDelta);
    }

    /// Between the thumbs, for those who touch. Where the middle of the hint is, and how wide it can be.
    private static (float middle, float wide) HintRoom()
    {
        if (!TouchControls.IsShown) return (0f, 600f);
        var edge = Ui.Edge;
        var (left, right) = (edge.left + TouchControls.LeftRoom,
            edge.right + (TouchControls.Telescope ? TouchControls.LeftRoom : TouchControls.RightRoom));
        return ((left - right) * .5f, Ui.Canvas.rect.width - left - right - 26f);
    }

    public bool IsOnNote(Vector2 screen) => _root.activeSelf && _hidden < .5f && Ui.IsOver(_note, screen, 3f);

    public void HideHint() => _hintUntil = 0f;

    // ---- Every frame ----------------------------------------------------------------------------

    public void Show(Quest quest)
    {
        var story = Story.Instance;
        var busy = story.Dialogue.IsOpen || story.InScene || story.Journal.IsOpen || !story.IsReady;

        // Slips in from below.
        _hintOut = Mathf.MoveTowards(_hintOut, Time.time < _hintUntil && !story.Dialogue.IsOpen && !story.Journal.IsOpen ? 1f : 0f,
            Time.unscaledDeltaTime * 6f);
        _hint.gameObject.SetActive(_hintOut > 0f);
        _hint.anchoredPosition = new Vector2(Mathf.Round(HintRoom().middle), Mathf.Round(22f - (1f - _hintOut) * (1f - _hintOut) * 50f));
        _fade.alpha = Mathf.MoveTowards(_fade.alpha, busy ? 0f : 1f, Time.unscaledDeltaTime * 6f);
        _root.SetActive(_fade.alpha > 0f);
        if (busy)
        {
            // Time to read starts after the conversation.
            if (_unfoldedUntil > Time.time) _unfoldedUntil += Time.deltaTime;
            if (_ticked + 1f > Time.time) _ticked += Time.deltaTime;
            _hidden = 1f;
            return;
        }

        // Slides in from the side.
        _hidden = Mathf.MoveTowards(_hidden, quest is {IsVisible: true} ? 0f : 1f, Time.deltaTime * 4f);
        var edge = Ui.Edge;
        _note.anchoredPosition = new Vector2(Mathf.Round(10f + edge.left - _hidden * _hidden * (NoteWidth + 20f + edge.left)), -10f - edge.top);
        ((RectTransform) _map).anchoredPosition = _marks.anchoredPosition = new Vector2(-12f - edge.right, -12f - edge.top);
        ShowMap(quest);
        ShowBag();
        if (quest is not {IsVisible: true})
        {
            _marker.gameObject.SetActive(false);
            return;
        }

        var text = Write(quest, Time.time < _unfoldedUntil);
        if (text != _text.text)
        {
            _text.text = text;
            _note.sizeDelta = new Vector2(NoteWidth, Mathf.Ceil(_text.GetPreferredValues(text, NoteWidth - 16f, 0f).y) + 13f);
            _paper.Fit(_note.sizeDelta);
        }

        PlaceMarker(quest.Current.Target);
    }

    private string Write(Quest quest, bool unfolded)
    {
        var text = new StringBuilder(Ui.Paint(quest.Goal ?? quest.Name, Ui.Red));
        var task = Ui.Keys(quest.Current.Title);
        if (quest.Current.Progress is { } progress) task += " " + Ui.Paint(progress, Ui.Green);

        // What was just ticked off stays for a moment.
        if (unfolded)
            for (var i = 0; i < quest.PlanDone; i++) text.Append($"\n{Ui.Paint("\u2713 " + quest.Plan[i], Ui.Faded)}");
        var blink = Time.time - _ticked < 1.2f && Mathf.Repeat(Time.time, .3f) < .15f;
        var arrow = Ui.Paint("\u25ba", blink ? Ui.Cream : Ui.Red);
        if (unfolded && quest.Current.Part is { } part) text.Append($"\n{arrow} {part}\n<indent=9>{task}</indent>");
        else text.Append($"\n{arrow} <indent=9>{task}</indent>");
        if (!unfolded) return text.ToString();

        var next = quest.PlanDone + (quest.Current.Part != null ? 1 : 0);
        for (var i = next; i < quest.Plan.Length; i++) text.Append($"\n{Ui.Paint("\u25a1 " + quest.Plan[i], Ui.Faded)}");
        var others = Story.Instance.Quests.Where(q => q.IsVisible && q != quest).Select(q => q.Name).ToArray();
        if (others.Length > 0) text.Append($"\n{(TouchControls.IsUsed ? Ui.Paint("TAP", Ui.Red) : Ui.Keys("{next}"))} {Ui.Paint("also: " + string.Join(", ", others), Ui.Faded)}");
        return text.ToString();
    }

    /// Floats over the target, or sits at the edge of the screen in its direction.
    private void PlaceMarker(Vector3? target)
    {
        _marker.gameObject.SetActive(target != null);
        if (target is not { } place) return;

        var inFront = Ui.Locate(place, out var spot);
        var size = Ui.Canvas.rect.size;
        var middle = size * .5f;
        var turn = 0f;
        var edge = Ui.Edge;
        var (least, most) = (new Vector2(Margin + edge.left, Margin + edge.bottom), size - new Vector2(Margin + edge.right, Margin + edge.top));
        if (!inFront || spot.x < least.x || spot.y < least.y || spot.x > most.x || spot.y > most.y - 14f)
        {
            var direction = spot - middle;
            if (!inFront) direction = -direction;
            if (direction == Vector2.zero) direction = Vector2.down;
            var reach = new Vector2(direction.x < 0f ? middle.x - least.x : most.x - middle.x, direction.y < 0f ? middle.y - least.y : most.y - middle.y);
            var scale = Mathf.Min(reach.x / Mathf.Max(.01f, Mathf.Abs(direction.x)),
                reach.y / Mathf.Max(.01f, Mathf.Abs(direction.y)));
            spot = middle + direction * scale;

            // The thumbs have the lower corners.
            if (TouchControls.IsUsed && (spot.x < edge.left + TouchControls.LeftRoom || spot.x > size.x - edge.right - TouchControls.RightRoom))
                spot.y = Mathf.Max(spot.y, edge.bottom + TouchControls.RoomAbove);

            // The minimap has the upper right corner.
            spot.y = Mathf.Min(spot.y, most.y - 16f);
            if (spot.x > most.x - 72f) spot.y = Mathf.Min(spot.y, most.y - 72f);
            turn = Mathf.Round((Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f) / 90f) * 90f;
        }

        // The note covers the upper left corner.
        if (spot.x < edge.left + NoteWidth + 24f) spot.y = Mathf.Min(spot.y, size.y - edge.top - _note.sizeDelta.y - 34f);

        var bob = turn == 0f && Mathf.Repeat(Time.time, 1f) < .5f ? 1f : 0f;
        _marker.anchoredPosition = new Vector2(Mathf.Round(spot.x), Mathf.Round(spot.y) + bob);
        _arrow.localRotation = Quaternion.Euler(0f, 0f, turn);
        var distance = Vector3.Distance(GameWorld.GetPlayer<LocalTransform>().Position, place);
        _distance.Value = distance > 8f ? $"{distance:0} m" : "";
    }

    private void ShowMap(Quest shown)
    {
        Vector3 player = GameWorld.GetPlayer<LocalToWorld>().Position;
        _mapPlayer.localRotation = Quaternion.Euler(0f, 0f, -Camera.main.transform.eulerAngles.y);
        var i = 0;
        foreach (var quest in Story.Instance.Quests.Where(q => q.IsVisible && q.Current.Target != null).OrderBy(q => q == shown))
        {
            if (i == _mapMarks.Length) break;
            var way = quest.Current.Target.Value - player;
            var spot = new Vector2(way.x, way.z) * (MapRadius / _mapCamera.orthographicSize);
            _mapMarks[i].rectTransform.anchoredPosition = Vector2.ClampMagnitude(spot, MapRadius - 1f);
            _mapMarks[i].color = quest == shown ? Ui.Sun : new Color(.8f, .8f, .85f);
            _mapMarks[i++].enabled = true;
        }

        for (; i < _mapMarks.Length; i++) _mapMarks[i].enabled = false;
    }

    /// Where one of the things in the bag is: in the lower left corner, or below the minimap when a thumb is there.
    private static Vector2 BagSpot(int place)
    {
        var edge = Ui.Edge;
        return TouchControls.IsUsed
            ? Ui.Canvas.rect.size - new Vector2(edge.right + 48f + place * 40f, edge.top + 104f)
            : new Vector2(10f + edge.left + place * 40f, 10f + edge.bottom);
    }

    private void ShowBag()
    {
        var bag = GameWorld.GetPlayer<AfterTheFire.Inventory>();
        var place = 0;
        for (var i = 0; i < _bag.Length; i++)
        {
            var count = i switch {0 => bag.Beetles - _beetlesInTheAir, 1 => bag.PineCones, _ => bag.Logs};
            _bag[i].SetActive(count > 0);
            if (count <= 0) continue;

            // Hops when the beetle lands in it.
            var hop = i == 0 ? Mathf.Max(0f, 1f - (Time.time - _beetleLanded) / .4f) : 0f;
            ((RectTransform) _bag[i].transform).anchoredPosition =
                BagSpot(place++) + Vector2.up * Mathf.Round(Mathf.Abs(Mathf.Sin(hop * Mathf.PI * 2f)) * hop * 9f);
            _bagCounts[i].Value = count.ToString();
        }
    }
}
