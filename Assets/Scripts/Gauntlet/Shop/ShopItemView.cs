using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One item on the shop's shelf (<see cref="GauntletShopPanel"/>): what it is, its price, and the button
/// that buys it. The same view shows every <see cref="ShopItemKind"/> -- a bonus fills in its name,
/// description and icon, a card spawns a display-only card under <see cref="cardAnchor"/> -- so a new kind
/// of item only needs a branch in <see cref="Bind"/>. Anything a kind doesn't use is hidden. A collapsed
/// item (icon only) leaves the text fields empty and puts the name and description on <see cref="tooltip"/>.
///
/// A click anywhere on the item buys it, the same as its price button. Hovering a card item shows what it
/// forges into, on the shop's <see cref="DeckCardTooltip"/> (forged only), when there is one above it.
/// </summary>
public class ShopItemView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Button buyButton;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private Image icon;
    [Tooltip("Optional: the soul gem behind a bonus's icon.")]
    [SerializeField] private BonusGem gem;
    [Tooltip("Put the item's own icon (the bonus's) on the Icon image. Off keeps the image as the prefab " +
             "authored it: the Rest item (ShopRestItem) shows its own visual, not the Rest bonus's icon.")]
    [SerializeField] private bool iconFromItem = true;

    [Tooltip("Optional hover tooltip: shows the item's name and description. For the collapsed bonus " +
             "item, which shows only its icon.")]
    [SerializeField] private UITooltipTrigger tooltip;
    [Tooltip("{0} is the name, {1} the description.")]
    [SerializeField] private string tooltipFormat = "<color=#FFD36B>{0}</color>\n{1}";

    [Tooltip("The price, on the buy button.")]
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private string priceFormat = "{0}";
    [SerializeField] private string soldLabel = "Sold";

    [Tooltip("Price colour while the item can be afforded and isn't on sale.")]
    [SerializeField] private Color affordableColor = Color.white;
    [Tooltip("Price colour while the item is on sale and can be afforded.")]
    [SerializeField] private Color saleColor = new Color(0.35f, 0.7f, 1f, 1f);
    [Tooltip("Price colour while the item can't be afforded, on sale or not.")]
    [SerializeField] private Color unaffordableColor = new Color(0.85f, 0.3f, 0.3f, 1f);

    [Tooltip("Where a card item's card is spawned.")]
    [SerializeField] private RectTransform cardAnchor;
    [SerializeField] private float cardScale = 0.8f;

    [Tooltip("Faded down to this once sold.")]
    [Range(0f, 1f)] [SerializeField] private float soldAlpha = 0.4f;

    [Tooltip("Hovering the item swells its visual (Hover Targets) -- for the bonus and Rest items. A card " +
             "item leaves this to its card, which swells on its own. 1 for none.")]
    [SerializeField] private float hoverScale = 1.1f;
    [Tooltip("What swells on hover: the bonus's own art, not its buy button. Each scales about its own " +
             "pivot, so give them a centred one. Empty swells the whole item.")]
    [SerializeField] private RectTransform[] hoverTargets;
    [SerializeField] private float hoverDuration = 0.12f;

    private ShopItem _item;
    private GameObject _card;
    private CanvasGroup _group;
    private bool _initialised;

    public ShopItem Item => _item;

    private void Init()
    {
        if (_initialised) return;
        _initialised = true;

        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
    }

    /// <summary>Shows <paramref name="item"/>; <paramref name="onBuy"/> runs when its button is clicked.</summary>
    public void Bind(ShopItem item, GameObject cardPrefab, Action<ShopItemView> onBuy)
    {
        Init();
        _item = item;

        bool isCard = item.Kind == ShopItemKind.Card;

        if (nameText != null)
        {
            nameText.gameObject.SetActive(!isCard);
            nameText.text = item.Name;
        }
        if (descriptionText != null)
        {
            descriptionText.gameObject.SetActive(!isCard && !string.IsNullOrEmpty(item.Description));
            descriptionText.text = item.Description;
        }

        if (icon != null && iconFromItem)
        {
            var bonus = isCard ? null : item.Bonus;
            var sprite = bonus != null ? bonus.icon : null;
            icon.gameObject.SetActive(sprite != null);
            icon.sprite = sprite;
            icon.color = bonus != null ? bonus.IconTint(Color.white) : Color.white;
        }

        if (gem != null) gem.Show(item.Bonus);

        if (tooltip != null)
        {
            tooltip.enabled = !isCard;
            tooltip.Message = string.IsNullOrEmpty(item.Description)
                ? item.Name
                : string.Format(tooltipFormat, item.Name, item.Description);
        }

        // Whatever sits under the anchor goes: the last bound card, and any card laid there by hand to
        // preview the item in the editor -- otherwise it would show under the spawned one.
        if (cardAnchor != null)
            foreach (Transform child in cardAnchor)
                Destroy(child.gameObject);
        _card = null;
        if (cardAnchor != null) cardAnchor.gameObject.SetActive(isCard);
        if (isCard && cardPrefab != null && cardAnchor != null) _card = SpawnCard(item.Card, cardPrefab);

        if (buyButton != null)
        {
            buyButton.onClick.RemoveAllListeners();
            buyButton.onClick.AddListener(() => onBuy?.Invoke(this));
        }

        Refresh();
    }

    /// <summary>Brings the price and the button up to date with the coins in hand.</summary>
    public void Refresh()
    {
        if (_item == null) return;
        Init();

        bool sold = _item.Sold;

        if (priceText != null)
        {
            priceText.text = sold ? soldLabel : string.Format(priceFormat, _item.Price);
            priceText.color = sold ? affordableColor
                : !GauntletRun.CanAfford(_item) ? unaffordableColor
                : _item.OnSale ? saleColor
                : affordableColor;
        }
        // Left live while unaffordable, so the click can say why (PlayRefused); only a sold item goes dead.
        if (buyButton != null) buyButton.interactable = !sold && GauntletRun.ShopUnlocked;

        _group.alpha = sold ? soldAlpha : 1f;
    }

    /// <summary>
    /// A click on the item itself, anywhere its own buttons don't take it: buys it as the price button
    /// would. A refused buy still answers (PlayRefused), so the button is only skipped once sold.
    /// </summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (_item == null || buyButton == null || !buyButton.IsInteractable()) return;
        buyButton.onClick.Invoke();
    }

    public void OnPointerEnter(PointerEventData eventData) => SetHovered(true);

    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    private void OnDisable()
    {
        if (hoverTargets == null || hoverTargets.Length == 0)
        {
            transform.DOKill();
            transform.localScale = Vector3.one;
            return;
        }

        foreach (var target in hoverTargets)
        {
            if (target == null) continue;
            target.DOKill();
            target.localScale = Vector3.one;
        }
    }

    /// <summary>The item's art swells while hovered (not a card item: its card does that itself).</summary>
    private void SetHovered(bool hovered)
    {
        if (_item == null || _item.Kind == ShopItemKind.Card || Mathf.Approximately(hoverScale, 1f)) return;

        float scale = hovered ? hoverScale : 1f;
        if (hoverTargets == null || hoverTargets.Length == 0)
        {
            transform.DOKill();
            transform.DOScale(scale, hoverDuration).SetEase(Ease.OutQuad);
            return;
        }

        foreach (var target in hoverTargets)
        {
            if (target == null) continue;
            target.DOKill();
            target.DOScale(scale, hoverDuration).SetEase(Ease.OutQuad);
        }
    }

    /// <summary>The bought item's little flourish.</summary>
    public void PlayBought()
    {
        transform.DOKill(complete: true);
        transform.DOPunchScale(Vector3.one * 0.12f, 0.25f, 6, 0.6f);
    }

    /// <summary>A refused click: not enough coins.</summary>
    public void PlayRefused()
    {
        transform.DOKill(complete: true);
        transform.DOShakePosition(0.25f, new Vector3(8f, 0f, 0f), 20, 0f);
    }

    private GameObject SpawnCard(CardSO card, GameObject prefab)
    {
        var go = Instantiate(prefab, cardAnchor, false);
        go.SetActive(true);
        go.transform.localScale = Vector3.one * cardScale;
        if (go.transform is RectTransform rect) rect.anchoredPosition = Vector2.zero;

        var modal = go.GetComponent<CardModal>();
        var view = go.GetComponent<CardView>();
        if (modal != null)
        {
            var owner = GameManager.Instance != null ? GameManager.Instance.player : null;
            modal.UpdateModal(card, owner, true);
            if (view != null)
            {
                view.UpdateView(modal);
                view.SetPlayableOutline(false);
                view.SetHoveredOutline(false);
            }
        }

        // Clicking the card buys it too, the same as its price button.
        var button = go.GetComponent<Button>();
        if (button != null)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => buyButton?.onClick.Invoke());
        }

        var hover = go.GetComponent<CardHoverOutline>();
        if (hover == null) hover = go.AddComponent<CardHoverOutline>();
        hover.ConfigureHoverScale(1.1f, Vector3.one * cardScale);

        // What the card forges into, as a tooltip beside it.
        var forgedTooltip = GetComponentInParent<DeckCardTooltip>(true);
        if (forgedTooltip != null)
        {
            var cardRect = (RectTransform)go.transform;
            hover.HoverChanged += on =>
            {
                if (on) forgedTooltip.Show(card, cardRect);
                else forgedTooltip.Hide();
            };
        }
        return go;
    }

    private void OnDestroy() => transform.DOKill();
}
