using System;
using System.Collections.Generic;

/// <summary>
/// Everything a Forged in Battle run needs to carry on exactly where it was left, as plain JsonUtility
/// data (see <see cref="GauntletSaveStore"/>). Written by <see cref="GauntletRun.ToSave"/> on every change
/// to the run and read back by <see cref="GauntletRun.TryResume"/>.
///
/// Assets are stored under the keys the rest of the save already uses: cards by
/// <see cref="CardSO.cardName"/>, heroes, passives and bonuses (<see cref="BonusSO"/>) by asset name, and
/// enums by name -- never by ordinal, so reordering one cannot silently turn a value into another.
///
/// JsonUtility reads a list that was null as an empty one, so every "rolled yet?" list keeps a has-flag
/// beside it: an empty list of options and options never rolled are not the same thing.
/// </summary>
[Serializable]
public class GauntletSaveData
{
    /// <summary>Bump when the shape changes in a way old saves cannot be read into; they are discarded.</summary>
    public const int CurrentVersion = 2;

    public const string LocationDraft = "Draft";
    public const string LocationBattle = "Battle";
    public const string LocationResults = "Results";

    public int version = CurrentVersion;
    public string runId;
    public long startedUtcTicks;
    public long savedUtcTicks;

    /// <summary>The run's seed, and the live state of its random stream.</summary>
    public uint seed;
    public uint rngState;

    /// <summary>Which screen the run was on: <see cref="LocationDraft"/>, <see cref="LocationBattle"/> or <see cref="LocationResults"/>.</summary>
    public string location = LocationDraft;
    public string outcome;

    // ---------------------------------------------------------------- Draft
    public List<string> heroOptions = new List<string>();
    public bool hasHeroOptions;

    public string hero;
    public List<string> deck = new List<string>();
    public int encounterIndex;

    public int pendingPicks;
    public int picksThisStep;
    public bool pickingUpgraded;
    public bool pickingDuplicate;
    public bool pendingPerkPick;
    public int battleCardsOwed;
    public bool pickingBattleCards;
    public int activeMilestone = -1;

    public List<string> cardOptions = new List<string>();
    public bool hasCardOptions;
    public List<string> perkOptions = new List<string>();
    public bool hasPerkOptions;

    // ---------------------------------------------------------------- Progression
    public int xp;
    public int xpShown;
    public bool milestonesRevealed;
    public string lastRewardMessage;
    public bool scorePending;

    public List<MilestoneSave> milestones = new List<MilestoneSave>();

    // ---------------------------------------------------------------- Levels
    /// <summary>One per level-up, in order. Older saves read empty: every level-up is then unclaimed.</summary>
    public List<LevelSave> levels = new List<LevelSave>();

    /// <summary>A level-up's bonus pick is open, offering <see cref="bonusOptions"/>.</summary>
    public bool pendingLevelBonusPick;

    /// <summary>The level-up whose pick is running: the one at <see cref="activeLevel"/>.</summary>
    public bool hasActiveLevel;
    public int activeLevel;

    public List<string> bonusOptions = new List<string>();
    public bool hasBonusOptions;

    public List<string> playerOwnPassives = new List<string>();
    public List<string> playerExtraPassives = new List<string>();
    public int rewardAttack;
    public int playerExtraStartingCards;

    public bool hasSnapshot;
    public HeroSnapshotSave snapshot = new HeroSnapshotSave();

    // ---------------------------------------------------------------- Coins and shop
    /// <summary>Coins banked. Older saves read 0.</summary>
    public int coins;

    /// <summary>Coins the battle just won still owes, collected on the rewards panel.</summary>
    public int coinsOwed;

    /// <summary>The shop's stock for this visit; empty while the shop is locked.</summary>
    public List<ShopItemSave> shopItems = new List<ShopItemSave>();

    /// <summary>Bonuses bought in the shop, in the order they were bought, by asset name.</summary>
    public List<string> shopBonuses = new List<string>();

    /// <summary>Bought bonuses whose pick is owed and not begun, by index into <see cref="shopBonuses"/>.</summary>
    public List<int> shopPicksOwed = new List<int>();

    /// <summary>A bought bonus's pick is running: the one at <see cref="activeShopPick"/>.</summary>
    public bool hasActiveShopPick;
    public int activeShopPick;

    // ---------------------------------------------------------------- Gems
    /// <summary>Bonuses lost since they were taken, by where they came from ("shop:2"; GauntletRun.Gems).</summary>
    public List<string> brokenGems = new List<string>();

    /// <summary>The perk each perk-giving bonus gave.</summary>
    public List<GemPerkSave> gemPerks = new List<GemPerkSave>();

    // ---------------------------------------------------------------- Enemies
    /// <summary>One per encounter, all rolled when the hero is picked.</summary>
    public List<EnemySave> enemies = new List<EnemySave>();

    // ---------------------------------------------------------------- End of match
    /// <summary>The end-of-match screen the run is on; meaningful only while <see cref="location"/> is Results.</summary>
    public bool hasResults;
    public ResultsSave results = new ResultsSave();

    // ---------------------------------------------------------------- Stats
    /// <summary>Every battle fought this run, in order, with the stats its end-of-match panel showed.</summary>
    public List<BattleRecord> battles = new List<BattleRecord>();

