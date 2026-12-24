using System.Collections.Generic;
using UnityEngine;

/// <summary>What a looted tomb held.</summary>
public enum TombLoot
{
    /// <summary>Nothing: the coins are gone.</summary>
    Empty,
    /// <summary>A random bonus out of the tomb pool (<see cref="TombPoolSO.bonuses"/>).</summary>
    Bonus,
    /// <summary>A random perk the hero didn't have.</summary>
    Perk,
    /// <summary>One of the hero's perks, at random, swapped for its forged version.</summary>
    PerkUpgrade,
    /// <summary>A random card for the deck, forged or normal.</summary>
    Card,
}

/// <summary>
/// The tomb on the Result tab of a won battle (<see cref="LootTombButton"/>): for
/// <see cref="TombPoolSO.cost"/> coins it gives up one random bonus, perk, perk upgrade or card, or
/// turns out to be empty. What is found is shown on the pick screen, to be taken (<see cref="TakeTombFind"/>)
/// or skipped (<see cref="SkipTombFind"/>); the coins are spent either way.
///
/// Each won battle leaves <see cref="TombPoolSO.tombsPerBattle"/> tombs, looted one after the other; the
/// properties here speak of the last one looted. The find is decided as the coins are paid and kept with the
/// end-of-match screen (<see cref="ResultsSave"/>), so a resume neither refills nor rerolls it.
/// </summary>
public static partial class GauntletRun
{
    private static TombPoolSO TombPool => Config != null ? Config.tombPool : null;

    /// <summary>There is a tomb on the current end-of-match screen, looted or not: a battle won, with another to fight.</summary>
    public static bool HasTomb =>
        IsActive && TombPool != null && Outcome == RunOutcome.InProgress && Results != null && Results.won;

    /// <summary>At least one of the battle's tombs was looted.</summary>
    public static bool TombLooted => HasTomb && _results.tombLooted;

    /// <summary>There is still a tomb to loot after the ones already looted.</summary>
    public static bool TombsLeft
    {
        get
        {
            if (!HasTomb) return false;
            // A save from when a battle left a single tomb has no count.
            int looted = Mathf.Max(_results.tombsLooted, _results.tombLooted ? 1 : 0);
            return TombPool.tombsPerBattle <= 0 || looted < TombPool.tombsPerBattle;
        }
    }

    /// <summary>Something was found and is neither taken nor skipped yet. A pick like any other (<see cref="PickOpen"/>).</summary>
    public static bool TombFindPending => TombLooted && _results.tombPending;

    /// <summary>The find was left behind.</summary>
    public static bool TombSkipped => TombLooted && _results.tombSkipped;

    /// <summary>What the looted tomb held; meaningful only while <see cref="TombLooted"/>.</summary>
    public static TombLoot LastTombLoot =>
        TombLooted && System.Enum.TryParse(_results.tombLoot, out TombLoot loot) ? loot : TombLoot.Empty;

    /// <summary>What taking the find did: the bonus's line ("+3 Max Health") or the perk's name.</summary>
    public static string LastTombSubject => TombLooted ? _results.tombSubject ?? string.Empty : string.Empty;

    /// <summary>The bonus found, or null. One that gives a card comes with the card (<see cref="TombCard"/>).</summary>
    public static BonusSO TombBonus => TombLooted ? Config.FindBonus(_results.tombBonus) : null;

    /// <summary>The perk found -- for an upgrade, the forged version -- or null.</summary>
    public static HeroPassiveSO TombPerk =>
        TombLooted && !string.IsNullOrEmpty(_results.tombPerk) && HeroDatabase.Instance != null
            ? HeroDatabase.Instance.GetPassiveByName(_results.tombPerk)
            : null;

    /// <summary>The card found: a card of its own, or the one a bonus gives. Null for any other find.</summary>
    public static CardSO TombCard
    {
        get
        {
            if (!TombLooted || string.IsNullOrEmpty(_results.tombCard)) return null;
            return CardPool(upgraded: false).Find(c => CardKey(c) == _results.tombCard)
                   ?? CardPool(upgraded: true).Find(c => CardKey(c) == _results.tombCard);
        }
    }

    public static int TombCost => TombPool != null ? TombPool.Cost : 0;

    /// <summary>
    /// The tomb can be looted now. Not while a pick is open: its find is shown on the same screen, and a
    /// perk found here could be one of the options that pick is offering.
    /// </summary>
    public static bool CanLootTomb => TombsLeft && !PickOpen && Coins >= TombCost;

