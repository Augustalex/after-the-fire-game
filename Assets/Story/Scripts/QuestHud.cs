using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Shows the current quest, a marker that points the way, and big news.
public class QuestHud : MonoBehaviour
{
    private const float Margin = 14f;
    private const float Width = 186f;

    private RectTransform _canvas;
    private GameObject _root;
    private TMP_Text _title;
    private TMP_Text _task;
    private RectTransform _panel;
    private RectTransform _marker;
    private RectTransform _label;
    private Image _markerImage;
    private TMP_Text _distance;
    private TMP_Text _news;
    private GameObject _newsBox;
    private Coroutine _celebration;
    private float _highlight;

    public void Build(Transform canvas)
    {
        _canvas = (RectTransform) canvas;
        _root = Ui.Box("Quest", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
        _root.transform.SetAsFirstSibling();
        _panel = Ui.Box("Panel", _root.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -28f),
            new Vector2(Width, 30f), Ui.Shade);
        _title = Ui.Text("Title", _panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(5f, -5f),
            new Vector2(Width - 10f, 10f), Ui.Gold);
        _task = Ui.Text("Task", _panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(5f, -16f),
            new Vector2(Width - 10f, 60f), Ui.Paper);

        _marker = Ui.Box("Marker", _root.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(9f, 9f), Ui.Gold);
        _marker.pivot = Vector2.one * .5f;
        _markerImage = _marker.GetComponent<Image>();
        _markerImage.sprite = Ui.Diamond();
        _label = Ui.Box("Label", _marker, new Vector2(.5f, 0f), new Vector2(.5f, 0f), Vector2.zero, new Vector2(36f, 11f),
            Ui.Shade);
        _label.pivot = new Vector2(.5f, 1f);
        _distance = Ui.Text("Distance", _label, Vector2.zero, Vector2.one, new Vector2(.5f, -.5f), Vector2.zero, Ui.Paper,
            TextAlignmentOptions.Center);

        var box = Ui.Box("News", canvas, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, -6f),
            new Vector2(270f, 46f), Ui.Ink);
        _newsBox = box.gameObject;
        _news = Ui.Text("Text", box, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-8f, -8f), Ui.Gold,
            TextAlignmentOptions.Center);
        _newsBox.SetActive(false);
        _marker.gameObject.SetActive(false);
    }

    /// A quest moved on.
    public void Announce(Quest quest) => _highlight = 1f;

    public void Celebrate(string news, float seconds = 5f, bool duringScene = false)
    {
        if (_celebration != null) StopCoroutine(_celebration);
        _celebration = StartCoroutine(ShowNews(news, seconds, duringScene));
    }

    private IEnumerator ShowNews(string news, float seconds, bool duringScene)
    {
        while (Story.Instance.Dialogue.IsOpen || Story.Instance.InScene && !duringScene) yield return null;
        _news.text = news;
        _newsBox.SetActive(true);
        Props.Pop(_newsBox);
        yield return new WaitForSeconds(seconds);
        _newsBox.SetActive(false);
    }

    public void Show(Quest quest)
    {
        var visible = quest is {IsVisible: true} && !Story.Instance.Dialogue.IsOpen && !Story.Instance.InScene;
        if (_root.activeSelf != visible) _root.SetActive(visible);
        if (!visible) return;

        _highlight = Mathf.Max(0f, _highlight - Time.deltaTime * .4f);
        var others = Story.Instance.Quests.Count(q => q.IsVisible) - 1;
        _title.text = others > 0 ? $"{quest.Name} (TAB +{others})" : quest.Name;
        var progress = quest.Current.Progress;
        _task.text = progress == null ? quest.Current.Title : $"{quest.Current.Title} {progress}";
        _task.color = Color.Lerp(Ui.Paper, Ui.Gold, Mathf.PingPong(_highlight * 8f, 1f) * Mathf.Ceil(_highlight));
        var height = _task.GetPreferredValues(_task.text, Width - 10f, 0f).y;
        _panel.sizeDelta = new Vector2(Width, 20f + height);
        PlaceMarker(quest.Current.Target);
    }

    /// Floats over the target, or sits at the edge of the screen in its direction.
    private void PlaceMarker(Vector3? target)
    {
        var camera = Camera.main;
        _marker.gameObject.SetActive(target != null && camera);
        if (target is not { } place || !camera) return;

        var view = camera.WorldToViewportPoint(place);
        var size = _canvas.rect.size;
        var spot = new Vector2(view.x * size.x, view.y * size.y);
        var middle = size * .5f;
        var outside = view.z < 0f || spot.x < Margin || spot.y < Margin || spot.x > size.x - Margin || spot.y > size.y - Margin;
        if (outside)
        {
            var direction = spot - middle;
            if (view.z < 0f) direction = -direction;
            if (direction == Vector2.zero) direction = Vector2.down;
            var reach = middle - Vector2.one * Margin;
            var scale = Mathf.Min(reach.x / Mathf.Max(.01f, Mathf.Abs(direction.x)),
                reach.y / Mathf.Max(.01f, Mathf.Abs(direction.y)));
            spot = middle + direction * scale;
        }

        _marker.anchoredPosition = spot;
        _markerImage.color = Color.Lerp(Ui.Gold, Color.white, Mathf.PingPong(Time.unscaledTime * 1.5f, 1f) * .5f);
        var player = GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position;
        _distance.text = $"{Vector3.Distance(player, place):0}m";
        // Under the marker there is no room at the bottom of the screen.
        _label.anchoredPosition = new Vector2(0f, spot.y < Margin + 10f ? 22f : -2f);
        _label.sizeDelta = new Vector2(_distance.text.Length * 8f + 5f, 11f);
    }
}
