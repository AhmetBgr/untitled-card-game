using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One big piece of a broken soul gem (<see cref="BonusGem.BreakApart"/>): parts from the rest, tumbles
/// down and fades, then destroys itself.
/// </summary>
public class GemPiece : MonoBehaviour
{
    private const float Life = 0.85f;
    private const float Gravity = 700f;

    private Image _image;
    private Vector2 _velocity;
    private float _spin;
    private float _time;

    /// <param name="gem">The gem's image: the piece is laid over it, in its tint.</param>
    /// <param name="offset">From the gem's middle, in canvas units.</param>
    public static void Drop(Image gem, Sprite sprite, Vector2 offset, float unitsPerPixel)
    {
        var go = new GameObject(sprite.name, typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = gem.gameObject.layer;

        var rect = (RectTransform)go.transform;
        rect.SetParent(gem.rectTransform, false);
        rect.sizeDelta = sprite.rect.size * unitsPerPixel;
        rect.anchoredPosition = offset;

        var piece = go.AddComponent<GemPiece>();
        piece._image = go.AddComponent<Image>();
        piece._image.sprite = sprite;
        piece._image.color = gem.color;
        piece._image.raycastTarget = false;
        piece._velocity = offset.normalized * Random.Range(50f, 100f) + Vector2.up * Random.Range(30f, 90f);
        piece._spin = Random.Range(40f, 130f) * (offset.x > 0f ? -1f : 1f);
    }

    private void Update()
    {
        _time += Time.deltaTime;
        if (_time >= Life)
        {
            Destroy(gameObject);
            return;
        }

        _velocity += Vector2.down * (Gravity * Time.deltaTime);
        var rect = (RectTransform)transform;
        rect.anchoredPosition += _velocity * Time.deltaTime;
        rect.Rotate(0f, 0f, _spin * Time.deltaTime);

        var tint = _image.color;
        tint.a = 1f - Mathf.InverseLerp(Life * 0.6f, Life, _time);
        _image.color = tint;
    }
}
