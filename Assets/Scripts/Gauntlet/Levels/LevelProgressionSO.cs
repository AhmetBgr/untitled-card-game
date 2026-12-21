using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What a level-up hands the player: a pick of bonuses, or a pick of perks.</summary>
public enum LevelRewardKind
{
    /// <summary>A few random bonuses out of <see cref="LevelProgressionSO.bonusPool"/>; the player keeps one.</summary>
    BonusChoice = 0,

    /// <summary>
    /// A few random perks; the player keeps one. Besides new perks, the options can hold the upgraded
    /// (forged) version of a perk the hero already has: taking it swaps the perk for its upgrade.
    /// </summary>
    PerkChoice = 1,
}

/// <summary>
/// The Forged in Battle level system: the run's XP (the summed scores of the battles won) levels the hero
/// up, and each level-up is a reward the player picks on the end-of-match rewards panel -- a bonus out of
/// this asset's own <see cref="bonusPool"/>, or a perk.
///
/// It replaces the milestone track (<see cref="MilestoneRewardCatalogSO"/>, <see cref="GauntletConfigSO"/>'s
/// Milestones section), which is kept but only used when <see cref="GauntletConfigSO.progression"/> is set
/// back to Milestones. Referenced from <see cref="GauntletConfigSO.levelProgression"/>.
/// </summary>
[CreateAssetMenu(fileName = "LevelProgression", menuName = "Game Modes/Level Progression")]
public class LevelProgressionSO : ScriptableObject
{
    [Serializable]
    public class LevelUp
    {
        [Tooltip("XP needed to get here from the level before (not a running total).")]
        [Min(1)] public int xp = 250;

        [Tooltip("What this level-up offers.")]
        public LevelRewardKind reward = LevelRewardKind.BonusChoice;
    }

    [Header("Levels")]
    [Tooltip("The level-ups, in order. The hero starts at level 1; the first entry takes it to level 2. " +
             "Past the last one the hero is at max level.")]
    public List<LevelUp> levelUps = new List<LevelUp>
    {
        new LevelUp { xp = 200, reward = LevelRewardKind.BonusChoice },
        new LevelUp { xp = 250, reward = LevelRewardKind.PerkChoice },
        new LevelUp { xp = 250, reward = LevelRewardKind.BonusChoice },
        new LevelUp { xp = 300, reward = LevelRewardKind.PerkChoice },
    };

    [Header("Bonus choice")]
    [Tooltip("The bonuses a Bonus Choice level-up offers from. Each pick offers distinct ones; bonuses that " +
             "can't do anything for the hero right now (Rest at full health, Forge Perk with nothing to forge) " +
             "are left out. Any bonus the player can hold (not Upgraded Deck).")]
    public List<BonusSO> bonusPool = new List<BonusSO>();

    [Tooltip("How many bonuses one pick offers.")]
    [Min(1)] public int bonusChoiceCount = 3;

    [Header("Perk choice")]
    [Tooltip("How many perks one pick offers: new perks and upgrades of owned ones, mixed.")]
    [Min(1)] public int perkChoiceCount = 3;

    [Tooltip("Offer the upgraded version of perks the hero already has, alongside new perks.")]
    public bool offerPerkUpgrades = true;

    /// <summary>The running XP total each level-up is reached at, in order.</summary>
    public List<int> Thresholds()
    {
        var thresholds = new List<int>();
        int total = 0;
        if (levelUps != null)
            foreach (var level in levelUps)
            {
                if (level == null) continue;
                total += Mathf.Max(1, level.xp);
                thresholds.Add(total);
            }
        return thresholds;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (bonusPool == null) return;
        foreach (var bonus in bonusPool)
            if (bonus != null && !bonus.ForPlayer)
                Debug.LogWarning($"[Gauntlet] '{bonus.name}' ({bonus.effect}) in the level bonus pool is never offered: the player can't hold it.", this);
    }
#endif
}
