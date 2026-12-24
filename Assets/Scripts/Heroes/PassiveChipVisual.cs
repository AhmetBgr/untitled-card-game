using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// How a hero passive looks: frame, icon and outline. PassiveChipVisual.prefab is nested in both the
/// board's PassiveIndicator and the UI's PassiveChip, so the two cannot drift apart. It holds no rules;
/// <see cref="HeroPassiveIndicator"/> and <see cref="PassiveChipButton"/> decide what it shows.
///
/// Authored at board size. To make a chip bigger, scale this object's root: resizing the parts would
/// change the proportions the prefab exists to keep.
/// </summary>
public class PassiveChipVisual : MonoBehaviour
{
    [SerializeField] private Image frame;
    [SerializeField] private Image icon;

    [Tooltip("Ring around the frame: an aura on the board, and the inline of any forged passive.")]
    [SerializeField] private Image outline;

    [Tooltip("Size of one icon pixel, in this prefab's units. Icons are sized by pixel rather than fitted to a " +
             "box because some are drawn on a padded canvas and some are not; fitting would shrink the padded ones.")]
    [SerializeField] private float unitsPerIconPixel = 0.17f;

    [Tooltip("Largest the drawn part of an icon may get, in this prefab's units. Bigger art is scaled down to it.")]
    [SerializeField] private Vector2 maxIconSize = new Vector2(3.8f, 4f);

    [Tooltip("The faint breathing material of an aura outline. A forged outline is drawn solid instead.")]
    [SerializeField] private Material auraMaterial;

    [SerializeField] private Color outlineColor = Color.white;

    [Tooltip("Outline colour for a FORGED passive (same yellow as a forged minion's inline).")]
    [SerializeField] private Color forgedOutlineColor = new Color(1f, 0.82f, 0.2f, 1f);

    /// <summary>The frame's rect, for matching one chip's on-screen size to another's.</summary>
    public RectTransform Frame => frame != null ? frame.rectTransform : (RectTransform)transform;

    /// <summary>
    /// Shows <paramref name="sprite"/> at the shared pixel scale, smaller only if its art would not fit
    /// the frame; null hides the icon.
    /// </summary>
    public void SetIcon(Sprite sprite)
    {
        if (icon == null) return;

        icon.gameObject.SetActive(sprite != null);
        if (sprite == null) return;

        icon.sprite = sprite;
        icon.rectTransform.sizeDelta = sprite.rect.size * IconScale(sprite);
    }

    private float IconScale(Sprite sprite)
    {
        // The sprite's mesh hugs the art, so padding around it does not count towards the limit.
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (Vector2 vertex in sprite.vertices)
        {
            min = Vector2.Min(min, vertex);
            max = Vector2.Max(max, vertex);
        }

        Vector2 art = (max - min) * sprite.pixelsPerUnit;
        if (!(art.x > 0f && art.y > 0f)) return unitsPerIconPixel;
        return Mathf.Min(unitsPerIconPixel, maxIconSize.x / art.x, maxIconSize.y / art.y);
    }

    public void SetIconTint(Color tint)
    {
        if (icon != null) icon.color = tint;
    }

    public void SetOutline(bool visible, bool forged)
    {
        if (outline == null) return;

        outline.gameObject.SetActive(visible);
        outline.material = forged ? null : auraMaterial;
        outline.color = forged ? forgedOutlineColor : outlineColor;
    }
}
