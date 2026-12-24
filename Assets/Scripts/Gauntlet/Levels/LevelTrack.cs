using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The run's level bar (Assets/Prefabs/UI/LevelTrack.prefab): the hero's portrait on the left with the
/// level it is at, an XP bar for the level in progress, and under the bar how far it has got and how much
/// is left to the next level. Purely a view of <see cref="GauntletRun.Levels"/> -- what a level-up pays is
/// handed out by <see cref="BattleRewardsPanel"/>.
///
/// Driven like the milestone track it replaces: under the end-of-match panel <see cref="BattleXpTrack"/>
/// feeds it the score as it is tallied (<see cref="ShowDriven"/>, <see cref="SetXp"/>), so the bar fills,
/// wraps round and punches the level up together with the number on the panel. <see cref="Show"/> tweens
/// it up by itself, for a screen with no tally to follow.
/// </summary>
public class LevelTrack : MonoBehaviour
{
    [Header("Hero")]
    [Tooltip("The run's hero's portrait: its minion art (the card art if it has none). The only place a " +
             "hero's minion art is shown; everywhere else uses its card art.")]
    [SerializeField] private Image portrait;
    [Tooltip("The run's hero's name: its card name (the asset name if it has none). Optional.")]
    [SerializeField] private TextMeshProUGUI heroNameText;
    [Tooltip("Pressing it opens the end-of-match panel's Hero Info tab, when that tab could be opened " +
             "from its own button. Optional.")]
    [SerializeField] private Button heroInfoButton;
    [Tooltip("The level the hero is at, over the portrait.")]
    [SerializeField] private TextMeshProUGUI levelText;
    [SerializeField] private string levelFormat = "{0}";
    [Tooltip("Punched when the bar reaches a new level: the portrait's frame, say. Empty punches the portrait.")]
    [SerializeField] private RectTransform levelUpPunchTarget;
    [SerializeField] private float levelUpPunch = 0.25f;

    [Header("Bar")]
    [Tooltip("Filled image (Horizontal): how far into the current level the XP is.")]
    [SerializeField] private Image barFill;
    [Tooltip("Cap drawn at the filled end of the bar, moved to follow the fill. A child of the fill, with " +
             "centred anchors. Optional.")]
    [SerializeField] private RectTransform barFillEnd;
    [SerializeField] private float barFillEndOffset;
    [SerializeField] private bool hideBarFillEndWhenEmpty = true;
    [Tooltip("Seconds Show takes to fill the bar up to newly gained XP.")]
    [SerializeField] private float xpFillDuration = 1f;

    [Header("Under the bar")]
    [Tooltip("XP into the level. {0} is the XP gained in this level, {1} what the level takes, {2} the run's total XP.")]
    [SerializeField] private TextMeshProUGUI xpText;
    [SerializeField] private string xpFormat = "{0} / {1} XP";
    [Tooltip("What is left. {0} is the XP still needed, {1} the next level.")]
    [SerializeField] private TextMeshProUGUI nextLevelText;
    [SerializeField] private string nextLevelFormat = "{0} XP to Level {1}";
    [SerializeField] private string maxLevelLabel = "Max Level";

    [Header("Level up")]
    [Tooltip("Shown and popped in for a moment when the bar reaches a new level, in the place of the " +
             "\"XP to Level\" text, which fades out for it and comes back after. Optional; kept hidden otherwise.")]
    [SerializeField] private RectTransform levelUpBadge;
    [SerializeField] private float levelUpBadgeHold = 1.2f;
    [SerializeField] private float levelUpBadgeIn = 0.25f;
    [SerializeField] private float levelUpBadgeOut = 0.2f;
    [Tooltip("How long the \"XP to Level\" text takes to fade out before the badge, and back in after it.")]
    [SerializeField] private float nextLevelFadeOut = 0.15f;
    [SerializeField] private float nextLevelFadeIn = 0.25f;
    [Tooltip("How far below its place the \"XP to Level\" text rises back in from.")]
    [SerializeField] private float nextLevelRise = 12f;

