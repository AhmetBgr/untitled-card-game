using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One game mode in the main menu's Play popup: a card that is clicked to select the mode, outlined while
/// it is the selected one. One prefab (Prefabs/UI/GameModeCard) serves every mode; an instance sets its own
/// title and icon. Selected or under the pointer it grows and comes in front of the others. Starting it is the popup's Play button's job (<see cref="MainMenuManager"/>).
/// </summary>
public class GameModeCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("The card's own button: a click on it selects the mode.")]
    [SerializeField] private Button button;

    [Tooltip("Shown only while this is the selected mode.")]
    [SerializeField] private GameObject outline;

    [Header("Size")]
    [Tooltip("How much bigger than its authored size the card is while it is the selected mode.")]
    [SerializeField] private float selectedScale = 1.3f;
    [Tooltip("How much bigger than its authored size an unselected card gets under the pointer.")]
    [SerializeField] private float hoverScale = 1.15f;
    [SerializeField] private float scaleDuration = 0.15f;

    public Button Button => button;

    // The size the instance is authored at, which it grows from and goes back to.
    private Vector3 _restScale;
    private bool _selected;
    private bool _hovered;

    public event Action<GameModeCard> Clicked;

    private void Awake()
    {
        _restScale = transform.localScale;
        button.onClick.AddListener(() => Clicked?.Invoke(this));
    }

    // Closed under the pointer, no exit comes: the card must not be left grown for the next opening.
    private void OnDisable()
    {
        _hovered = false;
        transform.DOKill();
        transform.localScale = _restScale;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        transform.SetAsLastSibling();
        Resize();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        Resize();
    }

    private void Resize()
    {
        float scale = _selected ? selectedScale : _hovered ? hoverScale : 1f;
        transform.DOKill();
        transform.DOScale(_restScale * scale, scaleDuration).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        if (outline != null) outline.SetActive(selected);
        if (selected) transform.SetAsLastSibling();
        if (isActiveAndEnabled) Resize();
    }
}
