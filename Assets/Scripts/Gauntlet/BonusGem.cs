using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The soul gem a bonus's icon sits in (BonusCollapsed): one of <see cref="gems"/>,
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

    [Tooltip("The pieces jumping apart as the gem breaks, to where a broken gem's lie.")]
    [SerializeField] private float breakDuration = 0.35f;

    private GameObject _remains;

    [System.Serializable]
    private struct Piece
    {
        public Sprite sprite;
        public Vector2 offset;
    }

    /// <summary>
    /// Breaks where it is: the pieces jump apart from the whole gem's shape and stay lying there, the same
    /// as a gem shown already broken.
    /// </summary>
    public void BreakApart()
    {
        var image = GetComponent<Image>();
        image.enabled = false;
        if (_remains == null) _remains = LayRemains();
        _remains.SetActive(true);

        foreach (Transform child in _remains.transform)
        {
            var rect = (RectTransform)child;
            var piece = child.GetComponent<Image>();
            Vector2 rest = rect.anchoredPosition;
            Vector3 turn = rect.localEulerAngles;
            Color tint = piece.color;

            rect.anchoredPosition = rest / Mathf.Max(0.01f, brokenSpread);
            rect.localRotation = Quaternion.identity;
            piece.color = image.color;

            // Well past where it settles, so the break has some force to it.
            rect.DOAnchorPos(rest, breakDuration).SetEase(Ease.OutBack, 5f).SetLink(child.gameObject);
            rect.DOLocalRotate(turn, breakDuration).SetEase(Ease.OutBack, 3f).SetLink(child.gameObject);
            piece.DOColor(tint, breakDuration).SetLink(child.gameObject);
        }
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
