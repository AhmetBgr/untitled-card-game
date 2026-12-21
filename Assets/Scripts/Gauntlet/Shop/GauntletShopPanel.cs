using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// The Shop tab of the end-of-match panel (<see cref="GameOverTabs.TabKind.Shop"/>): the run's coins
/// spent on bonuses and cards. Opens once <see cref="GauntletConfigSO.shopUnlockAfterWins"/> battles
/// are won (<see cref="GauntletRun.ShopUnlocked"/>); every win after that restocks it.
///
/// The shelf comes from <see cref="GauntletRun.GetShopItems"/>: bonuses are listed under
/// <see cref="bonusList"/>, cards under <see cref="cardList"/>, each one a clone of its
/// <see cref="ShopItemView"/> template. How many bonuses are stocked is how many bonus items are
/// authored under <see cref="bonusList"/> in the prefab. Buying goes through <see cref="GauntletRun.BuyShopItem"/>, which
/// spends the coins and saves the run.
///
/// The tab is always in the bar. While the shop is still locked the shelves are hidden and the message
/// line says how many victories are left until it opens.
///
/// The panel is authored disabled and filled by its tab on the way up (<see cref="Refresh"/>).
/// </summary>
public class GauntletShopPanel : MonoBehaviour
{
    [Header("Shelf")]
    [FormerlySerializedAs("blessingList")]
    [SerializeField] private RectTransform bonusList;
    [Tooltip("Cloned once per bonus; kept hidden.")]
    [FormerlySerializedAs("blessingTemplate")]
    [SerializeField] private ShopItemView bonusTemplate;

    [SerializeField] private RectTransform cardList;
    [Tooltip("Cloned once per card; kept hidden.")]
    [SerializeField] private ShopItemView cardTemplate;
    [Tooltip("The display-only card a card item shows (CardPreview Variant).")]
    [SerializeField] private GameObject cardPrefab;

    [Header("Rest")]
    [Tooltip("The Rest slot: one fixed item, bound to the shop pool's Rest entry rather than cloned. " +
             "Outside the bonus list, so it never counts as a bonus slot.")]
    [SerializeField] private ShopItemView restView;
    [Tooltip("The Rest slot's whole block: shown only while the shop is open and stocks a Rest.")]
    [SerializeField] private GameObject restRoot;
    [SerializeField] private string fullHealthMessage = "Your hero is already at full health.";

    [Header("Locked")]
    [Tooltip("Hidden while the shop is still locked: the shelves.")]
    [SerializeField] private GameObject[] hiddenWhileLocked;
    [Tooltip("Where the locked notice is written, shown only while locked. Empty uses the message line.")]
    [SerializeField] private TextMeshProUGUI lockedText;
    [Tooltip("What the shop says while locked. {0} is how many more battles must be won.")]
    [SerializeField] private string lockedMessage = "The shop opens after {0} more victories.";
    [Tooltip("The same, when a single victory is left.")]
    [SerializeField] private string lockedMessageOne = "The shop opens after your next victory.";
    [Tooltip("When the run is over, or has no battle left to spend coins on.")]
    [SerializeField] private string closedMessage = "The shop is closed.";

    [Header("Text")]
    [SerializeField] private TextMeshProUGUI messageText;
    [SerializeField] private string welcomeMessage = "Spend your coins wisely.";
    [Tooltip("{0} is what the purchase did.")]
    [SerializeField] private string boughtMessage = "Bought: {0}";
    [SerializeField] private string cantAffordMessage = "Not enough coins.";
    [SerializeField] private string emptyMessage = "Nothing left to buy.";

    private readonly List<ShopItemView> _views = new List<ShopItemView>();
    private IReadOnlyList<ShopItem> _shownStock;
    private ShopItem _restItem;

    private void OnEnable() => GauntletRun.CoinsChanged += OnCoinsChanged;
    private void OnDisable() => GauntletRun.CoinsChanged -= OnCoinsChanged;

    private void OnCoinsChanged(int coins) => RefreshItems();