    /// <summary>
    /// Spends the coins and decides what the tomb holds. Anything but an empty one is then pending
    /// (<see cref="TombFindPending"/>) until it is taken or skipped.
    /// </summary>
    public static bool LootTomb()
    {
        if (!CanLootTomb) return false;

        // The last find's traces, so nothing of it shows through this one.
        _results.tombBonus = _results.tombPerk = _results.tombCard = _results.tombSubject = null;
        _results.tombSkipped = false;

        var loot = RollTombLoot(out var bonuses, out var perks);
        switch (loot)
        {
            case TombLoot.Bonus:
                var bonus = TakeWeighted(bonuses, 1, e => e.weight)[0].bonus;
                _results.tombBonus = BonusKey(bonus);
                // Where the player would pick a card, the tomb has already picked one.
                if (bonus.OwesPick) _results.tombCard = CardKey(TakeRandom(TombCardPool(bonus), 1, distinct: true)[0]);
                break;

            case TombLoot.Perk:
                _results.tombPerk = PassiveKey(TakeWeighted(perks, 1, e => e.weight)[0].perk);
                break;

            case TombLoot.PerkUpgrade:
                var owned = PlayerPassives.FindAll(p => p != null && p.forgedVersion != null);
                _results.tombPerk = PassiveKey(owned[Rng.Range(0, owned.Count)].forgedVersion);
                break;

            case TombLoot.Card:
                bool forged = Rng.Range(0, 100) < TombPool.forgedCardChance;
                var cards = ShopCardPool(forged);
                if (cards.Count == 0) cards = ShopCardPool(!forged);
                _results.tombCard = CardKey(cards[Rng.Range(0, cards.Count)]);
                break;
        }

        _results.tombsLooted = Mathf.Max(_results.tombsLooted, _results.tombLooted ? 1 : 0) + 1;
        _results.tombLooted = true;
        _results.tombLoot = loot.ToString();
        _results.tombPending = loot != TombLoot.Empty;
        Coins -= TombCost;
        Persist();
        CoinsChanged?.Invoke(Coins);
        return true;
    }

    /// <summary>Hands the find over. A bonus is held for good, like a bought one (<see cref="ShopBonuses"/>).</summary>
    public static bool TakeTombFind()
    {
        if (!TombFindPending) return false;

        string did = null;
        switch (LastTombLoot)
        {
            case TombLoot.Bonus:
                var bonus = TombBonus;
                var card = TombCard;
                if (card != null)
                {
                    _deck.Add(card);
                    did = $"{card.cardName} {(bonus != null && bonus.effect == BonusEffect.DuplicateCard ? "duplicated" : "added to your deck")}";
                }
                else if (bonus != null)
                {
                    _shopBonuses.Add(bonus);
                    did = ApplyInstantBonus(bonus);
                    if (string.IsNullOrEmpty(did)) did = BonusName(bonus);
                }
                break;

            // Checked again: something bought in the shop since may have given or forged the same perk.
            case TombLoot.Perk:
                var perk = TombPerk;
                if (PlayerPerkPool().Contains(perk)) _playerExtraPassives.Add(perk);
                did = perk != null ? perk.passiveName : null;
                break;

            case TombLoot.PerkUpgrade:
                var upgrade = TombPerk;
                if (upgrade != null) ApplyPerkUpgrade(upgrade);
                did = upgrade != null ? upgrade.passiveName : null;
                break;

            case TombLoot.Card:
                var found = TombCard;
                if (found != null) _deck.Add(found);
                did = found != null ? found.cardName : null;
                break;
        }

        _results.tombSubject = did;
        _results.tombPending = false;
        Persist();
        return true;
    }

    /// <summary>Leaves the find behind. The coins stay spent.</summary>
    public static bool SkipTombFind()
    {
        if (!TombFindPending) return false;

        _results.tombPending = false;
        _results.tombSkipped = true;
        Persist();
        return true;
    }

    /// <summary>The cards a card-giving bonus can turn up: the deck's own to duplicate, or the shop's upgraded ones.</summary>
    private static List<CardSO> TombCardPool(BonusSO bonus) =>
        bonus.effect == BonusEffect.DuplicateCard ? _deck : ShopCardPool(upgraded: true);

    /// <summary>
    /// Empty at the configured chance; otherwise a kind by weight, among those with something to give this
    /// hero. With none of them left it is empty after all.
    /// </summary>
    private static TombLoot RollTombLoot(out List<TombPoolSO.BonusEntry> bonuses, out List<TombPoolSO.PerkEntry> perks)
    {
        var pool = TombPool;
        bonuses = pool.bonuses.FindAll(e => e != null && TombPoolSO.Fits(e.bonus) && CanOfferBonus(e.bonus)
                                            && (!e.bonus.OwesPick || TombCardPool(e.bonus).Count > 0));

        // No perks listed: any perk the hero could learn.
        var learnable = PlayerPerkPool();
        perks = pool.perks.Count > 0
            ? pool.perks.FindAll(e => e != null && learnable.Contains(e.perk))
            : learnable.ConvertAll(p => new TombPoolSO.PerkEntry { perk = p });

        if (Rng.Range(0, 100) < pool.emptyChance) return TombLoot.Empty;

        var kinds = new List<(TombLoot kind, int weight)>();
        if (bonuses.Count > 0) kinds.Add((TombLoot.Bonus, pool.bonusWeight));
        if (perks.Count > 0) kinds.Add((TombLoot.Perk, pool.perkWeight));
        if (PlayerPassives.Exists(p => p != null && p.forgedVersion != null))
            kinds.Add((TombLoot.PerkUpgrade, pool.upgradeWeight));
        if (ShopCardPool(upgraded: false).Count + ShopCardPool(upgraded: true).Count > 0)
            kinds.Add((TombLoot.Card, pool.cardWeight));
        kinds.RemoveAll(k => k.weight <= 0);

        return kinds.Count > 0 ? TakeWeighted(kinds, 1, k => k.weight)[0].kind : TombLoot.Empty;
    }
}
