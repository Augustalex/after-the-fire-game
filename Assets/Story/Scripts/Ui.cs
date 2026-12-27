using System;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// Builds the story's interface out of paper, ink and stickers. It has a canvas of its own with twice as fine pixels as
/// the world, so that it stays small, and it always fits the screen.
public static class Ui
{
    // On paper.
    public static readonly Color Ink = new(.25f, .17f, .26f);
    public static readonly Color Faded = new(.58f, .5f, .51f);
    public static readonly Color Red = new(.75f, .24f, .32f);
    public static readonly Color Green = new(.33f, .49f, .27f);
    public static readonly Color Cream = new(.97f, .93f, .83f);
    public static readonly Color Worn = new(.87f, .79f, .66f);

    // Straight on the picture.
    public static readonly Color Snow = new(1f, .98f, .94f);
    public static readonly Color Sun = new(1f, .8f, .36f);

    public const float FontSize = 10f;
    private const string SizeSetting = "TextSize";
    private static readonly float[] Widths = {760f, 640f, 540f};

    private static CanvasScaler _scaler;
    private static RectTransform _world;
    private static Image _curtain;
    private static bool _pad;

    public static RectTransform Canvas { get; private set; }

    // ---- Canvas ---------------------------------------------------------------------------------

    public static RectTransform CreateCanvas()
    {
        var canvas = new GameObject("StoryCanvas").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        _scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        TextSize = TextSize;
        Canvas = (RectTransform) canvas.transform;
        _world = (RectTransform) GameObject.Find("CameraRenderTexture").transform;
        if (Application.isMobilePlatform) FillWideScreens();
        return Canvas;
    }

    /// Phones are wider than the picture of the world. They get more pixels at the sides, and not black edges.
    private static void FillWideScreens()
    {
        var (longest, shortest) = (Mathf.Max(Screen.width, Screen.height), Mathf.Min(Screen.width, Screen.height));
        var film = (RenderTexture) _world.GetComponent<RawImage>().texture;
        var width = Mathf.CeilToInt(film.height * longest / (float) shortest / 2f) * 2;
        if (width <= film.width) return;
        film.Release();
        film.width = width;
        film.Create();
        _world.GetComponentInParent<AspectRatioFitter>().aspectRatio = width / (float) film.height;
    }

    /// What the rounded corners and the camera of a phone take of the canvas.
    public static (float left, float right, float bottom, float top) Edge
    {
        get
        {
            var safe = Screen.safeArea;
            var unit = Canvas.rect.width / Mathf.Max(1, Screen.width);
            return (safe.xMin * unit, (Screen.width - safe.xMax) * unit, safe.yMin * unit, (Screen.height - safe.yMax) * unit);
        }
    }

    /// Where a spot on the screen is on the canvas, from its lower left corner.
    public static Vector2 OnCanvas(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(Canvas, screen, EyeOf(Canvas), out var spot);
        return spot - Canvas.rect.min;
    }

