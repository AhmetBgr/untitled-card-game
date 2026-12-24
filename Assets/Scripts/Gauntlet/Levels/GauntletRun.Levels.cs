using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The run's level system (<see cref="LevelProgressionSO"/>): the same <see cref="Xp"/> the milestone
/// track used to read levels the hero up, and every level-up owes a reward picked on the rewards panel --
/// a bonus out of the level pool, or a perk (new, or the upgrade of one the hero has).
///
/// Only one of the two progressions runs at a time (<see cref="GauntletConfigSO.progression"/>): with
/// levels on, the milestone track is never rolled, so all of its code stays in place but has nothing to do.
///
/// A level-up is claimed in order (<see cref="ClaimLevel"/>), which rolls and opens its pick; a bonus whose
/// pick is taken (<see cref="TakeLevelBonus"/>) is then held for the rest of the run like a claimed
/// milestone's or a bought one, and one that owes a pick of its own (Upgraded Cards, Duplicate, New Perk)
/// carries straight on into it.
/// </summary>
public static partial class GauntletRun
{
    /// <summary>One level-up of this run.</summary>
    public class LevelState
    {
        /// <summary>The running XP total it is reached at.</summary>
        public int Xp { get; }

        /// <summary>The level the hero is at once it is reached: 2 for the first level-up.</summary>
        public int Number { get; }

        public LevelRewardKind Reward { get; }

        /// <summary>Its reward was begun: the pick is open (<see cref="ActiveLevel"/>) or taken.</summary>
        public bool Claimed { get; internal set; }

        /// <summary>The bonus picked, for a Bonus Choice level-up; held for good.</summary>
        public BonusSO TakenBonus { get; internal set; }

        /// <summary>The perk picked, for a Perk Choice level-up.</summary>
        public HeroPassiveSO TakenPerk { get; internal set; }

        /// <summary>The options rolled when it was claimed, so a resume offers the same ones.</summary>
        internal List<BonusSO> bonusOptions;
        internal List<HeroPassiveSO> perkOptions;

        public LevelState(int xp, int number, LevelRewardKind reward)
        {
            Xp = xp;
            Number = number;
            Reward = reward;
        }

        public bool Reached => GauntletRun.Xp >= Xp;
    }

    private static readonly List<LevelState> _levels = new List<LevelState>();
    public static IReadOnlyList<LevelState> Levels => _levels;

    /// <summary>The run's XP pays out in levels rather than milestones.</summary>
    public static bool UsesLevels
    {
        get
        {
            var config = Config != null ? Config : GauntletConfigSO.Load();
            return config != null && config.progression == RunProgression.Levels;
        }
    }

    public static LevelProgressionSO LevelProgression => Config != null ? Config.levelProgression : null;

    /// <summary>A Bonus Choice level-up's pick is open: <see cref="CurrentBonusOptions"/>.</summary>
    public static bool PendingLevelBonusPick { get; private set; }

    /// <summary>Index into <see cref="Levels"/> of the level-up whose pick is open, or -1.</summary>
    public static int ActiveLevel { get; private set; } = -1;

    private static List<BonusSO> _bonusOptions;

    /// <summary>The bonuses offered for the level-up pick open now.</summary>
    public static IReadOnlyList<BonusSO> CurrentBonusOptions =>
        (IReadOnlyList<BonusSO>)_bonusOptions ?? System.Array.Empty<BonusSO>();

    /// <summary>
    /// Some pick is open -- cards, a perk, a level-up's bonuses, or a tomb's find. Only one can be on screen at a time,
    /// so nothing that opens a pick of its own may start while this is true.
    /// </summary>
    public static bool PickOpen => PendingPicks > 0 || PendingPerkPick || PendingLevelBonusPick || TombFindPending;

    /// <summary>The level bar is up: a run on levels, with a hero.</summary>
    public static bool LevelsUnlocked => IsActive && UsesLevels && Hero != null;

    /// <summary>A reached level-up is still waiting to be claimed; the next battle can't start until it is.</summary>
    public static bool HasUnclaimedLevelUp => _levels.Exists(l => l.Reached && !l.Claimed);

    /// <summary>The level the hero is at now, from 1.</summary>
    public static int CurrentLevel => LevelAt(Xp);

    /// <summary>The level <paramref name="xp"/> is worth, from 1.</summary>
    public static int LevelAt(int xp)
    {
        int level = 1;
        foreach (var l in _levels)
            if (xp >= l.Xp) level = l.Number;
        return level;
    }