    /// <summary>Lays the shelf out as the run has it. Rebuilds only when the stock itself changed.</summary>
    public void Refresh()
    {
        if (bonusTemplate != null) bonusTemplate.gameObject.SetActive(false);
        if (cardTemplate != null) cardTemplate.gameObject.SetActive(false);
        HideAuthoredItems(bonusList);
        HideAuthoredItems(cardList);

        // Locked: the tab still opens, but only to say when the shop will.
        bool open = GauntletRun.ShopUnlocked;
        if (hiddenWhileLocked != null)
            foreach (var go in hiddenWhileLocked)
                if (go != null) go.SetActive(open);

        if (lockedText != null) lockedText.gameObject.SetActive(!open);
        if (messageText != null && lockedText != null) messageText.gameObject.SetActive(open);

        if (!open)
        {
            if (restRoot != null) restRoot.SetActive(false);
            int wins = GauntletRun.WinsUntilShop;
            string notice = wins <= 0 ? closedMessage : wins == 1 ? lockedMessageOne : string.Format(lockedMessage, wins);
            if (lockedText != null) lockedText.text = notice;
            else SetMessage(notice);
            return;
        }

        var stock = GauntletRun.GetShopItems(BonusSlotCount());
        if (!ReferenceEquals(stock, _shownStock)) Rebuild(stock);

        if (restRoot != null) restRoot.SetActive(_restItem != null);
        RefreshItems();
        SetMessage(stock.Count > 0 ? welcomeMessage : emptyMessage);
    }

    private void Rebuild(IReadOnlyList<ShopItem> stock)
    {
        foreach (var view in _views)
            if (view != null) Destroy(view.gameObject);
        _views.Clear();
        _shownStock = stock;
        _restItem = null;

        foreach (var item in stock)
        {
            // The Rest item goes to its fixed slot, not into the bonus list.
            if (GauntletRun.IsRestItem(item) && restView != null)
            {
                _restItem = item;
                restView.gameObject.SetActive(true);
                restView.Bind(item, cardPrefab, OnBuy);
                continue;
            }

            bool isCard = item.Kind == ShopItemKind.Card;
            var template = isCard ? cardTemplate : bonusTemplate;
            var parent = isCard ? cardList : bonusList;
            if (template == null || parent == null) continue;

            var view = Instantiate(template, parent);
            view.gameObject.SetActive(true);
            view.Bind(item, cardPrefab, OnBuy);
            _views.Add(view);
        }
    }

    /// <summary>
    /// How many bonuses the shelf stocks: the bonus items authored under <see cref="bonusList"/>
    /// in the prefab, the template included. Spawned ones are not counted. Add or remove slots there.
    /// </summary>
    private int BonusSlotCount()
    {
        if (bonusList == null) return 0;
        int count = 0;
        foreach (Transform child in bonusList)
            if (child.TryGetComponent(out ShopItemView view) && !_views.Contains(view))
                count++;
        return count;
    }

    /// <summary>
    /// Items laid out in a list by hand, to preview the shelf in the editor, are hidden: only the stock
    /// spawned from the templates shows.
    /// </summary>
    private void HideAuthoredItems(RectTransform list)
    {
        if (list == null) return;
        foreach (Transform child in list)
            if (child.TryGetComponent(out ShopItemView view) && !_views.Contains(view))
                child.gameObject.SetActive(false);
    }

    private void RefreshItems()
    {
        foreach (var view in _views)
            if (view != null) view.Refresh();
        if (_restItem != null && restView != null) restView.Refresh();
    }

    private void OnBuy(ShopItemView view)
    {
        var item = view != null ? view.Item : null;
        if (item == null || item.Sold) return;

        if (!GauntletRun.CanAfford(item))
        {
            view.PlayRefused();
            SetMessage(cantAffordMessage);
            return;
        }

        if (GauntletRun.IsRestItem(item) && !GauntletRun.HeroIsHurt)
        {
            view.PlayRefused();
            SetMessage(fullHealthMessage);
            return;
        }

        string did = GauntletRun.BuyShopItem(item);
        if (did == null) return;

        view.PlayBought();
        RefreshItems();
        SetMessage(string.Format(boughtMessage, did));
    }

    private void SetMessage(string message)
    {
        if (messageText != null) messageText.text = message;
    }
}
