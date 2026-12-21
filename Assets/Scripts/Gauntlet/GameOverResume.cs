using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The way out of a won Forged in Battle run: a Proceed of its own, in the end-of-match panel's bottom-right corner where
/// Proceed (<see cref="GameOverVersus"/>) sits through the rest of the run. Proceed leads into the next
/// fight, and a won run has none, so this takes its place and goes to the main menu, ending the run
/// (<see cref="PopupManager.ExitToMenu"/>).
///
/// It waits for the review to be up -- the entrance played, the Victory Achieved panel
/// (<see cref="GauntletVictoryPanel"/>) proceeded past, the bar dropped in and the opening tab slid home -- and
/// then stays on every tab. Hidden by fading (a CanvasGroup), so this component keeps running to bring
/// it back.
/// </summary>
public class GameOverResume : MonoBehaviour
{
    [Tooltip("The button that leaves. On a prompt whose art lives on a parent, the hover zone inside it.")]
    [SerializeField] private Button button;

    [Tooltip("What fades the button in and out. Defaults to this object's own.")]
    [SerializeField] private CanvasGroup group;

    [SerializeField] private float fadeDuration = 0.2f;

    private GameOverPanelIntro _intro;
    private GauntletVictoryPanel _victory;
    private bool _leaving;

    /// <summary>The alpha last asked of the group; -1 before the first refresh, which sets it outright.</summary>
    private float _targetAlpha = -1f;

    private void Awake()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();

        _intro = GetComponentInParent<GameOverPanelIntro>(true);
        _victory = _intro != null ? _intro.GetComponentInChildren<GauntletVictoryPanel>(true) : null;

        if (button != null) button.onClick.AddListener(Leave);
        Refresh();
    }

    // Polled, like Proceed: what it waits on -- the entrance, the victory panel, the bar -- is all elsewhere.
    private void Update() => Refresh();

    private static bool RunWon => GauntletRun.IsActive && GauntletRun.Outcome == GauntletRun.RunOutcome.Won;

    private void Refresh()
    {
        var tabs = GameOverTabs.Resolve();
        bool entered = (_intro == null || !_intro.IsEntering)
                       && (_victory == null || !_victory.IsUp)
                       && (tabs == null || (!tabs.IsBarDropping && !tabs.IsSwitching));

        bool shown = _leaving || (RunWon && entered);

        group.blocksRaycasts = shown;
        group.interactable = shown;
        if (button != null) button.interactable = shown && !_leaving;

        float alpha = shown ? 1f : 0f;
        if (Mathf.Approximately(alpha, _targetAlpha)) return;

        bool first = _targetAlpha < 0f;
        _targetAlpha = alpha;
        group.DOKill();
        if (first || fadeDuration <= 0f || !Application.isPlaying) group.alpha = alpha;
        else group.DOFade(alpha, fadeDuration).SetUpdate(true);
    }

    private void Leave()
    {
        if (_leaving || !RunWon) return;

        _leaving = true;
        Refresh();
        PopupManager.Instance.ExitToMenu();
    }

    private void OnDestroy()
    {
        if (group != null) group.DOKill();
    }
}