    /// <summary>Raised when the bar reaches a level it was not at, with that level.</summary>
    public event System.Action<int> LevelReached;

    private int _xpShown;
    private int _levelShown = -1;
    private Tween _fill;
    private Sequence _badge;
    private Vector3? _punchHome;

    /// <summary>The "XP to Level" text's fade, and where it rests, for the badge to take its place.</summary>
    private CanvasGroup _nextGroup;
    private Vector2 _nextHome;

    /// <summary>The XP the bar is drawn at.</summary>
    public int XpShown => _xpShown;

    void Awake()
    {
        if (heroInfoButton != null) heroInfoButton.onClick.AddListener(OpenHeroInfo);
    }

    private static void OpenHeroInfo()
    {
        var tabs = GameOverTabs.Resolve();
        if (tabs != null) tabs.Open(GameOverTabs.TabKind.HeroInfo);
    }

    /// <summary>Draws the bar at <paramref name="xp"/>, straight away: nothing fills or punches.</summary>
    public void ShowDriven(int xp)
    {
        _fill?.Kill();
        ShowHero();
        HideBadge();
        _levelShown = -1;
        Apply(xp, punch: false);
    }

    /// <summary>The XP the bar shows, for a track driven from outside. Reaching a level punches it.</summary>
    public void SetXp(int xp) => Apply(xp, punch: true);

    /// <summary>Fills the bar from <paramref name="fromXp"/> up to <paramref name="toXp"/> by itself.</summary>
    public void Show(int fromXp, int toXp)
    {
        ShowDriven(fromXp);
        if (toXp <= fromXp) return;

        _fill = DOVirtual.Float(fromXp, toXp, xpFillDuration, v => Apply(Mathf.RoundToInt(v), punch: true))
            .SetEase(Ease.OutCubic).SetTarget(this);
    }

    /// <summary>The run's hero on the portrait, and its name.</summary>
    public void ShowHero()
    {
        var hero = GauntletRun.Hero;
        if (heroNameText != null && hero != null)
            heroNameText.text = !string.IsNullOrEmpty(hero.cardName) ? hero.cardName : hero.name;

        if (portrait == null) return;

        var art = hero != null ? (hero.minionArt != null ? hero.minionArt : hero.cardArt) : null;
        if (art != null) portrait.sprite = art;
        portrait.enabled = portrait.sprite != null;

        // Authored with an Envelope Parent fitter under a mask, the art covers the frame whatever its shape.
        if (portrait.sprite != null && portrait.TryGetComponent(out AspectRatioFitter fitter))
            fitter.aspectRatio = portrait.sprite.rect.width / Mathf.Max(1f, portrait.sprite.rect.height);
    }

    private void Apply(int xp, bool punch)
    {
        _xpShown = xp;
        GauntletRun.LevelProgress(xp, out int level, out int into, out int span);
        bool max = GauntletRun.IsMaxLevel(xp);

        float fill = Mathf.Clamp01(into / (float)Mathf.Max(1, span));
        if (barFill != null) barFill.fillAmount = fill;
        ApplyBarFillEnd(fill);

        if (levelText != null) levelText.text = string.Format(levelFormat, level);
        if (xpText != null) xpText.text = max ? $"{xp} XP" : string.Format(xpFormat, into, span, xp);
        if (nextLevelText != null)
            nextLevelText.text = max ? maxLevelLabel : string.Format(nextLevelFormat, span - into, level + 1);

        if (_levelShown >= 0 && level > _levelShown)
        {
            if (punch) PlayLevelUp();
            LevelReached?.Invoke(level);
        }
        _levelShown = level;
    }

