using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The panel a won Forged in Battle run puts up before its last end-of-match review: the run is won, said
/// on its own, with nothing else on the panel -- no tab bar, no Result tab. The outcome title plays first
/// (<see cref="GameOverPanelIntro"/>), this comes up once it has risen away, and its Proceed hands the
/// panel over to the tabs, which then come in the way they come in after any battle. The way out of the
/// run from there is the review's own Proceed (<see cref="GameOverResume"/>).
///
/// Authored inactive on the end-of-match panel. Hidden by switching it off, which it can be: nothing on
/// it runs while it is away.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class GauntletVictoryPanel : MonoBehaviour
{
    [Tooltip("Closes the panel and brings the review in.")]
    [SerializeField] private Button resumeButton;

    [SerializeField] private float fadeInDuration = 0.3f;
    [Tooltip("The panel grows to its size from this scale as it fades in.")]
    [SerializeField] private float startScale = 0.85f;
    [SerializeField] private Ease scaleEase = Ease.OutBack;
    [SerializeField] private float fadeOutDuration = 0.2f;

    private CanvasGroup _group;
    private System.Action _onResume;

    /// <summary>True from <see cref="Show"/> until Proceed has handed the panel over (or it is hidden).</summary>
    public bool IsUp { get; private set; }

    private CanvasGroup Group => _group != null ? _group : (_group = GetComponent<CanvasGroup>());

    private void Awake()
    {
        if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
    }

    /// <summary>Puts the panel up; <paramref name="onResume"/> runs once Proceed has taken it away again.</summary>
    public void Show(System.Action onResume)
    {
        _onResume = onResume;
        IsUp = true;

        gameObject.SetActive(true);
        transform.DOKill();
        Group.DOKill();

        Group.alpha = 0f;
        Group.interactable = true;
        Group.blocksRaycasts = true;

        // Copied from Proceed, whose button is authored shut and opened by its own controller: opened here.
        if (resumeButton != null) resumeButton.interactable = true;
        transform.localScale = Vector3.one * startScale;

        Group.DOFade(1f, fadeInDuration).SetLink(gameObject);
        transform.DOScale(1f, fadeInDuration).SetEase(scaleEase).SetLink(gameObject);
    }

    /// <summary>Takes the panel away at once, without handing over: the end-of-match panel closing or re-posing.</summary>
    public void Hide()
    {
        _onResume = null;
        IsUp = false;

        transform.DOKill();
        if (_group != null) _group.DOKill();
        gameObject.SetActive(false);
    }

    private void Resume()
    {
        if (!IsUp || !Group.interactable) return;

        // One click: the panel is on its way out.
        Group.interactable = false;
        Group.blocksRaycasts = false;

        Group.DOKill();
        Group.DOFade(0f, fadeOutDuration).SetLink(gameObject).OnComplete(() =>
        {
            var onResume = _onResume;
            _onResume = null;
            IsUp = false;
            gameObject.SetActive(false);
            onResume?.Invoke();
        });
    }

    private void OnDestroy()
    {
        transform.DOKill();
        if (_group != null) _group.DOKill();
    }
}
