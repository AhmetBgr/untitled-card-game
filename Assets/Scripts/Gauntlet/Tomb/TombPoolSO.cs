using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the tomb on a won battle's Result tab (<see cref="GauntletRun.LootTomb"/>) can hold, and at what
/// odds: first whether it is empty, then which kind of find it is (a bonus, a new perk, a perk upgrade, a card), then
/// which one out of that kind's list. Whatever can't do anything for the hero is left out as it is rolled.
/// Referenced from <see cref="GauntletConfigSO.tombPool"/>.
/// </summary>
[CreateAssetMenu(fileName = "TombPool", menuName = "Game Modes/Tomb Pool")]
public class TombPoolSO : ScriptableObject
{
    [Serializable]
    public class BonusEntry
    {
        [Tooltip("The bonus found. Upgraded Cards and Duplicate Card turn up as one random card. Not New Perk, " +
                 "Extra Passive or Forge Perk: perks and upgrades have their own weights below.")]
        public BonusSO bonus;
        [Tooltip("How often it turns up against the other bonuses.")]
        [Min(1)] public int weight = 10;
    }

    [Serializable]
    public class PerkEntry
    {
        [Tooltip("The perk found, in its base (not forged) version.")]
        public HeroPassiveSO perk;
        [Tooltip("How often it turns up against the other perks.")]
        [Min(1)] public int weight = 10;
    }

    [Header("Looting")]
    [Tooltip("Coins it costs to loot the tomb. Always even.")]
    [EvenCoins] public int cost = 20;

    [Tooltip("How many tombs each won battle leaves, opened one after the other at the same price. 0 = no limit.")]
    [Min(0)] public int tombsPerBattle = 3;

    [Tooltip("Chance (percent) that the tomb is empty and the coins are wasted.")]
    [Range(0, 100)] public int emptyChance = 25;

    [Header("Kind of find")]
    [Tooltip("How often a tomb that isn't empty holds a bonus, against the weights below. 0 = never.")]
    [Min(0)] public int bonusWeight = 50;
    [Tooltip("How often it holds a new perk. Left out while the hero has no room for one. 0 = never.")]
    [Min(0)] public int perkWeight = 25;
    [Tooltip("How often it holds the upgrade of a random perk the hero has. Left out while none can be " +
             "upgraded. 0 = never.")]
    [Min(0)] public int upgradeWeight = 25;

    [Tooltip("How often it holds a random card for the deck, out of the shop's cards. 0 = never.")]
    [Min(0)] public int cardWeight = 30;
    [Tooltip("Chance (percent) that a card found is a forged one instead of a normal one.")]
    [Range(0, 100)] public int forgedCardChance = 30;

    [Header("Bonuses")]
    public List<BonusEntry> bonuses = new List<BonusEntry>();

    [Header("Perks")]
    [Tooltip("Perks that can be found. Empty = every perk in the game, all equally likely.")]
    public List<PerkEntry> perks = new List<PerkEntry>();

    /// <summary>What looting costs. Always even.</summary>
    public int Cost => GauntletConfigSO.EvenCoins(cost);

    /// <summary>The bonus can sit in a tomb: the player can hold it, and it isn't one of the perk kinds.</summary>
    public static bool Fits(BonusSO bonus) =>
        bonus != null && bonus.ForPlayer && bonus.effect != BonusEffect.NewPerk
        && bonus.effect != BonusEffect.ExtraPassive && bonus.effect != BonusEffect.ForgePerk;

#if UNITY_EDITOR
    private void OnValidate()
    {
        cost = GauntletConfigSO.EvenCoins(cost);

        if (bonuses != null)
            foreach (var entry in bonuses)
                if (entry?.bonus != null && !Fits(entry.bonus))
                    Debug.LogWarning($"[Gauntlet] '{entry.bonus.name}' ({entry.bonus.effect}) in the tomb pool is never found.", this);
        if (perks != null)
            foreach (var entry in perks)
                if (entry?.perk != null && entry.perk.isForged)
                    Debug.LogWarning($"[Gauntlet] '{entry.perk.name}' in the tomb pool is a forged perk; it is never found. " +
                                     "Add its base version.", this);
    }
#endif
}