    private void PlayLevelUp()
    {
        var target = levelUpPunchTarget != null ? levelUpPunchTarget : portrait != null ? portrait.rectTransform : null;
        if (target != null)
        {
            target.DOKill(true);
            // Back to the size it is authored at, which need not be 1.
            if (_punchHome == null) _punchHome = target.localScale;
            target.localScale = _punchHome.Value;
            target.DOPunchScale(Vector3.one * levelUpPunch, 0.35f, 6, 0.5f);
        }

        if (levelUpBadge == null) return;
        _badge?.Kill();

        // The "XP to Level" text gives the badge its place: out, the badge pops in, holds and goes, then
        // the text rises back in. A level reached while it is still playing starts it over from here.
        var next = NextGroup();
        var nextRect = next != null ? (RectTransform)next.transform : null;
        if (nextRect != null) nextRect.anchoredPosition = _nextHome;

        levelUpBadge.gameObject.SetActive(true);
        levelUpBadge.localScale = Vector3.zero;

        _badge = DOTween.Sequence().SetTarget(this);
        if (next != null) _badge.Append(next.DOFade(0f, nextLevelFadeOut));
        _badge.Append(levelUpBadge.DOScale(1f, levelUpBadgeIn).SetEase(Ease.OutBack));
        _badge.AppendInterval(levelUpBadgeHold);
        _badge.Append(levelUpBadge.DOScale(0f, levelUpBadgeOut).SetEase(Ease.InBack));
        _badge.AppendCallback(() => levelUpBadge.gameObject.SetActive(false));
        if (next != null)
        {
            _badge.AppendCallback(() => nextRect.anchoredPosition = _nextHome + Vector2.down * nextLevelRise);
            _badge.Append(next.DOFade(1f, nextLevelFadeIn));
            _badge.Join(nextRect.DOAnchorPos(_nextHome, nextLevelFadeIn).SetEase(Ease.OutCubic));
        }
        _badge.OnComplete(HideBadge);
    }

    /// <summary>The "XP to Level" text's fade, added on first use; its resting place is read then.</summary>
    private CanvasGroup NextGroup()
    {
        if (_nextGroup != null || nextLevelText == null) return _nextGroup;

        _nextGroup = nextLevelText.GetComponent<CanvasGroup>();
        if (_nextGroup == null) _nextGroup = nextLevelText.gameObject.AddComponent<CanvasGroup>();
        _nextHome = nextLevelText.rectTransform.anchoredPosition;
        return _nextGroup;
    }

    /// <summary>The badge put away and the "XP to Level" text back in its place, at once.</summary>
    private void HideBadge()
    {
        _badge?.Kill();
        _badge = null;
        if (levelUpBadge != null) levelUpBadge.gameObject.SetActive(false);

        if (_nextGroup != null)
        {
            _nextGroup.alpha = 1f;
            ((RectTransform)_nextGroup.transform).anchoredPosition = _nextHome;
        }
    }

    /// <summary>Parks the bar's end cap on the filled edge, as the milestone track's does.</summary>
    private void ApplyBarFillEnd(float fill)
    {
        if (barFillEnd == null || barFill == null) return;

        if (hideBarFillEndWhenEmpty)
        {
            bool show = fill > 0f;
            if (barFillEnd.gameObject.activeSelf != show) barFillEnd.gameObject.SetActive(show);
        }

        var fillRect = barFill.rectTransform;
        var rect = fillRect.rect;
        float x = Mathf.Lerp(rect.xMin, rect.xMax, fill) + barFillEndOffset;

        var parent = barFillEnd.parent as RectTransform;
        if (parent != null && parent != fillRect)
            x = parent.InverseTransformPoint(fillRect.TransformPoint(new Vector3(x, 0f, 0f))).x;

        barFillEnd.anchoredPosition = new Vector2(x, barFillEnd.anchoredPosition.y);
    }

    void OnDestroy()
    {
        _fill?.Kill();
        _badge?.Kill();
        DOTween.Kill(this);
        if (levelUpPunchTarget != null) levelUpPunchTarget.DOKill();
        if (portrait != null) portrait.rectTransform.DOKill();
    }
}
