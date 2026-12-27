using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's lasting bonuses as soul gems, which can break: every battle won, each gem held rolls
/// <see cref="GauntletConfigSO.gemBreakChance"/>, and one that breaks is lost along with what it gave.
/// Decided and saved as the battle is won; the end-of-match panel then only plays it out
/// (<see cref="GemBreakStage"/>), so quitting on that screen can't save a gem.
///
/// A gem is known by where it came from ("shop:2", "level:0", "milestone:1"). Broken ones stay in those
/// lists, marked here, because the rewards rows and the save refer to them by index.
/// </summary>
public static partial class GauntletRun
{
    /// <summary>What became of one gem in the battle just won.</summary>
    public readonly struct GemFate
    {
        public readonly BonusSO bonus;
        public readonly bool broken;

        public GemFate(BonusSO bonus, bool broken)
        {
            this.bonus = bonus;
            this.broken = broken;
        }
    }

    private static readonly HashSet<string> _brokenGems = new HashSet<string>();

    /// <summary>
    /// The perk behind each gem that gave one: the perk learned, or for Forge Perk the perk before it was
    /// forged. What breaking the gem takes back.
    /// </summary>
    private static readonly Dictionary<string, HeroPassiveSO> _gemPerks = new Dictionary<string, HeroPassiveSO>();

    private static string MilestoneGem(int index) => "milestone:" + index;
    private static string ShopGem(int index) => "shop:" + index;
    private static string LevelGem(int index) => "level:" + index;

    /// <summary>Every bonus the player has taken this run, with the gem it is, broken or not.</summary>
    private static IEnumerable<(string gem, BonusSO bonus)> TakenGems()
    {
        for (int i = 0; i < _milestones.Count; i++)
            if (_milestones[i].Claimed && _milestones[i].Bonus != null)
                yield return (MilestoneGem(i), _milestones[i].Bonus);
        for (int i = 0; i < _shopBonuses.Count; i++)
            if (_shopBonuses[i] != null)
                yield return (ShopGem(i), _shopBonuses[i]);
        for (int i = 0; i < _levels.Count; i++)
            if (_levels[i].Claimed && _levels[i].TakenBonus != null)
                yield return (LevelGem(i), _levels[i].TakenBonus);
    }

    /// <summary>The ones still whole.</summary>
    private static IEnumerable<(string gem, BonusSO bonus)> HeldGems()
    {
        foreach (var taken in TakenGems())
            if (!_brokenGems.Contains(taken.gem)) yield return taken;
    }

    /// <summary>Every bonus the player has lost this run to its gem breaking.</summary>
    public static IEnumerable<BonusSO> BrokenBonuses()
    {
        foreach (var taken in TakenGems())
            if (_brokenGems.Contains(taken.gem)) yield return taken.bonus;
    }

    /// <summary>Every bonus the player holds: claimed, bought, found or picked, and not broken since.</summary>
    public static IEnumerable<BonusSO> PlayerBonuses()
    {
        foreach (var held in HeldGems()) yield return held.bonus;
    }

    /// <summary>
    /// The gems held through the battle just decided, in the order they are listed, and which of them
    /// broke. A loss breaks none: it shows every gem of the run as it stands, the ones broken in earlier
    /// battles last and marked broken. Empty when there were none, once they
    /// have been shown (<see cref="MarkBattleShown"/>), and after the battle that wins the run.
    /// </summary>
    public static List<GemFate> GemsToShow()
    {
        var fates = new List<GemFate>();
        if (!IsActive || _results == null || _results.gemsShown) return fates;

        if (!_results.won)
        {
            // Only the lasting ones are gems: a card or a Soul Draught was used up as it was taken.
            foreach (var bonus in PlayerBonuses())
                if (bonus.Lasting) fates.Add(new GemFate(bonus, false));
            foreach (var bonus in BrokenBonuses()) fates.Add(new GemFate(bonus, true));
            return fates;
        }
        if (_results.gems == null) return fates;

        foreach (var gem in _results.gems)
        {
            var bonus = Config.FindBonus(gem.bonus);
            if (bonus != null) fates.Add(new GemFate(bonus, gem.broken));
        }
        return fates;
    }

    /// <summary>A battle has just been decided, and its battle over panel has not been proceeded past yet.</summary>
    public static bool HasBattleToShow => IsActive && _results != null && !_results.gemsShown;

    /// <summary>The player has proceeded past the battle over panel: a resume goes straight to the result.</summary>
    public static void MarkBattleShown()
    {
        if (_results == null || _results.gemsShown) return;
        _results.gemsShown = true;
        Persist();
    }

    /// <summary>Chance (percent) that each gem breaks after a win, with what the player's perks take off it.</summary>
    public static int GemBreakChance
    {
        get
        {
            int chance = Config.gemBreakChance;
            foreach (var perk in PlayerPassives)
                if (perk != null) chance -= perk.GemBreakReduction;
            return Mathf.Clamp(chance, 0, 100);
        }
    }

