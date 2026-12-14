using UnityEngine;

/// <summary>What a shop item sells. New kinds slot in here, with their stocking in
/// <see cref="GauntletRun.RollShopStock"/> and their effect in <see cref="GauntletRun.BuyShopItem"/>.</summary>
public enum ShopItemKind
{
    /// <summary>A lasting bonus for the hero (<see cref="BonusSO"/>), applied on purchase.</summary>
    Bonus,
    /// <summary>A card added to the deck.</summary>
    Card,
}

/// <summary>
/// One item on the Forged in Battle shop's shelf (<see cref="GauntletShopPanel"/>): what it is, what it
/// costs, and whether it has been bought. The shelf is rolled once per visit and saved as rolled
/// (<see cref="ShopItemSave"/>), so a resume never restocks it.
/// </summary>
public class ShopItem
{
    public ShopItemKind Kind { get; }

    /// <summary>The bonus sold, for a <see cref="ShopItemKind.Bonus"/>; null for a card.</summary>
    public BonusSO Bonus { get; }

    /// <summary>The card sold, for a <see cref="ShopItemKind.Card"/>.</summary>
    public CardSO Card { get; }

    /// <summary>What it costs now: the sale price while <see cref="OnSale"/>.</summary>
    public int Price { get; }

    /// <summary>What it costs off sale; the same as <see cref="Price"/> for an item that isn't on sale.</summary>
    public int FullPrice { get; }

    public bool OnSale => Price < FullPrice;
    public bool Sold { get; internal set; }

    private ShopItem(ShopItemKind kind, BonusSO bonus, CardSO card, int price, int fullPrice)
    {
        Kind = kind;
        Bonus = bonus;
        Card = card;
        Price = price;
        FullPrice = Mathf.Max(price, fullPrice);
    }

    public static ShopItem ForBonus(BonusSO bonus, int price, int fullPrice = 0) =>
        new ShopItem(ShopItemKind.Bonus, bonus, null, price, fullPrice);

    /// <summary>A card at <paramref name="price"/>; a higher <paramref name="fullPrice"/> puts it on sale.</summary>
    public static ShopItem ForCard(CardSO card, int price, int fullPrice = 0) =>
        new ShopItem(ShopItemKind.Card, null, card, price, fullPrice);

    /// <summary>Player-facing name: the bonus's, or the card's.</summary>
    public string Name => Kind == ShopItemKind.Card
        ? (Card != null ? Card.cardName : string.Empty)
        : GauntletRun.BonusName(Bonus);

    /// <summary>What it does: the bonus's description; a card speaks for itself.</summary>
    public string Description => Kind == ShopItemKind.Card
        ? string.Empty
        : GauntletRun.BonusDescription(Bonus);
}
