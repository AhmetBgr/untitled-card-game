using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The look of the shop's Rest item, the Soul Draught (ShopRestItem): a corked bottle with a soul drifting
/// in it. Bought, the soul slips out through the neck, rises and fades, and the bottle is left open and
/// empty. Only the look: the healing is the Rest bonus's (<see cref="BonusEffect.Rest"/>).
///
/// Sits on the bottle's back layer (the glass and what is in it); the soul and the bottle's front layer are
/// children, in that order, so the soul shows through the glass.
/// </summary>
[RequireComponent(typeof(Image))]
public class SoulDraught : MonoBehaviour
{
    [Header("Bottle")]
    [SerializeField] private Image front;
    [SerializeField] private Sprite fullBack;
    [SerializeField] private Sprite emptyBack;
    [SerializeField] private Sprite corkedFront;
    [SerializeField] private Sprite openFront;

    [Header("Soul")]
    [Tooltip("Its authored place is where it drifts, inside the bottle.")]
    [SerializeField] private Image soul;
    [Tooltip("So a soul on its way out isn't faded down with the sold item.")]
    [SerializeField] private CanvasGroup soulGroup;
    [SerializeField] private Sprite[] soulFrames;
    [SerializeField] private float framesPerSecond = 8f;
    [Tooltip("How far it drifts from its place, sideways and up.")]
    [SerializeField] private Vector2 drift = new Vector2(8f, 5f);
    [SerializeField] private float driftPeriod = 3.2f;

    [Header("Drinking")]
    [SerializeField] private float riseHeight = 190f;
    [SerializeField] private float riseDuration = 1.6f;
    [SerializeField] private float riseSway = 14f;
    [Tooltip("The soul's size at the top of its rise, from its size in the bottle.")]
    [SerializeField] private float riseScale = 1.6f;

    private Image _back;
    private Vector2 _soulHome;
    private bool _initialised;
    private bool _spent;
    private Tween _rise;

    private bool Rising => _rise != null && _rise.IsActive();

    private void Init()
    {
        if (_initialised) return;
        _initialised = true;
        _back = GetComponent<Image>();
        _soulHome = soul.rectTransform.anchoredPosition;
    }

    /// <summary>Full, or already drunk. Leaves a soul that is on its way out to finish.</summary>
    public void Show(bool spent)
    {
        Init();
        _spent = spent;
        if (!spent) StopRise();

        _back.sprite = spent ? emptyBack : fullBack;
        front.sprite = spent ? openFront : corkedFront;
        soul.enabled = !spent || Rising;
    }

    /// <summary>The bottle has just been bought: it is emptied, and the soul leaves it.</summary>
    public void Drink()
    {
        Init();
        StopRise();

        soulGroup.ignoreParentGroups = true;
        _rise = DOVirtual.Float(0f, 1f, riseDuration, PoseRising).SetEase(Ease.InOutSine).SetLink(gameObject)
            .OnComplete(StopRise);
        Show(spent: true);
    }

    private void PoseRising(float t)
    {
        // Straight through the neck, and swaying only once it is out in the open.
        float open = Mathf.InverseLerp(0.3f, 1f, t);
        var rect = soul.rectTransform;
        rect.anchoredPosition = new Vector2(
            Mathf.Lerp(rect.anchoredPosition.x, _soulHome.x, 0.2f) * (1f - open) + _soulHome.x * open
                + Mathf.Sin(open * Mathf.PI * 3f) * riseSway * open,
            _soulHome.y + riseHeight * t);
        rect.localScale = Vector3.one * Mathf.Lerp(1f, riseScale, open);
        soulGroup.alpha = 1f - Mathf.InverseLerp(0.65f, 1f, t);
    }

    /// <summary>The soul back in its place, seen only in a full bottle.</summary>
    private void StopRise()
    {
        _rise?.Kill();
        _rise = null;
        soulGroup.ignoreParentGroups = false;
        soulGroup.alpha = 1f;
        soul.rectTransform.anchoredPosition = _soulHome;
        soul.rectTransform.localScale = Vector3.one;
        soul.enabled = !_spent;
    }

    private void Update()
    {
        if (!_initialised || !soul.enabled) return;

        if (soulFrames.Length > 0)
            soul.sprite = soulFrames[(int)(Time.unscaledTime * framesPerSecond) % soulFrames.Length];
        if (Rising) return;

        float turn = Time.unscaledTime / driftPeriod * Mathf.PI * 2f;
        soul.rectTransform.anchoredPosition =
            _soulHome + new Vector2(Mathf.Sin(turn) * drift.x, Mathf.Sin(turn * 2f) * drift.y);
    }

    // The tab can be left while the soul is still rising.
    private void OnDisable()
    {
        if (_initialised) StopRise();
    }
}
