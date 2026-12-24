using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One passive in the passive picker: its icon, a frame while picked, and a lock while it is the
/// selected hero's own (always on, not a choice). Hovering shows name and description in the tooltip.
/// </summary>
public class PassiveChipButton : MonoBehaviour, IPointerClickHandler
{
    [Tooltip("Frame, icon and forged outline, shared with the board's passive indicator.")]
    [SerializeField] private PassiveChipVisual visual;
    [SerializeField] private GameObject selectedFrame;
    [SerializeField] private GameObject lockedOverlay;
    [SerializeField] private UITooltipTrigger tooltip;

    [Tooltip("The plate an empty slot wears. On the hero panel the empty slots are authored with this " +
             "on, over the chip's own frame; PlayUnlock slides it down to reveal the perk underneath.")]
    [SerializeField] private RectTransform lockedFrame;

    [Tooltip("Icon tint while the passive is not picked.")]
    [SerializeField] private Color unselectedTint = new Color(1f, 1f, 1f, 0.45f);

    // Same lazy Resources load CardView and HeroPassiveIndicator use, so the picker's tooltip is
    // highlighted from the one config the match uses and the two can never drift apart. Null-safe:
    // a missing asset renders plain text.
    private static CardTextHighlightConfig highlightConfig;
    private static CardTextHighlightConfig HighlightConfig =>
        highlightConfig != null ? highlightConfig : (highlightConfig = Resources.Load<CardTextHighlightConfig>("CardTextHighlightConfig"));

    /// <summary>
    /// The plate, falling back to a child named "LockedFrame" when the reference was never assigned.
    /// An unwired chip would otherwise make the unlock a silent no-op.
    /// </summary>
    private RectTransform Plate
    {
        get
        {
            if (lockedFrame == null) lockedFrame = transform.Find("LockedFrame") as RectTransform;
            return lockedFrame;
        }
    }

    /// <summary>The chip's frame rect, for lining it up with the board's indicator.</summary>
    public RectTransform Frame => visual != null ? visual.Frame : (RectTransform)transform;

    public HeroPassiveSO Passive { get; private set; }
    public bool IsLocked { get; private set; }
    public bool IsSelected { get; private set; }

    public Action<PassiveChipButton> OnClicked;

    public void SetPassive(HeroPassiveSO passive)
    {
        Passive = passive;

        ShowVisual(passive);
        if (Plate != null) Plate.gameObject.SetActive(false);
        if (tooltip != null) tooltip.Message = TooltipFor(passive);

        SetState(locked: false, selected: false);
    }

    /// <summary>
    /// Shows a passive for display only (icon at full colour and its tooltip), with no picked or locked
    /// state. Null clears the icon and the tooltip.
    /// </summary>
    public void ShowPassive(HeroPassiveSO passive)
    {
        Passive = passive;

        ShowVisual(passive);
        if (visual != null) visual.SetIconTint(Color.white);
        if (tooltip != null)
        {
            tooltip.Message = passive != null ? TooltipFor(passive) : null;
            tooltip.enabled = passive != null;
        }
        if (lockedOverlay != null) lockedOverlay.SetActive(false);
    }

    private void ShowVisual(HeroPassiveSO passive)
    {
        if (visual == null) return;

        bool forged = passive != null && passive.isForged;
        visual.SetIcon(passive != null ? passive.icon : null);
        visual.SetOutline(forged, forged);
    }

    /// <summary>
    /// Shows a hero-panel slot: a slot holding a passive is UNLOCKED -- its icon on, locked
    /// frame off -- and an empty slot is LOCKED -- locked frame on, over the chip's own frame. The hero
    /// panel's slots are authored in one state or the other, so this is what makes a slot match what it
    /// holds whenever the panel is drawn, rather than only after the unlock animation has run on it.
    /// </summary>
    public void ShowSlot(HeroPassiveSO passive)
    {
        bool unlocked = passive != null;

        var plate = Plate;
        if (plate != null)
        {
            plate.DOKill();
            plate.gameObject.SetActive(!unlocked);
        }

        ShowPassive(passive);
    }

    /// <summary>
    /// Points this chip's tooltip at a fixed spot in the scene rather than beside the chip. Set by
    /// the picker when it spawns the chip: the prefab cannot hold the reference itself, because the
    /// spot is a scene object and the chip is a prefab.
    /// </summary>
    public void SetTooltipPoint(Transform point)
    {
        if (tooltip != null) tooltip.Point = point;
    }

    public void SetState(bool locked, bool selected)
    {
        IsLocked = locked;
        IsSelected = selected;

        bool on = locked || selected;
        if (selectedFrame != null) selectedFrame.SetActive(on);
        if (lockedOverlay != null) lockedOverlay.SetActive(locked);
        if (visual != null) visual.SetIconTint(on ? Color.white : unselectedTint);
    }

    /// <summary>
    /// The hover text for one passive, highlighted exactly like the passive tooltip on the hero's
    /// indicator in the match (see HeroPassiveIndicator.OnMouseEnter): the description goes through
    /// CardTextFormatter, so keywords, numbers and _italics_ read the same on both surfaces. The
    /// name stays as a heading because the chip itself carries no label.
    /// </summary>
    private static string TooltipFor(HeroPassiveSO passive) =>
        PassiveTooltip.Format(passive.passiveName, passive.description, HighlightConfig);

    /// <summary>
    /// A locked slot taking its new perk. Just before anything moves, the perk's icon is set
    /// underneath the locked frame, which is raised over it for the duration so it does not show early. Then the locked frame slides down, uncovering the perk,
    /// and scales down to nothing.
    ///
    /// Once it has slid away the locked frame is switched off and put back where it was authored, so
    /// the slot simply reads as filled from then on: <see cref="ShowPassive"/> never touches either
    /// frame, so a later refresh of the hero panel leaves it unlocked.
    ///
    /// Returned rather than left to run, so the caller can keep it; null (with a warning) when the chip
    /// has no locked frame to take off.
    /// </summary>
    public Sequence PlayUnlock(HeroPassiveSO passive, float slideDistance, float slideDuration, float shrinkDuration)
    {
        var plate = Plate;
        if (plate == null)
        {
            Debug.LogWarning($"PassiveChipButton '{name}': nothing to unlock -- no lockedFrame assigned " +
                             "and no child named LockedFrame.", this);
            ShowPassive(passive);
            return null;
        }

        plate.DOKill();
        int order = plate.GetSiblingIndex();
        Vector2 home = plate.anchoredPosition;
        Vector3 size = plate.localScale;

        // Over the icon while it slides: authored, it draws under the icon, which would show the new
        // perk the moment it is set instead of the slide revealing it.
        plate.gameObject.SetActive(true);
        plate.SetAsLastSibling();

        // Just before the slide: what it is going to uncover.
        ShowPassive(passive);

        var seq = DOTween.Sequence();
        // The distance is in the panel's units, and panels size a chip by scaling its root.
        float slide = slideDistance / Mathf.Max(0.01f, transform.localScale.y);
        seq.Append(plate.DOAnchorPosY(home.y - slide, slideDuration).SetEase(Ease.OutQuad));
        seq.Append(plate.DOScale(Vector3.zero, shrinkDuration).SetEase(Ease.InQuad));

        seq.OnComplete(() =>
        {
            if (plate == null) return;
            plate.gameObject.SetActive(false);
            plate.SetSiblingIndex(order);
            plate.anchoredPosition = home;
            plate.localScale = size;
        });
        return seq;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        OnClicked?.Invoke(this);
    }
}
