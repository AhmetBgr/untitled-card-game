using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The soul gem a bonus's icon sits in (BonusCollapsed, ShopBonusCollapsed): one of <see cref="gems"/>,
/// picked at random per run. A bonus keeps its gem for the whole run (<see cref="GauntletRun.BonusLookSeed"/>),
/// so it is the same stone on the shop shelf, in the hero's list and after a resume.
/// </summary>
[RequireComponent(typeof(Image))]
public class BonusGem : MonoBehaviour
{
    [Tooltip("The gems to pick from. Empty keeps the image as authored.")]
    [SerializeField] private Sprite[] gems;

    [Tooltip("The big pieces a breaking gem comes apart into, and where each starts, as a fraction of the gem's " +
             "size from its middle. Only needed where gems break (BonusCollapsed).")]
    [SerializeField] private Piece[] pieces;

    [Tooltip("The tint of a gem that is already broken, over its own.")]
    [SerializeField] private Color brokenTint = new Color(0.7f, 0.7f, 0.75f, 1f);
    [Tooltip("How far apart the pieces of a gem already broken lie: 1 = where they start when it breaks.")]
    [SerializeField] private float brokenSpread = 1.25f;

    private GameObject _remains;

    [System.Serializable]
    private struct Piece
    {
        public Sprite sprite;
        public Vector2 offset;
    }

    /// <summary>Comes apart: the gem is gone and its pieces drop from where it was, drawn at the gem's own scale.</summary>
    public void BreakApart()
    {
        var image = GetComponent<Image>();
        image.enabled = false;
        if (pieces == null || image.sprite == null) return;

        Vector2 size = image.rectTransform.rect.size;
        float unitsPerPixel = size.y / image.sprite.rect.height;
        foreach (var piece in pieces)
            if (piece.sprite != null)
                GemPiece.Drop(image, piece.sprite, Vector2.Scale(piece.offset, size), unitsPerPixel);
    }

    /// <param name="broken">Lies in its pieces instead of whole.</param>
    public void Show(BonusSO bonus, bool broken = false)
    {
        ShowSprite(bonus);
        GetComponent<Image>().enabled = !broken;
        if (broken && _remains == null) _remains = LayRemains();
        if (_remains != null) _remains.SetActive(broken);
    }

    /// <summary>The pieces, still, a little apart and turned: the same for every broken gem.</summary>
    private GameObject LayRemains()
    {
        var image = GetComponent<Image>();
        var remains = new GameObject("Remains", typeof(RectTransform));
        remains.layer = gameObject.layer;
        remains.transform.SetParent(transform, false);
        remains.transform.SetAsFirstSibling();
        if (pieces == null || image.sprite == null) return remains;

        Vector2 size = image.rectTransform.rect.size;
        float unitsPerPixel = size.y / image.sprite.rect.height;
        for (int i = 0; i < pieces.Length; i++)
        {
            if (pieces[i].sprite == null) continue;

            var go = new GameObject(pieces[i].sprite.name, typeof(RectTransform), typeof(CanvasRenderer));
            go.layer = gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(remains.transform, false);
            rect.sizeDelta = pieces[i].sprite.rect.size * unitsPerPixel;
            rect.anchoredPosition = Vector2.Scale(pieces[i].offset, size) * brokenSpread;
            rect.localRotation = Quaternion.Euler(0f, 0f, i % 2 == 0 ? 9f : -12f);

            var piece = go.AddComponent<Image>();
            piece.sprite = pieces[i].sprite;
            piece.color = image.color * brokenTint;
            piece.raycastTarget = false;
        }
        return remains;
    }

    private void ShowSprite(BonusSO bonus)
    {
        if (bonus == null || gems == null || gems.Length == 0) return;

        uint roll = (uint)GauntletRun.BonusLookSeed(bonus);
        GetComponent<Image>().sprite = gems[roll % (uint)gems.Length];
    }
}