    /// <summary>Rolls every lasting gem, and takes away what the broken ones gave.</summary>
    private static List<GemSave> BreakGems()
    {
        var fates = new List<GemSave>();
        // Read once: a perk that goes with its own gem still wards the ones rolled after it.
        int chance = GemBreakChance;
        foreach (var (gem, bonus) in new List<(string, BonusSO)>(HeldGems()))
        {
            if (!bonus.Lasting || PickOwedBy(gem)) continue;

            bool broken = Rng.Range(0, 100) < chance;
            fates.Add(new GemSave { bonus = BonusKey(bonus), broken = broken });
            if (!broken) continue;

            _brokenGems.Add(gem);
            Revoke(gem, bonus);
        }
        return fates;
    }

    /// <summary>The gem hasn't given its perk yet, so there is nothing to break.</summary>
    private static bool PickOwedBy(string gem)
    {
        if (gem == MilestoneGem(ActiveMilestone) || gem == ShopGem(ActiveShopPick) || gem == LevelGem(ActiveLevel)) return true;
        return _shopPicksOwed.Exists(index => gem == ShopGem(index));
    }

    /// <summary>
    /// Undoes <see cref="ApplyInstantBonus"/> (or the perk pick). Starting Mana, Stronger Minions and
    /// Starting Minion are read off the held bonuses each battle, so they need nothing here.
    /// </summary>
    private static void Revoke(string gem, BonusSO bonus)
    {
        switch (bonus.effect)
        {
            // The hero never dies of it: what it has left is only capped to the lower maximum.
            case BonusEffect.BonusHealth:
                if (_snapshot == null) break;
                _snapshot.maxHealth = Mathf.Max(1, _snapshot.maxHealth - bonus.amount);
                _snapshot.health = Mathf.Clamp(_snapshot.health, 1, _snapshot.maxHealth);
                break;

            case BonusEffect.BonusAttack:
                _rewardAttack = Mathf.Max(0, _rewardAttack - bonus.amount);
                if (_snapshot != null) _snapshot.attack = Mathf.Max(0, _snapshot.attack - bonus.amount);
                break;

            case BonusEffect.BiggerHand:
                _playerExtraStartingCards = Mathf.Max(0, _playerExtraStartingCards - bonus.amount);
                break;

            case BonusEffect.ForgePerk:
                if (_gemPerks.TryGetValue(gem, out var plain))
                    foreach (var list in new[] { _playerOwnPassives, _playerExtraPassives })
                    {
                        int at = list.IndexOf(plain.forgedVersion);
                        if (at >= 0) list[at] = plain;
                    }
                break;

            // Forged since or not, the perk goes.
            case BonusEffect.NewPerk:
            case BonusEffect.ExtraPassive:
                if (_gemPerks.TryGetValue(gem, out var perk))
                {
                    _playerExtraPassives.RemoveAll(p => p == perk || (p != null && p == perk.forgedVersion));
                    // The attack Raging Blood granted was only ever its own to give.
                    if (_snapshot != null && GrantsLostHealthAttack(perk))
                    {
                        _snapshot.attack = Mathf.Max(0, _snapshot.attack - _snapshot.appliedAttackBonus);
                        _snapshot.appliedAttackBonus = 0;
                    }
                }
                break;
        }
        _gemPerks.Remove(gem);
    }

    private static bool GrantsLostHealthAttack(HeroPassiveSO perk)
    {
        if (!(perk is TriggeredHeroPassiveSO triggered) || triggered.actions == null) return false;
        for (int i = 0; i < triggered.actions.GetPersistentEventCount(); i++)
            if (triggered.actions.GetPersistentMethodName(i) == nameof(ActionHolder.ScaleAttackWithHealthLost)) return true;
        return false;
    }

    /// <summary>The perk pick open now belongs to a gem: remembers what it gave.</summary>
    private static void RecordPickedPerk(HeroPassiveSO perk)
    {
        if (ActiveMilestone >= 0) _gemPerks[MilestoneGem(ActiveMilestone)] = perk;
        else if (ActiveShopPick >= 0) _gemPerks[ShopGem(ActiveShopPick)] = perk;
        else if (ActiveLevelBonus != null) _gemPerks[LevelGem(ActiveLevel)] = perk;
    }

    private static void ResetGems()
    {
        _brokenGems.Clear();
        _gemPerks.Clear();
    }

    // ---------------------------------------------------------------- Save

    private static void WriteGems(GauntletSaveData data)
    {
        data.brokenGems.AddRange(_brokenGems);
        foreach (var pair in _gemPerks)
            data.gemPerks.Add(new GemPerkSave { gem = pair.Key, perk = PassiveKey(pair.Value) });
    }

    private static void ReadGems(GauntletSaveData data, System.Func<string, HeroPassiveSO> passiveOf)
    {
        if (data.brokenGems != null) _brokenGems.UnionWith(data.brokenGems);
        if (data.gemPerks != null)
            foreach (var save in data.gemPerks) _gemPerks[save.gem] = passiveOf(save.perk);
    }
}