    /// <summary>The highest level there is, from 1: one past the last level-up.</summary>
    public static int MaxLevel => _levels.Count + 1;

    /// <summary>The run's total XP it takes to be at <paramref name="level"/> (0 for level 1).</summary>
    public static int LevelThreshold(int level)
    {
        if (level <= 1 || _levels.Count == 0) return 0;
        return _levels[Mathf.Min(level, MaxLevel) - 2].Xp;
    }

    /// <summary>The hero is past the last level-up.</summary>
    public static bool IsMaxLevel(int xp) => _levels.Count > 0 && xp >= _levels[_levels.Count - 1].Xp;

    /// <summary>
    /// Where <paramref name="xp"/> sits within its level: <paramref name="into"/> XP of the
    /// <paramref name="span"/> the next level-up takes. At max level both are the last level's span.
    /// </summary>
    public static void LevelProgress(int xp, out int level, out int into, out int span)
    {
        level = LevelAt(xp);
        int floor = 0;
        foreach (var l in _levels)
        {
            if (xp < l.Xp)
            {
                into = xp - floor;
                span = Mathf.Max(1, l.Xp - floor);
                return;
            }
            floor = l.Xp;
        }

        // Max level (or no levels at all): the bar reads full.
        int last = _levels.Count > 1 ? _levels[_levels.Count - 1].Xp - _levels[_levels.Count - 2].Xp
                 : _levels.Count == 1 ? _levels[0].Xp : 1;
        into = span = Mathf.Max(1, last);
    }

    private static void ResetLevels()
    {
        _levels.Clear();
        PendingLevelBonusPick = false;
        ActiveLevel = -1;
        _bonusOptions = null;
    }

    /// <summary>Lays the level-ups out from the config. Run once the hero is known, like the milestones.</summary>
    private static void BuildLevels()
    {
        ResetLevels();
        if (!UsesLevels || LevelProgression == null) return;

        var thresholds = LevelProgression.Thresholds();
        int next = 0;
        foreach (var level in LevelProgression.levelUps)
        {
            if (level == null) continue;
            _levels.Add(new LevelState(thresholds[next], next + 2, level.reward));
            next++;
        }
    }

    /// <summary>
    /// The level-up can be claimed right now: reached, not claimed, every level-up before it claimed, and
    /// no other pick open.
    /// </summary>
    public static bool CanClaimLevel(int index)
    {
        if (!IsActive || Outcome != RunOutcome.InProgress || !LevelsUnlocked) return false;
        if (index < 0 || index >= _levels.Count) return false;

        var level = _levels[index];
        if (!level.Reached || level.Claimed || PickOpen) return false;

        for (int i = 0; i < index; i++)
            if (!_levels[i].Claimed) return false;
        return true;
    }

    /// <summary>The first reached level-up not yet claimed, or -1.</summary>
    public static int NextUnclaimedLevel => _levels.FindIndex(l => l.Reached && !l.Claimed);

    /// <summary>
    /// Claims a reached level-up: rolls its options and opens its pick -- <see cref="PendingLevelBonusPick"/>
    /// or <see cref="PendingPerkPick"/>. A level-up with nothing left to offer is settled on the spot with
    /// a line in <see cref="LastRewardMessage"/>.
    /// </summary>
    public static bool ClaimLevel(int index)
    {
        if (!CanClaimLevel(index)) return false;

        var level = _levels[index];
        level.Claimed = true;
        LastRewardMessage = null;
        _pickingBattleCards = false;
        ActiveMilestone = -1;
        ActiveShopPick = -1;

        var progression = LevelProgression;
        switch (level.Reward)
        {
            case LevelRewardKind.BonusChoice:
                if (level.bonusOptions == null)
                {
                    var pool = OfferableBonuses(progression != null ? progression.bonusPool : null);
                    int count = progression != null ? progression.bonusChoiceCount : 3;
                    level.bonusOptions = pool.GetRange(0, Mathf.Min(Mathf.Max(1, count), pool.Count));
                }
                if (level.bonusOptions.Count == 0)
                {
                    LastRewardMessage = "No bonus left to offer";
                    break;
                }
                _bonusOptions = new List<BonusSO>(level.bonusOptions);
                PendingLevelBonusPick = true;
                ActiveLevel = index;
                break;

            case LevelRewardKind.PerkChoice:
                if (level.perkOptions == null)
                    level.perkOptions = TakeRandom(LevelPerkPool(), progression != null ? Mathf.Max(1, progression.perkChoiceCount) : 3,
                        distinct: true);
                if (level.perkOptions.Count == 0)
                {
                    LastRewardMessage = "No perk left to learn";
                    break;
                }
                _perkOptions = new List<HeroPassiveSO>(level.perkOptions);
                PendingPerkPick = true;
                ActiveLevel = index;
                break;
        }

        Persist();
        return true;
    }