    /// <summary>Times the battle being fought now was walked out of and restarted.</summary>
    public int currentBattleRestarts;
}

[Serializable]
public class MilestoneSave
{
    public int xp;

    /// <summary>The milestone's bonus by asset name; empty for a milestone with nothing on it.</summary>
    public string bonus;
    public bool claimed;
    public List<string> cardOptions = new List<string>();
    public bool hasCardOptions;
    public List<string> perkOptions = new List<string>();
    public bool hasPerkOptions;
}

[Serializable]
public class LevelSave
{
    public bool claimed;

    /// <summary>The bonus a Bonus Choice level-up was taken for, by asset name; empty otherwise.</summary>
    public string takenBonus;

    /// <summary>The perk a Perk Choice level-up was taken for, by asset name; empty otherwise.</summary>
    public string takenPerk;

    public List<string> bonusOptions = new List<string>();
    public bool hasBonusOptions;
    public List<string> perkOptions = new List<string>();
    public bool hasPerkOptions;
}

[Serializable]
public class HeroSnapshotSave
{
    public int health;
    public int maxHealth;
    public int attack;
    public int appliedAttackBonus;
    public List<CounterEntry> counters = new List<CounterEntry>();
}

/// <summary>A dictionary entry, since JsonUtility cannot serialize dictionaries.</summary>
[Serializable]
public class CounterEntry
{
    public string key;
    public int value;
}

[Serializable]
public class EnemySave
{
    public string hero;
    public List<string> deck = new List<string>();
    /// <summary>The bonuses the enemy was rolled, by asset name.</summary>
    public List<string> bonuses = new List<string>();
    public List<string> ownPassives = new List<string>();
    public List<string> extraPassives = new List<string>();

    /// <summary>The battle's weather, by asset name; empty for a clear sky (or a save from before weather).</summary>
    public string weather;

    /// <summary>A copy of the player: the fields above are refilled from the player as it is loaded.</summary>
    public bool mirror;
}

[Serializable]
public class ResultsSave
{
    public bool won;

    /// <summary>The encounter the battle was, so the backdrop fields the enemy that was fought.</summary>
    public int encounterIndex;

    /// <summary>The run's XP before the battle: the track starts there and the milestones above it are this win's.</summary>
    public int baseXp;

    /// <summary>Cards the win owed when it was won; the card row is listed when above zero.</summary>
    public int battleCardsAtWin;

    /// <summary>Coins the win paid when it was won; the coin row is listed when above zero.</summary>
    public int coinsAtWin;

    public MatchStats stats;

    /// <summary>Rows already taken, with what they read once taken.</summary>
    public List<TakenRowSave> takenRows = new List<TakenRowSave>();

    /// <summary>The lasting bonuses held through the battle, and which broke as it was won.</summary>
    public List<GemSave> gems = new List<GemSave>();
    /// <summary>The battle over panel, breaking gems included, has been shown and proceeded past.</summary>
    public bool gemsShown;

    /// <summary>A tomb was looted; the fields below are the last one's find. Older saves read false.</summary>
    public bool tombLooted;
    /// <summary>How many of the battle's tombs were looted. Saves from when there was only one read 0.</summary>
    public int tombsLooted;
    /// <summary>What it held: <see cref="TombLoot"/> by name.</summary>
    public string tombLoot;
    /// <summary>The find, by asset name (a card by its key); a bonus that gives a card fills both.</summary>
    public string tombBonus;
    public string tombPerk;
    public string tombCard;
    /// <summary>Found, and not taken yet.</summary>
    public bool tombPending;
}

[Serializable]
public class GemSave
{
    /// <summary>The bonus, by asset name.</summary>
    public string bonus;
    public bool broken;
}

[Serializable]
public class GemPerkSave
{
    public string gem;
    /// <summary>By asset name.</summary>
    public string perk;
}

[Serializable]
public class TakenRowSave
{
    /// <summary>
    /// Index into the milestones, -1 for the won battle's card row, -2 for its coin row, or -10 minus its
    /// index into <see cref="GauntletSaveData.shopBonuses"/> for a bought bonus's pick.
    /// </summary>
    public int milestone;
    public string label;
}

/// <summary>One item on the shop's shelf.</summary>
[Serializable]
public class ShopItemSave
{
    /// <summary><see cref="ShopItemKind"/> by name.</summary>
    public string kind;
    /// <summary>A bonus's asset name; empty for a card.</summary>
    public string bonus;
    /// <summary>A card's key; empty for a bonus.</summary>
    public string card;
    public int price;
    /// <summary>The price off sale; above <see cref="price"/> only for an item on sale. 0 in older saves.</summary>
    public int fullPrice;
    public bool sold;
}

/// <summary>One fought battle, kept for the run's stats.</summary>
[Serializable]
public class BattleRecord
{
    public int encounterIndex;
    public string enemyHero;
    public List<string> enemyBonuses = new List<string>();
    public bool won;
    public int xpGained;
    public int coinsGained;

    /// <summary>Times this battle was walked out of mid-fight and restarted before it was decided.</summary>
    public int restarts;

    public long endedUtcTicks;
    public MatchStats stats;
}
