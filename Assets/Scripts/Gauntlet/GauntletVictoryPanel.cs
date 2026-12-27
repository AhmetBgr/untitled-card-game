using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// The panel every battle of a Forged in Battle run puts up before its end-of-match review, under the
/// outcome title and on its own -- no tab bar, no Result tab. First the run's battle progress, with the
/// battle just won crossed out in front of the player (<see cref="BattleTrackView"/>); then, under it, the
/// soul gems held through the battle and which of them broke (<see cref="GemBreakStage"/>). A battle lost is
/// not crossed out, the skull that ended the run swells instead, and breaks no gems. The battle that wins
/// the run has no gems to show, and neither has a player holding none.
///
/// The outcome title plays first (<see cref="GameOverPanelIntro"/>), this comes up once it has risen. Its
/// prompt comes up when everything has played, and a click anywhere then hands the panel over to the tabs.
///
/// Authored inactive on the end-of-match panel, over all of it: its own clear graphic takes the clicks,
/// so that an early one does not fast-forward the tally waiting underneath. Hidden by switching it off,
/// which it can be: nothing on it runs while it is away.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class GauntletVictoryPanel : MonoBehaviour, IPointerClickHandler
{
    [Tooltip("\"Click anywhere to proceed\": faded up once everything has played, which is when a click counts.")]
    [SerializeField] private CanvasGroup clickPrompt;

    [Tooltip("The run's battles: the one just won is crossed out once the panel is up, or the one lost swells.")]
    [SerializeField] private BattleTrackView battleTrack;
    [Tooltip("From the panel being fully up to the battle's outcome playing on the track.")]
    [SerializeField] private float strikeDelay = 0.45f;

    [Tooltip("The gems, once the battle has been crossed out.")]
    [SerializeField] private GemBreakStage gemStage;

    [Header("Layout")]
    [Tooltip("Height of the battle track when there are gems to show under it.")]
    [SerializeField] private float trackYWithGems = 300f;
    [SerializeField] private float promptYWithGems = -510f;
    [Tooltip("Height of the battle track when it has the panel to itself.")]
    [SerializeField] private float trackYAlone = 60f;
    [SerializeField] private float promptYAlone = -160f;

    [Header("Timing")]
    [SerializeField] private float fadeInDuration = 0.3f;
    [Tooltip("The panel grows to its size from this scale as it fades in.")]
    [SerializeField] private float startScale = 0.85f;
    [SerializeField] private Ease scaleEase = Ease.OutBack;
    [SerializeField] private float fadeOutDuration = 0.2f;

    private CanvasGroup _group;
    private System.Action _onResume;
    private bool _clickable;

    /// <summary>True from <see cref="Show"/> until a click has handed the panel over (or it is hidden).</summary>
    public bool IsUp { get; private set; }

    private CanvasGroup Group => _group != null ? _group : (_group = GetComponent<CanvasGroup>());

    /// <summary>
    /// Puts the panel up for a battle <paramref name="won"/> or lost, with <paramref name="gems"/> after
    /// the battle progress when there are any; <paramref name="onResume"/> runs once a click has taken it away again.
    /// </summary>
    public void Show(bool won, IReadOnlyList<GauntletRun.GemFate> gems, System.Action onResume)
    {
        _onResume = onResume;
        IsUp = true;

        gameObject.SetActive(true);
        transform.DOKill();
        Group.DOKill();

        Group.alpha = 0f;
        Group.blocksRaycasts = true;
        transform.localScale = Vector3.one * startScale;

        bool showGems = gemStage != null && gems != null && gems.Count > 0;
        if (gemStage != null) gemStage.Hide();
        _clickable = false;
        if (clickPrompt != null)
        {
            clickPrompt.DOKill();
            clickPrompt.alpha = 0f;
            SetY(clickPrompt.transform, showGems ? promptYWithGems : promptYAlone);
        }

        Group.DOFade(1f, fadeInDuration).SetLink(gameObject);
        transform.DOScale(1f, fadeInDuration).SetEase(scaleEase).SetLink(gameObject);

        System.Action afterTrack = () =>
        {
            if (showGems) gemStage.Show(gems, rolled: won, LetClick);
            else LetClick();
        };

        if (battleTrack == null)
        {
            afterTrack();
            return;
        }
        battleTrack.ShowBeforeOutcome(won);
        SetY(battleTrack.transform, showGems ? trackYWithGems : trackYAlone);
        if (won) battleTrack.StrikeWon(fadeInDuration + strikeDelay, afterTrack);
        else battleTrack.PulseLost(fadeInDuration + strikeDelay, afterTrack);
    }

    /// <summary>Takes the panel away at once, without handing over: the end-of-match panel closing or re-posing.</summary>
    public void Hide()
    {
        _onResume = null;
        IsUp = false;
        _clickable = false;

        transform.DOKill();
        if (_group != null) _group.DOKill();
        if (clickPrompt != null) clickPrompt.DOKill();
        if (gemStage != null) gemStage.Hide();
        gameObject.SetActive(false);
    }

    /// <summary>Everything has played: the prompt comes up, breathing, and a click counts.</summary>
    private void LetClick()
    {
        _clickable = true;
        if (clickPrompt == null) return;

        clickPrompt.DOKill();
        clickPrompt.DOFade(1f, 0.3f).SetLink(gameObject).OnComplete(() =>
            clickPrompt.DOFade(0.35f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject));
    }

    private static void SetY(Transform target, float y)
    {
        var rect = (RectTransform)target;
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
    }

    /// <summary>Too early, a click goes no further: the end-of-match panel would skip its tally on it.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!IsUp || !_clickable) return;
        _clickable = false;

        if (clickPrompt != null) clickPrompt.DOKill();
        Group.blocksRaycasts = false;
        GauntletRun.MarkBattleShown();

        Group.DOKill();
        Group.DOFade(0f, fadeOutDuration).SetLink(gameObject).OnComplete(() =>
        {
            var onResume = _onResume;
            Hide();
            onResume?.Invoke();
        });
    }

    private void OnDestroy()
    {
        transform.DOKill();
        if (_group != null) _group.DOKill();
        if (clickPrompt != null) clickPrompt.DOKill();
    }
}