    /// <summary>Claims the first level-up owed, if one can be claimed now. For the draft, which takes what is owed in order.</summary>
    public static bool ClaimNextLevel()
    {
        int index = NextUnclaimedLevel;
        return index >= 0 && ClaimLevel(index);
    }

    /// <summary>
    /// Takes one of the bonuses the open level-up offers. It is held for good from here, like a claimed
    /// milestone's; one that applies itself does so now (and says what it did in
    /// <see cref="LastRewardMessage"/>), one that owes a pick opens it.
    /// </summary>
    public static bool TakeLevelBonus(BonusSO bonus)
    {
        if (!IsActive || !PendingLevelBonusPick || bonus == null || _bonusOptions == null || !_bonusOptions.Contains(bonus)) return false;
        if (ActiveLevel < 0 || ActiveLevel >= _levels.Count) return false;

        var level = _levels[ActiveLevel];
        level.TakenBonus = bonus;
        PendingLevelBonusPick = false;
        _bonusOptions = null;
        LastRewardMessage = null;

        if (bonus.OwesPick)
        {
            // The level stays the active one while the bonus's own pick runs, so its row owns that pick.
            if (!OpenBonusPick(bonus)) ActiveLevel = -1;
        }
        else
        {
            LastRewardMessage = ApplyInstantBonus(bonus);
            ActiveLevel = -1;
        }

        Persist();
        return true;
    }

    /// <summary>
    /// Opens the pick a bonus that owes one hands over: card picks (<see cref="PendingPicks"/>) or a perk
    /// pick (<see cref="PendingPerkPick"/>). Shared by the shop's bought bonuses and the level-ups'.
    /// </summary>
    /// <returns>False when the bonus has nothing to offer; <see cref="LastRewardMessage"/> then says so.</returns>
    private static bool OpenBonusPick(BonusSO bonus)
    {
        switch (bonus.effect)
        {
            case BonusEffect.UpgradedCards:
                PickingUpgraded = true;
                PendingPicks = PicksThisStep = Mathf.Max(1, bonus.amount);
                _cardOptions = null; // rolled on first ask, as upgraded cards
                return true;

            case BonusEffect.DuplicateCard:
                var options = RollDuplicateOptions(bonus.amount);
                if (options.Count == 0)
                {
                    LastRewardMessage = bonus.Unavailable;
                    return false;
                }
                PickingDuplicate = true;
                PendingPicks = PicksThisStep = 1;
                _cardOptions = options;
                return true;

            case BonusEffect.NewPerk:
                var perks = TakeRandom(PlayerPerkPool(), Mathf.Max(1, bonus.amount), distinct: true);
                if (perks.Count == 0)
                {
                    LastRewardMessage = bonus.Unavailable;
                    return false;
                }
                _perkOptions = perks;
                PendingPerkPick = true;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// The perks a Perk Choice level-up can offer: every new perk the hero has room for, and -- when the
    /// level progression allows it -- the upgrade of every perk it has that has one.
    /// </summary>
    private static List<HeroPassiveSO> LevelPerkPool()
    {
        var pool = PlayerPerkPool();
        var progression = LevelProgression;
        if (progression == null || progression.offerPerkUpgrades)
            foreach (var owned in PlayerPassives)
                if (owned != null && !owned.isForged && owned.forgedVersion != null && !pool.Contains(owned.forgedVersion))
                    pool.Add(owned.forgedVersion);
        return pool;
    }

    /// <summary>The perk is the upgrade of one the hero already has: taking it swaps that one for it.</summary>
    public static bool IsPerkUpgrade(HeroPassiveSO perk)
    {
        if (perk == null || !IsActive) return false;
        foreach (var owned in PlayerPassives)
            if (owned != null && owned != perk && owned.forgedVersion == perk) return true;
        return false;
    }

    /// <summary>The passive <paramref name="upgrade"/> would replace, or null when it is not an upgrade.</summary>
    public static HeroPassiveSO PerkUpgradedBy(HeroPassiveSO upgrade)
    {
        if (upgrade == null) return null;
        foreach (var owned in PlayerPassives)
            if (owned != null && owned != upgrade && owned.forgedVersion == upgrade) return owned;
        return null;
    }

    /// <summary>Swaps the owned perk <paramref name="upgrade"/> is the upgrade of for it. False when there is none.</summary>
    private static bool ApplyPerkUpgrade(HeroPassiveSO upgrade)
    {
        foreach (var list in new[] { _playerOwnPassives, _playerExtraPassives })
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i] != upgrade && list[i].forgedVersion == upgrade)
                {
                    list[i] = upgrade;
                    return true;
                }
        return false;
    }

