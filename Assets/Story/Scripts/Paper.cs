using UnityEngine;
using UnityEngine.UI;

/// A torn piece of paper, drawn pixel by pixel in the size it is needed. One pixel is one unit of the interface.
[RequireComponent(typeof(RawImage))]
public class Paper : MonoBehaviour
{
    /// Room around the paper for its shadow.
    private const int Margin = 3;

    private static readonly Color32 Clear = new(0, 0, 0, 0);
    private static readonly Color32 Shadow = new(45, 28, 50, 80);

    private RawImage _image;
    private Texture2D _texture;
    private Color32 _colour;
    private int _seed;

    /// Fills its parent. The paper follows the parent's size through Fit.
    public static Paper Add(RectTransform parent, Color colour, int seed)
    {
        var sheet = Ui.Box("Paper", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.one * (Margin * 2));
        sheet.SetAsFirstSibling();
        var paper = sheet.gameObject.AddComponent<Paper>();
        paper._image = sheet.GetComponent<RawImage>();
        paper._image.raycastTarget = false;
        paper._colour = colour;
        paper._seed = seed;
        paper.Fit(parent.sizeDelta);
        return paper;
    }

    public void Recolour(Color colour)
    {
        if (_colour.Equals((Color32) colour)) return;
        _colour = colour;
        Draw(_texture.width, _texture.height);
    }

    public void Fit(Vector2 size)
    {
        var (width, height) = (Mathf.Max(8, Mathf.RoundToInt(size.x)) + Margin * 2, Mathf.Max(8, Mathf.RoundToInt(size.y)) + Margin * 2);
        if (_texture && _texture.width == width && _texture.height == height) return;
        if (_texture) Destroy(_texture);
        _texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
        _image.texture = _texture;
        Draw(width, height);
    }

    private void OnDestroy()
    {
        if (_texture) Destroy(_texture);
    }

    private void Draw(int width, int height)
    {
        var random = new System.Random(_seed);
        var (left, right) = (Tear(random, height), Tear(random, height));
        var (bottom, top) = (Tear(random, width), Tear(random, width));
        bool Inside(int x, int y) => x >= 0 && y >= 0 && x < width && y < height &&
                                     x >= Margin + left[y] && x < width - Margin - right[y] &&
                                     y >= Margin + bottom[x] && y < height - Margin - top[x];

        var edge = Darker(_colour, .8f);
        var pixels = new Color32[width * height];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var pixel = Clear;
            if (Inside(x, y))
            {
                // Lit from above: the lower and right edges are in the shade. A few fibres run through the paper.
                pixel = !Inside(x, y - 1) || !Inside(x + 1, y) ? edge : _colour;
                var fibre = random.Next(220);
                if (fibre < 3) pixel = Darker(_colour, .955f);
            }
            else if (Inside(x - 1, y + 2))
            {
                pixel = Shadow;
            }

            pixels[y * width + x] = pixel;
        }

        _texture.SetPixels32(pixels);
        _texture.Apply();
    }

    /// How far the edge is torn in, for each pixel along it.
    private static int[] Tear(System.Random random, int length)
    {
        var tear = new int[length];
        var depth = 1;
        for (var i = 0; i < length; i++)
        {
            if (random.Next(5) == 0) depth = Mathf.Clamp(depth + random.Next(3) - 1, 0, 2);
            tear[i] = depth;
        }

        return tear;
    }

    private static Color32 Darker(Color32 colour, float by) =>
        new((byte) (colour.r * by), (byte) (colour.g * by), (byte) (colour.b * by), 255);
}
