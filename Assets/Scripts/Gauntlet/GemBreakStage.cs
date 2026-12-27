using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// What a won battle did to the player's soul gems: every gem held through the battle comes up, and after
/// a beat the ones that broke (<see cref="GauntletRun.GemsToShow"/>) crack and break, and stay lying there broken. Nothing is decided
/// here: the run rolled the gems as the battle was won.
///
/// The lower half of the battle over panel (<see cref="GauntletVictoryPanel"/>), which runs it once the
/// battle has been crossed out. Authored inactive.
/// </summary>
public class GemBreakStage : MonoBehaviour
{
    [Tooltip("Where the gems are laid out.")]
    [SerializeField] private ScatterArea area;
    [Tooltip("One gem (BonusCollapsed).")]
    [SerializeField] private BonusIcon gemPrefab;
    [Tooltip("Says that every gem held, when none broke.")]
    [SerializeField] private CanvasGroup noneBrokeMessage;

    [Header("Timing")]
    [SerializeField] private float popDuration = 0.3f;
    [SerializeField] private float popStagger = 0.08f;
    [Tooltip("The gems sitting whole, before any breaks.")]
    [SerializeField] private float holdBeforeBreak = 0.5f;
    [Tooltip("A gem shaking and cracking before it bursts.")]
    [SerializeField] private float crackDuration = 0.35f;
    [Tooltip("Between one gem starting to crack and the next.")]
    [SerializeField] private float breakStagger = 0.25f;
    [Tooltip("The broken gems lying there, before the panel can be proceeded past.")]
    [SerializeField] private float settleDuration = 0.6f;
    [SerializeField] private float shakeStrength = 3f;

    /// <summary>A gem has just burst. For the audio.</summary>
    public static event Action GemBroke;

    private readonly List<BonusIcon> _icons = new List<BonusIcon>();
    private Action _onSettled;

    /// <summary>Puts the gems up; <paramref name="onSettled"/> runs once the breaking is over. They stay up.</summary>
    /// <param name="rolled">
    /// They were at stake (a battle won): the broken ones break now, and none breaking is worth saying.
    /// Otherwise the broken ones were broken before, and come up that way.
    /// </param>
    public void Show(IReadOnlyList<GauntletRun.GemFate> gems, bool rolled, Action onSettled)
    {
        Hide();
        _onSettled = onSettled;

        gameObject.SetActive(true);
        if (noneBrokeMessage != null) noneBrokeMessage.alpha = 0f;

        StartCoroutine(Run(gems, rolled));
    }

    /// <summary>Takes the gems away at once.</summary>
    public void Hide()
    {
        StopAllCoroutines();
        _onSettled = null;

        if (noneBrokeMessage != null) noneBrokeMessage.DOKill();
        foreach (var icon in _icons)
            if (icon != null)
            {
                icon.transform.DOKill();
                // Off as well: destroyed only at the end of the frame, it would still be laid out with the next set.
                icon.gameObject.SetActive(false);
                Destroy(icon.gameObject);
            }
        _icons.Clear();
        gameObject.SetActive(false);
    }

    private IEnumerator Run(IReadOnlyList<GauntletRun.GemFate> gems, bool rolled)
    {
        foreach (var gem in gems)
        {
            var icon = Instantiate(gemPrefab, area.transform);
            icon.Show(gem.bonus, 1, SelectionSide.Player, broken: gem.broken && !rolled);
            _icons.Add(icon);
        }
        area.Arrange(gems.Count);

        for (int i = 0; i < _icons.Count; i++)
        {
            Vector3 scale = _icons[i].transform.localScale;
            _icons[i].transform.localScale = Vector3.zero;
            _icons[i].transform.DOScale(scale, popDuration).SetDelay(i * popStagger).SetEase(Ease.OutBack);
        }
        yield return new WaitForSeconds(popDuration + popStagger * Mathf.Max(0, _icons.Count - 1) + holdBeforeBreak);

        Coroutine last = null;
        for (int i = 0; i < _icons.Count; i++)
        {
            if (!rolled || !gems[i].broken) continue;
            if (last != null) yield return new WaitForSeconds(breakStagger);
            last = StartCoroutine(Break(_icons[i]));
        }
        if (last != null)
        {
            yield return last;
            yield return new WaitForSeconds(settleDuration);
        }
        else if (rolled && noneBrokeMessage != null) yield return noneBrokeMessage.DOFade(1f, 0.3f).WaitForCompletion();

        var onSettled = _onSettled;
        _onSettled = null;
        onSettled?.Invoke();
    }

    /// <summary>Two cracks, the second wider and shaking harder, then the burst.</summary>
    private IEnumerator Break(BonusIcon icon)
    {
        var rect = (RectTransform)icon.transform;
        float half = crackDuration * 0.5f;

        icon.Crack(0.45f);
        rect.DOShakeAnchorPos(half, shakeStrength * 0.5f, 30, 90f, false, false);
        yield return new WaitForSeconds(half);

        icon.Crack(1f);
        rect.DOShakeAnchorPos(half, shakeStrength, 40, 90f, false, false);
        yield return new WaitForSeconds(half);

        icon.Shatter();
        GemBroke?.Invoke();
    }

    private void OnDestroy()
    {
        if (noneBrokeMessage != null) noneBrokeMessage.DOKill();
        foreach (var icon in _icons)
            if (icon != null) icon.transform.DOKill();
    }
}
