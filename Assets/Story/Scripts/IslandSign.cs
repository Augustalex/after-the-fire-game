using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// A plank with the name of the island, let down on two ropes when the player rolls ashore.
public class IslandSign : MonoBehaviour
{
    private const float ShownFor = 3.2f;
    private const float Rope = 24f;
    private const int Height = 21;
    private const float SameAgainAfter = 60f;

    private static readonly Color32 Wood = new(171, 118, 82, 255);
    private static readonly Color32 Light = new(201, 148, 103, 255);
    private static readonly Color32 Grain = new(146, 96, 71, 255);
    private static readonly Color32 Dark = new(112, 71, 62, 255);

    private static IslandInfo _last;
    private static float _lastAt;
    private static IslandSign _sign;

    private Texture2D _plank;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget() => (_last, _sign) = (null, null);

    public static void Show(IslandInfo island)
    {
        if (!Story.Instance.IsReady || _sign || island == _last && Time.time < _lastAt + SameAgainAfter) return;
        (_last, _lastAt) = (island, Time.time);
        var home = island.GetComponent<Island>();
        _sign = Ui.Box("IslandSign", Ui.Canvas, new Vector2(.5f, 1f), new Vector2(.5f, 1f), Vector2.zero, Vector2.zero)
            .gameObject.AddComponent<IslandSign>();
        _sign.Hang(island.islandName.Replace("<br>", " "), home && home.npc.HasGivenBeetle);
    }

    private void Hang(string words, bool hasBeetle)
    {
        var box = (RectTransform) transform;
        box.pivot = new Vector2(.5f, 1f);
        var text = Ui.Text("Name", box, Vector2.zero, Vector2.one, new Vector2(0f, 0f), Vector2.zero, Ui.Cream,
            TMPro.TextAlignmentOptions.Center);
        text.text = words;
        var width = Mathf.CeilToInt(text.GetPreferredValues(words).x) + 26 + (hasBeetle ? 18 : 0);
        width += width % 2;
        box.sizeDelta = new Vector2(width, Height);

        foreach (var side in new[] {-1f, 1f})
            Ui.Box("Rope", box, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(side * (width * .5f - 9f), 70f - 3f),
                new Vector2(2f, 70f), new Color(.8f, .68f, .5f));
        _plank = Saw(width, Height, words.GetHashCode());
        Ui.Picture("Plank", box, Vector2.one * .5f, Vector2.zero, new Vector2(width, Height), _plank);

        // Carved in: the light catches the lower edge of the letters.
        var shade = Instantiate(text, box);
        text.color = new Color(.29f, .17f, .19f);
        var offset = hasBeetle ? -9f : 0f;
        text.rectTransform.anchoredPosition = new Vector2(offset, -1f);
        shade.rectTransform.anchoredPosition = new Vector2(offset, 0f);
        text.transform.SetAsLastSibling();
        shade.transform.SetAsLastSibling();
        if (hasBeetle)
            Ui.Picture("Beetle", box, new Vector2(1f, .5f), new Vector2(-6f, 0f), new Vector2(20f, 20f), Story.Instance.assets.icons[0]);
        StartCoroutine(Swing(box));
    }

    private IEnumerator Swing(RectTransform box)
    {
        var story = Story.Instance;
        const float away = Height + 6f;
        box.anchoredPosition = new Vector2(0f, away);
        while (story.InScene || story.HasShows || story.Dialogue.IsOpen) yield return null;
        Sounds.Vary("knock", .25f, 1.3f);

        // Falls until the ropes catch it, and dangles.
        var (height, speed, lean, turn) = (away, 0f, 5f, 0f);
        for (var t = 0f; t < ShownFor && !(t > .5f && (story.InScene || story.Dialogue.IsOpen)); t += Time.deltaTime)
        {
            for (var step = 0; step < 4; step++)
            {
                var delta = Mathf.Min(Time.deltaTime, .05f) / 4f;
                speed += (height > -Rope ? -900f : (-Rope - height) * 420f - speed * 11f) * delta;
                height += speed * delta;
                turn += (-lean * 60f - turn * 3.2f) * delta;
                lean += turn * delta;
            }

            Put(box, height, lean);
            yield return null;
        }

        for (var t = 0f; t < 1f; t += Time.deltaTime / .45f)
        {
            // Gives a little before somebody pulls it up.
            Put(box, Mathf.LerpUnclamped(-Rope, away, t * t * (2.7f * t - 1.7f)), lean * (1f - t));
            yield return null;
        }

        Destroy(gameObject);
    }

    private static void Put(RectTransform box, float height, float lean)
    {
        box.anchoredPosition = new Vector2(0f, Mathf.Round(height));
        box.localRotation = Quaternion.Euler(0f, 0f, Mathf.Abs(lean) < .35f ? 0f : lean);
    }

    private void OnDestroy()
    {
        if (_plank) Destroy(_plank);
    }

    /// Two boards with grain, a knot and four nails, drawn pixel by pixel.
    private static Texture2D Saw(int width, int height, int seed)
    {
        var random = new System.Random(seed);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
        var pixels = new Color32[width * height];
        var middle = height / 2;
        var (left, right) = (new int[height], new int[height]);
        for (var y = 0; y < height; y++)
        {
            // Sawn by hand, so the two boards aren't quite as long.
            left[y] = (y < middle ? 0 : 2) + random.Next(2);
            right[y] = (y < middle ? 2 : 0) + random.Next(2);
        }

        bool Inside(int x, int y) => y >= 0 && y < height && x >= left[y] && x < width - right[y];
        for (var y = 0; y < height; y++)
        {
            var grain = y % 3 == 1 ? random.Next(6, 26) : 0;
            var start = random.Next(width);
            for (var x = 0; x < width; x++)
            {
                if (!Inside(x, y)) continue;
                var pixel = Wood;
                if ((x + start) % 37 < grain) pixel = Grain;
                if (y == height - 2 || y == middle - 1) pixel = Light;
                if (y == middle) pixel = Dark;
                if (!Inside(x - 1, y) || !Inside(x + 1, y) || !Inside(x, y - 1) || !Inside(x, y + 1)) pixel = Ui.Ink;
                pixels[y * width + x] = pixel;
            }
        }

        foreach (var x in new[] {8, width - 9})
        foreach (var y in new[] {4, height - 5})
            (pixels[y * width + x], pixels[(y + 1) * width + x]) = (Dark, Light);
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}
