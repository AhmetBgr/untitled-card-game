using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the Forged in Battle shop (<see cref="GauntletShopPanel"/>) can stock: its bonuses, each with what
/// it sells for, how often it turns up, from when, and how many times a run can buy it; and the cards it
/// draws from. How many of each are stocked per visit, and what cards cost, stay in
/// <see cref="GauntletConfigSO"/>.
///
/// A bonus is still its own asset (<see cref="BonusSO"/>): what it does and how it reads. This only says
/// how the shop sells it, so the same bonus can sit on a milestone without carrying a price it never uses.
/// Referenced from <see cref="GauntletConfigSO.shopPool"/>.
/// </summary>
[CreateAssetMenu(fileName = "ShopPool", menuName = "Game Modes/Shop Pool")]
public class ShopPoolSO : ScriptableObject
{
    /// <summary>One bonus on offer, and the terms it is sold on.</summary>
    [Serializable]
    public class BonusEntry
    {
        [Tooltip("The bonus sold: any the player can hold (not Upgraded Deck). One that owes a pick (New " +
                 "Perk, Upgraded Cards, Duplicate Card) lands in the rewards list when bought, and its pick " +
                 "opens straight away.")]
        public BonusSO bonus;

        [Tooltip("What it sells for. Always even.")]
        [EvenCoins] public int price = 30;

        [Tooltip("How often it turns up against the others still eligible: one at 20 is twice as likely " +
                 "as one at 10.")]
        [Min(1)] public int weight = 10;

        [Tooltip("Battles that must be won before it can be stocked. 0 = from the shop's first visit.")]
        [Min(0)] public int minWins = 0;

        [Tooltip("How many times one run can buy it. 0 = no limit.")]
        [Min(0)] public int maxPerRun = 0;

        /// <summary>What it sells for. Always even.</summary>
        public int Price => GauntletConfigSO.EvenCoins(price);
    }

    [Header("Bonuses")]
    [Tooltip("Bonuses the shop can stock. How many are stocked per visit is set by the shop panel's bonus " +
             "slots in the prefab; each bonus at most once per visit.")]
    public List<BonusEntry> bonuses = new List<BonusEntry>();

    [Header("Rest")]
    [Tooltip("The Rest bonus, stocked on every visit in its own slot (the shop panel's Rest view) rather " +
             "than rolled into the bonus slots. Its weight is unused. Empty = no Rest slot.")]
    public BonusEntry rest = new BonusEntry();

    [Header("Cards")]
    [Tooltip("Base cards the shop draws from. Empty = every base card in the game.")]
    public CardPoolSO baseCards;

    [Tooltip("Upgraded cards the shop draws from. Empty = every upgraded card in the game.")]
    public CardPoolSO upgradedCards;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (bonuses == null) return;

        var seen = new HashSet<BonusSO>();
        foreach (var entry in bonuses)
        {
            if (entry == null) continue;
            entry.price = GauntletConfigSO.EvenCoins(entry.price);

            var bonus = entry.bonus;
            if (bonus == null) continue;

            if (!bonus.ForPlayer)
                Debug.LogWarning($"[Gauntlet] '{bonus.name}' ({bonus.effect}) in the shop pool is never stocked: " +
                                 "the player can't hold it.", this);
            if (!seen.Add(bonus))
                Debug.LogWarning($"[Gauntlet] '{bonus.name}' is listed twice in the shop pool; only the first " +
                                 "entry is used.", this);
        }

        if (rest != null)
        {
            rest.price = GauntletConfigSO.EvenCoins(rest.price);
            if (rest.bonus != null && rest.bonus.effect != BonusEffect.Rest)
                Debug.LogWarning($"[Gauntlet] '{rest.bonus.name}' in the shop's Rest slot is a {rest.bonus.effect} " +
                                 "bonus, not a Rest one.", this);
        }

        WarnMismatched(baseCards, upgraded: false);
        WarnMismatched(upgradedCards, upgraded: true);
    }

    private void WarnMismatched(CardPoolSO pool, bool upgraded)
    {
        if (pool == null || pool.cards == null) return;
        foreach (var card in pool.cards)
            if (card != null && card.isUpgraded != upgraded)
                Debug.LogWarning($"[Gauntlet] '{card.name}' in the shop's {(upgraded ? "upgraded" : "base")} card " +
                                 $"pool '{pool.name}' is {(card.isUpgraded ? "upgraded" : "a base card")}; it is never stocked.", this);
    }
#endif
}
