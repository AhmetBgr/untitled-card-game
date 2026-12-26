using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// What a won battle did to the player's soul gems, between the outcome title and the result panel: every
/// gem held through the battle comes up, and after a beat the ones that broke
/// (<see cref="GauntletRun.GemsToShow"/>) crack and shatter. A click anywhere then takes it away and
/// brings the result in. Nothing is decided here: the run rolled the gems as the battle was won.
///
/// Authored inactive on the end-of-match panel, over all of it, with a full-screen graphic on this object
/// to take the click. Run by <see cref="GameOverPanelIntro"/>.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class GemBreakStage : MonoBehaviour, IPointerClickHandler
{
    [Tooltip("Where the gems are laid out.")]
    [SerializeField] private ScatterArea area;
    [Tooltip("One gem (BonusCollapsed).")]
    [SerializeField] private BonusIcon gemPrefab;
    [Tooltip("\"Click anywhere to proceed\": faded up once the breaking is over, which is when a click counts.")]
    [SerializeField] private CanvasGroup clickPrompt;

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
    [Tooltip("The shards falling away, before the prompt comes up.")]
    [SerializeField] private float settleDuration = 0.6f;
    [SerializeField] private float fadeOutDuration = 0.2f;
    [SerializeField] private float shakeStrength = 3f;

    /// <summary>A gem has just burst. For the audio.</summary>
    public static event Action GemBroke;

    private readonly List<BonusIcon> _icons = new List<BonusIcon>();
    private CanvasGroup _group;
    private Action _onDone;
    private bool _clickable;

    /// <summary>True from <see cref="Show"/> until a click has taken it away (or it is hidden).</summary>
    public bool IsUp { get; private set; }

    private CanvasGroup Group => _group != null ? _group : (_group = GetComponent<CanvasGroup>());

    /// <summary>Puts the gems up; <paramref name="onDone"/> runs once the player has clicked past them.</summary>
    public void Show(IReadOnlyList<GauntletRun.GemFate> gems, Action onDone)
    {
        Hide();
        _onDone = onDone;
        IsUp = true;

        gameObject.SetActive(true);
        Group.alpha = 1f;
        Group.blocksRaycasts = true;
        if (clickPrompt != null) clickPrompt.alpha = 0f;
        if (noneBrokeMessage != null) noneBrokeMessage.alpha = 0f;

        StartCoroutine(Run(gems));
    }

    /// <summary>Takes it away at once, without handing over: the end-of-match panel closing or re-posing.</summary>
    public void Hide()
    {
        StopAllCoroutines();
        _onDone = null;
        _clickable = false;
        IsUp = false;

        if (_group != null) _group.DOKill();
        if (clickPrompt != null) clickPrompt.DOKill();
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

    private IEnumerator Run(IReadOnlyList<GauntletRun.GemFate> gems)
    {
        foreach (var gem in gems)
        {
            var icon = Instantiate(gemPrefab, area.transform);
            icon.Show(gem.bonus, 1, SelectionSide.Player);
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
            if (!gems[i].broken) continue;
            if (last != null) yield return new WaitForSeconds(breakStagger);
            last = StartCoroutine(Break(_icons[i]));
        }
        if (last != null)
        {
            yield return last;
            yield return new WaitForSeconds(settleDuration);
        }
        else if (noneBrokeMessage != null) yield return noneBrokeMessage.DOFade(1f, 0.3f).WaitForCompletion();

        _clickable = true;
        if (clickPrompt != null)
            clickPrompt.DOFade(1f, 0.3f).OnComplete(() =>
                clickPrompt.DOFade(0.35f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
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

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_clickable) return;
        _clickable = false;

        GauntletRun.MarkGemsShown();
        if (clickPrompt != null) clickPrompt.DOKill();
        Group.blocksRaycasts = false;
        Group.DOFade(0f, fadeOutDuration).OnComplete(() =>
        {
            var onDone = _onDone;
            Hide();
            onDone?.Invoke();
        });
    }

    private void OnDestroy()
    {
        if (_group != null) _group.DOKill();
        if (clickPrompt != null) clickPrompt.DOKill();
        if (noneBrokeMessage != null) noneBrokeMessage.DOKill();
        foreach (var icon in _icons)
            if (icon != null) icon.transform.DOKill();
    }
}
