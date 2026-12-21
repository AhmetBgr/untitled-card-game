using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Makes a collapsed bonus (<see cref="BonusIcon"/>, Assets/Prefabs/UI/BonusCollapsed) pickable: the
/// option of a level-up's bonus choice (<see cref="PerkSelectionPanel.OpenBonuses"/>). The bonus looks
/// exactly as it does on the hero -- its icon, its name and what it does on the hover tooltip -- and this
/// only adds the hover, the click and the pop in / taken / discarded animations a perk option has.
///
/// Added at runtime onto the spawned icon, so the collapsed prefab stays the one used everywhere else.
/// </summary>
public class BonusChoiceOption : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private const float HoverScale = 1.12f;
    private const float HoverDuration = 0.1f;
    private const float RevealDuration = 0.25f;
    private const float PickPunchScale = 0.18f;
    private const float PickPunchDuration = 0.25f;
    private const float DiscardDuration = 0.25f;
    private const float DiscardScale = 0.85f;

    public BonusSO Bonus { get; private set; }

    /// <summary>Taking this option. Null leaves it inert.</summary>
    public Action<BonusChoiceOption> OnClicked;

    public bool Interactable { get; set; } = true;

    /// <summary>The scale the option sits at, which hover and the animations are relative to.</summary>
    private float _baseScale = 1f;
    private bool _hovered;
    private Sequence _anim;
    private CanvasGroup _group;

    private CanvasGroup Group
    {
        get
        {
            if (_group == null && !TryGetComponent(out _group)) _group = gameObject.AddComponent<CanvasGroup>();
            return _group;
        }
    }

    public void Show(BonusSO bonus, float scale)
    {
        Bonus = bonus;
        _baseScale = scale;
        if (TryGetComponent(out BonusIcon icon)) icon.Show(bonus, 1, SelectionSide.Player);
    }

    public void PlayReveal(float delay)
    {
        KillAnim();
        transform.DOKill();
        Group.alpha = 1f;
        Interactable = true;
        transform.localScale = Vector3.zero;
        transform.DOScale(_baseScale, RevealDuration).SetDelay(delay);
    }

    public void PlayTaken()
    {
        Interactable = false;
        KillAnim();
        transform.DOKill();
        transform.localScale = Vector3.one * _baseScale;
        _anim = DOTween.Sequence();
        _anim.Append(transform.DOPunchScale(Vector3.one * (PickPunchScale * _baseScale), PickPunchDuration, 6, 0.6f));
    }

    public void PlayDiscarded()
    {
        Interactable = false;
        KillAnim();
        transform.DOKill();
        _anim = DOTween.Sequence();
        _anim.Append(transform.DOScale(DiscardScale * _baseScale, DiscardDuration).SetEase(Ease.InQuad));
        _anim.Join(Group.DOFade(0f, DiscardDuration));
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!Interactable || OnClicked == null) return;
        _hovered = true;
        ScaleTo(_baseScale * HoverScale);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!_hovered) return;
        _hovered = false;
        ScaleTo(_baseScale);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (!Interactable || OnClicked == null) return;
        OnClicked(this);
    }

    private void ScaleTo(float scale)
    {
        transform.DOKill();
        transform.DOScale(scale, HoverDuration);
    }

    private void KillAnim()
    {
        if (_anim != null && _anim.IsActive()) _anim.Kill();
        _anim = null;
    }

    void OnDestroy()
    {
        KillAnim();
        transform.DOKill();
    }
}
