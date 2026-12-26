using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// "Click anywhere to proceed" on the pick screen while a looted tomb's find is up
/// (<see cref="BattleRewardsPanel.OpenTombFind"/>): a click that nothing else on the screen answers takes the find.
///
/// Sits on the screen's root, so clicks on the hero and the deck beside the find bubble up to it as well;
/// <see cref="content"/> holds the prompt and, behind everything else, the graphic that catches the rest.
/// </summary>
public class TombFindProceed : MonoBehaviour, IPointerClickHandler
{
    [Tooltip("Switched on while a find is up: the full-screen catcher and the prompt.")]
    [SerializeField] private GameObject content;
    [SerializeField] private CanvasGroup prompt;
    [SerializeField] private float fadeDuration = 0.2f;

    private Action _onClick;

    public void Show(Action onClick)
    {
        _onClick = onClick;
        prompt.DOKill();
        prompt.alpha = 0f;
        content.SetActive(true);
        prompt.DOFade(1f, fadeDuration).OnComplete(() =>
            prompt.DOFade(0.35f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
    }

    public void Hide()
    {
        _onClick = null;
        if (!content.activeSelf) return;
        prompt.DOKill();
        prompt.DOFade(0f, fadeDuration).OnComplete(() => content.SetActive(false));
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) _onClick?.Invoke();
    }

    private void OnDestroy()
    {
        if (prompt != null) prompt.DOKill();
    }
}