    /// Whether a spot on the screen is on a part of the interface, or at most so far beside it.
    public static bool IsOver(RectTransform part, Vector2 screen, float beside = 0f)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(part, screen, EyeOf(Canvas), out var spot);
        var rect = part.rect;
        return spot.x > rect.xMin - beside && spot.x < rect.xMax + beside && spot.y > rect.yMin - beside && spot.y < rect.yMax + beside;
    }

    /// 0 is small, 1 is normal and 2 is large, which is what a small screen needs.
    public static int TextSize
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(SizeSetting, Application.isMobilePlatform ? 2 : 1), 0, Widths.Length - 1);
        set
        {
            PlayerPrefs.SetInt(SizeSetting, value);
            _scaler.referenceResolution = new Vector2(Widths[value], Widths[value] * 9f / 16f);
        }
    }

    /// Where something in the world is on the canvas, from its lower left corner. The picture of the world is wider
    /// than some screens. False if it is behind the camera.
    public static bool Locate(Vector3 place, out Vector2 spot)
    {
        spot = default;
        var camera = Camera.main;
        if (!camera || !_world) return false;
        var view = camera.WorldToViewportPoint(place);
        var rect = _world.rect;
        var shown = _world.TransformPoint(rect.xMin + view.x * rect.width, rect.yMin + view.y * rect.height, 0f);
        var screen = RectTransformUtility.WorldToScreenPoint(EyeOf(_world), shown);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(Canvas, screen, EyeOf(Canvas), out spot);
        spot -= Canvas.rect.min;
        return view.z > 0f;
    }

    private static Camera EyeOf(RectTransform part)
    {
        var canvas = part.GetComponentInParent<Canvas>().rootCanvas;
        return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
    }

    /// Black in front of the world, from 0 to 1. Text is in front of it.
    public static float Curtain
    {
        get => _curtain ? _curtain.color.a : 0f;
        set
        {
            if (!_curtain)
            {
                _curtain = Box("Curtain", Canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.one * 20f, Color.black)
                    .GetComponent<Image>();
                _curtain.transform.SetAsFirstSibling();
            }

            _curtain.color = new Color(.05f, .03f, .07f, value);
            _curtain.enabled = value > 0f;
        }
    }

    private static RectTransform[] _bars;
    private static float _barsOut;

    /// Dark strips above and below the picture, for as long as the story holds the camera. From 0 to 1.
    public static float Bars
    {
        get => _barsOut;
        set
        {
            const float height = 17f;
            if (_bars == null || !_bars[0])
                _bars = new[] {0f, 1f}.Select(side =>
                {
                    var bar = Box("Bar", Canvas, new Vector2(0f, side), new Vector2(1f, side), Vector2.zero, new Vector2(20f, height),
                        new Color(.05f, .03f, .07f));
                    bar.SetAsFirstSibling();
                    return bar;
                }).ToArray();
            _barsOut = value;
            var hidden = Mathf.Round((1f - Mathf.SmoothStep(0f, 1f, value)) * (height + 1f));
            for (var i = 0; i < 2; i++) _bars[i].anchoredPosition = new Vector2(0f, i == 0 ? -hidden : hidden);
        }
    }

    // ---- Parts ----------------------------------------------------------------------------------

    public static RectTransform Box(string name, Transform parent, Vector2 min, Vector2 max, Vector2 position, Vector2 size,
        Color? color = null)
    {
        var box = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        box.SetParent(parent, false);
        box.anchorMin = min;
        box.anchorMax = max;
        box.pivot = new Vector2((min.x + max.x) * .5f, (min.y + max.y) * .5f);
        box.anchoredPosition = position;
        box.sizeDelta = size;
        if (color is not { } fill) return box;
        var image = box.gameObject.AddComponent<Image>();
        image.color = fill;
        image.raycastTarget = false;
        return box;
    }

    public static TMP_Text Text(string name, Transform parent, Vector2 min, Vector2 max, Vector2 position, Vector2 size,
        Color color, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft, int zoom = 1)
    {
        var text = Box(name, parent, min, max, position, size).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = Story.Instance.assets.font;
        text.fontSize = FontSize * zoom;
        text.lineSpacing = 10f;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    public static RawImage Picture(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Texture texture)
    {
        var picture = Box(name, parent, anchor, anchor, position, size).gameObject.AddComponent<RawImage>();
        picture.texture = texture;
        picture.raycastTarget = false;
        return picture;
    }

    /// Draws a small picture from rows of letters: '#' is white, 'o' is ink and the rest is clear.
    public static Texture2D Draw(params string[] rows)
    {
        var texture = new Texture2D(rows[0].Length, rows.Length, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
        for (var y = 0; y < rows.Length; y++)
        for (var x = 0; x < rows[0].Length; x++)
            texture.SetPixel(x, rows.Length - 1 - y, rows[y][x] switch {'#' => Color.white, 'o' => Ink, _ => Color.clear});
        texture.Apply();
        return texture;
    }

    public static string Paint(string text, Color colour) => $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>{text}</color>";

    // ---- Keys -----------------------------------------------------------------------------------

    /// Texts name keys like {use}. The player sees the name on what they hold in their hands.
    public static string Keys(string text)
    {
        if (text == null || text.IndexOf('{') < 0) return text;
        if (TouchControls.IsUsed)
        {
            // In scenes there are no buttons, and touching the screen anywhere will do.
            if (!TouchControls.IsShown && !Story.Instance.Journal.IsOpen) text = text.Replace("Press {use}", "Tap");
            foreach (var (name, _, _, touch) in Names) text = text.Replace(name, Paint(touch, Red));
            return text;
        }

        if (Gamepad.current is { } pad && (Keyboard.current == null || pad.lastUpdateTime > Keyboard.current.lastUpdateTime)) _pad = true;
        else if (Keyboard.current != null) _pad = false;
        foreach (var (name, key, button, _) in Names) text = text.Replace(name, Paint(_pad ? button : key, Red));
        return text;
    }

    private static readonly (string, string, string, string)[] Names =
    {
        ("{use}", "E", "B", "USE"), ("{build}", "CTRL", "LT", "BUILD"), ("{dig}", "LEFT CLICK", "RT", "DIG"),
        ("{jump}", "SPACE", "A", "JUMP"), ("{throw}", "Q", "X", "THROW"), ("{fast}", "SHIFT", "RB", "THE STICK FAR OUT"),
        ("{next}", "TAB", "D-PAD UP", "THE NOTE"), ("{book}", "ESC", "START", "THE BOOK"),
        ("{move}", "WASD", "LEFT STICK", "THE STICK"), ("{look}", "MOUSE", "RIGHT STICK", "A SWIPE"), ("{page}", "A/D", "LB/RB", "A TAP")
    };

    /// The frame in which a test presses the key for talking.
    public static int BotPressesIn { get; set; } = -1;

    /// Goes on to the next line of a conversation, or starts one.
    public static bool ConfirmPressed =>
        BotPressesIn == Time.frameCount || !Story.Instance.Journal.IsOpen &&
        (TouchControls.Confirmed || Keyboard.current is { } keys && (keys.eKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame ||
                                          keys.enterKey.wasPressedThisFrame) ||
         Mouse.current is { } mouse && mouse.leftButton.wasPressedThisFrame ||
         Gamepad.current is { } pad && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame));

    public static bool TalkPressed =>
        BotPressesIn == Time.frameCount || TouchControls.UsePressed ||
        Keyboard.current is { } keys && keys.eKey.wasPressedThisFrame ||
        Gamepad.current is { } pad && pad.buttonEast.wasPressedThisFrame;

    public static bool NextQuestPressed =>
        TouchControls.NotePressed ||
        Keyboard.current is { } keys && keys.tabKey.wasPressedThisFrame ||
        Gamepad.current is { } pad && pad.dpad.up.wasPressedThisFrame;
}

/// Text that can be read on top of any picture: it has an edge of ink.
public class OutlinedText : MonoBehaviour
{
    private static readonly Regex Colours = new("<.*?>");
    private TMP_Text[] _copies;

    public static OutlinedText Add(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color colour,
        int zoom = 1)
    {
        var box = Ui.Box(name, parent, anchor, anchor, position, size);
        var text = box.gameObject.AddComponent<OutlinedText>();
        text._copies = new TMP_Text[9];
        for (var i = 0; i < 9; i++)
        {
            // The middle one goes last, on top of the others.
            var k = (i + 5) % 9;
            var offset = new Vector2(k % 3 - 1, k / 3 - 1) * zoom;
            text._copies[i] = Ui.Text("Text", box, Vector2.zero, Vector2.one, offset, Vector2.zero, i == 8 ? colour : Ui.Ink,
                TextAlignmentOptions.Center, zoom);
        }

        return text;
    }

    public string Value
    {
        set
        {
            if (_copies[8].text == value) return;
            foreach (var copy in _copies) copy.text = Colours.Replace(value, "");
            _copies[8].text = value;
        }
    }

    public float Alpha
    {
        set
        {
            foreach (var copy in _copies) copy.alpha = value;
        }
    }
}
