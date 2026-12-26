using UnityEngine;

/// <summary>
/// Makes the player's soul gems less likely to break after a won battle. Does nothing in the battle
/// itself: the run reads <see cref="GemBreakReduction"/> as it rolls the gems (GauntletRun.BreakGems).
/// </summary>
[CreateAssetMenu(fileName = "GemWard", menuName = "Cards/Hero Passive - Gem Ward")]
public class GemWardHeroPassiveSO : HeroPassiveSO
{
    [Tooltip("Percentage points taken off the break chance: 15 turns 50% into 35%.")]
    [Range(0, 100)] [SerializeField] private int breakChanceReduction = 15;

    public override int GemBreakReduction => breakChanceReduction;

    public override bool GauntletPlayerOnly => true;

    // Never fires: nothing happens in battle.
    public override HeroPassiveTrigger Trigger => HeroPassiveTrigger.Continuous;

    public override bool Matches(in HeroPassiveContext ctx) => false;

    public override void Run(in HeroPassiveContext ctx) { }
}
