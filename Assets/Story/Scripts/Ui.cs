using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Builds the story's interface in the pixel style of the rest. The canvas is 320 by 180 units.
public static class Ui
{
    public static readonly Color Ink = new(.13f, .1f, .19f);
    public static readonly Color Paper = new(1f, .95f, .86f);
    public static readonly Color Gold = new(1f, .8f, .35f);
    public static readonly Color Faded = new(.72f, .68f, .75f);

    /// Lets the world shine through.
    public static readonly Color Shade = new(.13f, .1f, .19f, .72f);

    private static Sprite _diamond;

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
        Color color, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft)
    {
        var text = Box(name, parent, min, max, position, size).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = Story.Instance.assets.font;
        text.fontSize = 8f;
        text.lineSpacing = 35f;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    public static Sprite Diamond()
    {
        if (_diamond) return _diamond;
        const int size = 9;
        var texture = new Texture2D(size, size) {filterMode = FilterMode.Point};
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
            texture.SetPixel(x, y, Mathf.Abs(x - 4) + Mathf.Abs(y - 4) <= 4 ? Color.white : Color.clear);
        texture.Apply();
        return _diamond = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 1f);
    }

    /// Goes on to the next line of a conversation, or starts one.
    public static bool ConfirmPressed =>
        Keyboard.current is { } keys && (keys.eKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame ||
                                         keys.enterKey.wasPressedThisFrame) ||
        Gamepad.current is { } pad && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);

    public static bool TalkPressed =>
        Keyboard.current is { } keys && keys.eKey.wasPressedThisFrame ||
        Gamepad.current is { } pad && pad.buttonEast.wasPressedThisFrame;

    public static bool NextQuestPressed =>
        Keyboard.current is { } keys && keys.tabKey.wasPressedThisFrame ||
        Gamepad.current is { } pad && pad.dpad.up.wasPressedThisFrame;
}