    /// <summary>The bonus behind the level-up whose pick is running, for the card picks it hands over.</summary>
    private static BonusSO ActiveLevelBonus =>
        ActiveLevel >= 0 && ActiveLevel < _levels.Count ? _levels[ActiveLevel].TakenBonus : null;

    /// <summary>Every level-up bonus the player holds.</summary>
    private static IEnumerable<BonusSO> LevelBonuses()
    {
        foreach (var level in _levels)
            if (level.Claimed && level.TakenBonus != null) yield return level.TakenBonus;
    }

    /// <summary>The level-up bonuses the player holds, in the order they were taken. Empty outside a run.</summary>
    public static IEnumerable<BonusSO> HeldLevelBonuses => LevelBonuses();

    // ---------------------------------------------------------------- Save

    private static void WriteLevels(GauntletSaveData data)
    {
        data.pendingLevelBonusPick = PendingLevelBonusPick;
        data.hasActiveLevel = ActiveLevel >= 0;
        data.activeLevel = ActiveLevel;
        data.hasBonusOptions = _bonusOptions != null;
        data.bonusOptions = new List<string>();
        if (_bonusOptions != null) foreach (var bonus in _bonusOptions) data.bonusOptions.Add(BonusKey(bonus));

        data.levels = new List<LevelSave>();
        foreach (var level in _levels)
        {
            var save = new LevelSave
            {
                claimed = level.Claimed,
                takenBonus = BonusKey(level.TakenBonus),
                takenPerk = PassiveKey(level.TakenPerk),
                hasBonusOptions = level.bonusOptions != null,
                hasPerkOptions = level.perkOptions != null,
                perkOptions = PassiveKeys(level.perkOptions),
            };
            if (level.bonusOptions != null) foreach (var bonus in level.bonusOptions) save.bonusOptions.Add(BonusKey(bonus));
            data.levels.Add(save);
        }
    }

    /// <summary>
    /// The level-ups are laid out from the config as it is now and the saved state laid over them, so a
    /// config edited since (an XP tweak, one more level) still carries the run on.
    /// </summary>
    private static void ReadLevels(GauntletSaveData data, System.Func<string, BonusSO> bonusOf, System.Func<string, HeroPassiveSO> passiveOf)
    {
        if (Hero == null) return;
        BuildLevels();

        var saved = data.levels;
        if (saved != null)
            for (int i = 0; i < saved.Count && i < _levels.Count; i++)
            {
                var level = _levels[i];
                var save = saved[i];
                level.Claimed = save.claimed;
                level.TakenBonus = string.IsNullOrEmpty(save.takenBonus) ? null : bonusOf(save.takenBonus);
                level.TakenPerk = string.IsNullOrEmpty(save.takenPerk) ? null : passiveOf(save.takenPerk);
                if (save.hasBonusOptions)
                {
                    level.bonusOptions = new List<BonusSO>();
                    foreach (var key in save.bonusOptions) level.bonusOptions.Add(bonusOf(key));
                }
                if (save.hasPerkOptions)
                {
                    level.perkOptions = new List<HeroPassiveSO>();
                    foreach (var key in save.perkOptions) level.perkOptions.Add(passiveOf(key));
                }
            }

        ActiveLevel = data.hasActiveLevel && data.activeLevel >= 0 && data.activeLevel < _levels.Count ? data.activeLevel : -1;
        PendingLevelBonusPick = data.pendingLevelBonusPick && ActiveLevel >= 0 && data.hasBonusOptions;
        if (PendingLevelBonusPick)
        {
            _bonusOptions = new List<BonusSO>();
            foreach (var key in data.bonusOptions) _bonusOptions.Add(bonusOf(key));
        }
    }
}
