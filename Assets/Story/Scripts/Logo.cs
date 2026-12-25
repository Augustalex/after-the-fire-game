using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// The name of the game, with a shadow so that it can be read in front of anything.
public class Logo : MonoBehaviour
{
    private static readonly Vector2 Size = new(256f, 256f);
    private RawImage _shadow;
    private RawImage _letters;

    public static Logo Show()
    {
        var logo = Ui.Box("Logo", Ui.Canvas, new Vector2(.5f, .7f), new Vector2(.5f, .7f), Vector2.zero, Size).gameObject.AddComponent<Logo>();
        ((RectTransform) logo.transform).pivot = Vector2.one * .5f;
        logo._shadow = logo.Layer("Shadow", new Vector2(2f, -2f));
        logo._letters = logo.Layer("Letters", Vector2.zero);
        logo.Alpha = 1f;
        return logo;
    }

    private RawImage Layer(string name, Vector2 offset)
    {
        var layer = Ui.Picture(name, transform, Vector2.one * .5f, offset, Size, Story.Instance.assets.logo);
        layer.rectTransform.pivot = Vector2.one * .5f;
        return layer;
    }

    public float Alpha
    {
        set
        {
            _shadow.color = new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, value);
            _letters.color = new Color(1f, 1f, 1f, value);
        }
    }

    /// Comes out of the light, stays for a while and goes away again.
    public IEnumerator Shine(float seconds)
    {
        for (var t = 0f; t < seconds; t += Time.deltaTime)
        {
            Alpha = Mathf.SmoothStep(0f, 1f, Mathf.Min(t / 1.2f, (seconds - t) / .9f));
            var drop = 1f - Mathf.Clamp01(t / 1.2f);
            ((RectTransform) transform).anchoredPosition = new Vector2(0f, Mathf.Round(-drop * drop * 26f));
            yield return null;
        }

        Destroy(gameObject);
    }
}
