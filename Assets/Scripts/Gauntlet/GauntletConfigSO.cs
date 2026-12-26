using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>What the run's XP pays out: levels (the current system) or the older milestone track.</summary>
public enum RunProgression
{
    Levels = 0,
    Milestones = 1,
}

/// <summary>
/// Tuning for the Forged in Battle mode (the draft gauntlet): the player picks a hero and drafts a small
/// deck out of base cards, then fights a fixed sequence of AI opponents. Each win's score is added to the
/// run's XP, which unlocks bonuses along the milestone track. Loaded from <see cref="ResourcePath"/>, like the other Resources-backed configs.
///
/// What the run hands out -- to the player on the milestone track and in the shop, to the enemies as
/// they get tougher -- are bonuses (<see cref="BonusSO"/>): each is its own asset, with its effect, its
/// amount, its wording and its icon. This config only says which bonuses each pool draws from; the shop's,
/// with their prices, are a <see cref="ShopPoolSO"/> of their own.
/// </summary>
[CreateAssetMenu(fileName = "GauntletConfig", menuName = "Game Modes/Gauntlet Config")]
public class GauntletConfigSO : ScriptableObject
{
    public const string ResourcePath = "Gauntlet/GauntletConfig";

    [Serializable]
    public class Encounter
    {
        [Tooltip("Shown on the draft screen before this battle.")]
        public string label = "Battle";

        [Tooltip("Multiplier on the enemy hero's printed health (and max health). 1 = full health.")]
        [Min(0.01f)] public float enemyHealthMultiplier = 1f;

        [Tooltip("Cards in the enemy's randomly generated base-card deck.")]
        [Min(1)] public int enemyDeckSize = 10;

        [Tooltip("Random bonuses (enemy buffs) rolled for this battle, from the enemy bonus pool.")]
        [FormerlySerializedAs("enemyBlessings")]
        [Min(0)] public int enemyBonuses = 0;

        [Tooltip("Fewest coins winning this battle pays, before the score bonus (Coins section). The amount is " +
                 "rolled between this and Max Coins; the player only ever sees the total.")]
        [FormerlySerializedAs("winCoins")]
        [EvenCoins] public int minCoins = 12;

        [Tooltip("Most coins winning this battle pays, before the score bonus.")]
        [EvenCoins] public int maxCoins = 24;
    }

    [Header("Draft")]
    [Tooltip("Heroes offered at the start of a run; the player keeps one.")]
    [Min(1)] public int heroChoiceCount = 3;

    [Tooltip("Cards drafted before the first battle.")]
    [Min(1)] public int initialDeckSize = 5;

    [Tooltip("Highest mana cost offered in the opening draft (before the first battle). Milestone picks " +
             "are not capped. 0 = no cap.")]
    [Min(0)] public int initialDraftMaxCost = 4;

    [Tooltip("Cards offered per pick; the player keeps one.")]
    [Min(1)] public int cardChoiceCount = 3;

    [Tooltip("When on, a card already in the deck can be offered (and picked) again.")]
    public bool allowDuplicates = true;

    [Tooltip("When on, the options of a single pick are all different cards.")]
    public bool distinctOptionsPerPick = true;

    [Header("Progression")]
    [Tooltip("What the run's XP pays out. Levels: the hero levels up and picks a reward on each level-up " +
             "(Level Progression below). Milestones: the older milestone track (the Milestones section), " +
             "kept for reference but not used while Levels is on.")]
    public RunProgression progression = RunProgression.Levels;

    [Tooltip("The level-ups and the level bonus pool. Used while Progression is Levels.")]
    public LevelProgressionSO levelProgression;

    [Header("Milestones (unused while Progression is Levels)")]
    [Tooltip("XP between the regular milestones: the track's nodes sit at this step, twice it, and so on. The " +
             "track unlocks once the first battle is won; every reached milestone must be claimed before the next battle.")]
    [Min(1)] public int milestoneXpStep = 266;

    [Tooltip("Regular nodes on the track, evenly spaced by the step above. Each is rolled a bonus from the random pool.")]
    [Min(1)] public int milestoneCount = 3;

    [Tooltip("Bonuses a regular milestone can roll. A run rolls each at most once while there are enough to go " +
             "around; bonuses that can't apply to the picked hero are left out. Any bonus but Upgraded Deck.")]
    public List<BonusSO> randomBonusPool = new List<BonusSO>();

    [Tooltip("XP of the final milestone, after the regular ones. 0 leaves it out.")]
    [Min(0)] public int finalMilestoneXp = 900;

    [Tooltip("Bonuses the final milestone can roll; bonuses that can't apply to the picked hero (Forge Perk " +
             "with nothing to forge) are left out. Any bonus but Upgraded Deck.")]
    public List<BonusSO> finalBonusPool = new List<BonusSO>();

    [Header("Battle rewards")]
    [Tooltip("Base cards the rewards panel offers after a won battle (one pick of cardChoiceCount each).")]
    [Min(1)] public int battleCardPicks = 2;

    [Header("Coins")]
    [Tooltip("Bonus coins for the battle's score, on top of the encounter's random Min-Max Coins: this many " +
             "for every 100 points. At 4 a score of 250 adds 10. 0 = no bonus.")]
    [Min(0f)] public float coinsPer100Score = 4f;

    [Tooltip("The most the score bonus can add. 0 = no limit.")]
    [Min(0)] public int maxScoreCoins = 0;

    [Tooltip("Coins the run starts with.")]
    [EvenCoins] public int startingCoins = 0;

    [Header("Shop")]
    [Tooltip("Battles that must be won before the shop tab opens. 3 = it opens after the third fight.")]
    [Min(0)] public int shopUnlockAfterWins = 3;

    [Tooltip("Random base cards stocked per visit.")]
    [Min(0)] public int shopCardCount = 3;

    [Tooltip("Random upgraded cards stocked per visit, after the base ones.")]
    [Min(0)] public int shopUpgradedCardCount = 2;

    [Tooltip("How many of the stocked cards are on sale.")]
    [Min(0)] public int shopSaleCount = 1;

    [Tooltip("Fraction knocked off a card on sale. 0.5 = half price.")]
    [Range(0f, 1f)] public float shopSaleDiscount = 0.5f;

    [Tooltip("A card costs this much, plus Card Price Per Mana for each point of its mana cost.")]
    [EvenCoins] public int cardPriceBase = 10;
    [EvenCoins] public int cardPricePerMana = 4;

    [Tooltip("What the shop can stock: its bonuses with their prices, weights and limits, and the card pools " +
             "it draws from. Empty = no bonuses, and cards from the whole game.")]
    public ShopPoolSO shopPool;

    [Header("Loot Tomb")]
    [Tooltip("What the tomb a won battle leaves on the Result tab can hold, at what odds, and what looting " +
             "it costs. Empty = no tomb.")]
    public TombPoolSO tombPool;

    /// <summary>
    /// Every coin amount in the game is even: payouts, prices, the starting purse. Rounds an odd
    /// <paramref name="amount"/> up to the next even number (never below 0).
    /// </summary>
    public static int EvenCoins(int amount) => amount <= 0 ? 0 : amount + (amount & 1);

    /// <summary>What <paramref name="card"/> sells for in the shop. Always even.</summary>
    public int CardPrice(CardSO card) =>
        card == null ? 0 : EvenCoins(cardPriceBase + Mathf.Max(0, card.cost) * cardPricePerMana);

    /// <summary>What an item at <paramref name="price"/> sells for while on sale: the nearest even amount.</summary>
    public int SalePrice(int price) =>
        Mathf.Max(0, Mathf.RoundToInt(price * (1f - shopSaleDiscount) / 2f) * 2);

    /// <summary>Coins the run starts with. Always even.</summary>
    public int StartingCoins => EvenCoins(startingCoins);

#if UNITY_EDITOR
    // Keeps the authored coin values even in the Inspector, so what is typed is what is paid.
    private void OnValidate()
    {
        startingCoins = EvenCoins(startingCoins);
        cardPriceBase = EvenCoins(cardPriceBase);
        cardPricePerMana = EvenCoins(cardPricePerMana);
        if (encounters != null)
            foreach (var e in encounters)
                if (e != null)
                {
                    e.minCoins = EvenCoins(e.minCoins);
                    e.maxCoins = Mathf.Max(e.minCoins, EvenCoins(e.maxCoins));
                }

        WarnMisplaced(randomBonusPool, nameof(randomBonusPool), b => b.ForPlayer, "the player can't hold it");
        WarnMisplaced(finalBonusPool, nameof(finalBonusPool), b => b.ForPlayer, "the player can't hold it");
        WarnMisplaced(enemyBonusPool, nameof(enemyBonusPool), b => b.ForEnemy, "an enemy can't hold it");
    }

    // A bonus in a pool its effect doesn't fit is never rolled from it; say so rather than skip it silently.
    private void WarnMisplaced(List<BonusSO> pool, string poolName, Func<BonusSO, bool> fits, string why)
    {
        if (pool == null) return;
        foreach (var bonus in pool)
            if (bonus != null && !fits(bonus))
                Debug.LogWarning($"[Gauntlet] '{bonus.name}' ({bonus.effect}) in {poolName} is never rolled: {why}.", this);
    }
#endif

    [Header("Between battles")]
    [Tooltip("Chance (percent) that each lasting bonus the player holds breaks as a battle is won, taking what it gave with it.")]
    [Range(0, 100)] public int gemBreakChance = 50;

    [Tooltip("Flat health restored to the player's hero after a won battle. 0 = no healing. Never above max health.")]
    [Min(0)] public int healAfterWin = 0;

    [Tooltip("Health restored after a won battle as a fraction of max health, added on top of the flat heal.")]
    [Range(0f, 1f)] public float healAfterWinPercent = 0f;

    [Tooltip("Carry the hero's attack (buffs included) into the next battle. Off = back to printed attack.")]
    public bool keepHeroAttack = true;

    [Tooltip("Carry passive state (granted bonuses, passive counters) into the next battle.")]
    public bool keepPassiveState = true;

    [Header("Enemies")]
    [Tooltip("Fought in order. Clearing the last one wins the run.")]
    public List<Encounter> encounters = new List<Encounter>
    {
        new Encounter { label = "Battle 1", enemyHealthMultiplier = 0.33f, enemyDeckSize = 10, enemyBonuses = 0, minCoins = 12, maxCoins = 24 },
        new Encounter { label = "Battle 2", enemyHealthMultiplier = 0.5f, enemyDeckSize = 10, enemyBonuses = 1, minCoins = 18, maxCoins = 30 },
        new Encounter { label = "Battle 3", enemyHealthMultiplier = 0.75f, enemyDeckSize = 10, enemyBonuses = 2, minCoins = 22, maxCoins = 34 },
        new Encounter { label = "Final Battle", enemyHealthMultiplier = 1f, enemyDeckSize = 10, enemyBonuses = 3, minCoins = 28, maxCoins = 40 },
    };

    [Tooltip("When on, an enemy never uses the same hero the player picked (if another hero exists).")]
    public bool avoidMirrorHero = true;

    [Tooltip("One battle, picked at random among the first this many, is fought under a clear sky (no " +
             "weather). 0 leaves every battle to the weather pool.")]
    [Min(0)] public int clearWeatherWithinFirst = 3;

    [Tooltip("Chance (percent) that the final battle's enemy is a copy of the player: the same hero, deck, " +
             "perks and bonuses, with the hero's carried health and attack (at full health). Decided when " +
             "the hero is picked; copied from the player as the fight begins. Ignores avoidMirrorHero.")]
    [Range(0, 100)] public int finalMirrorChance = 25;

    [Header("Enemy bonuses")]
    [Tooltip("Bonuses an encounter can roll: any bonus. Each is rolled at most once per battle, except Extra " +
             "Passive, which can stack up to extraPassiveMaxStacks times. Where the player would choose (New " +
             "Perk, Upgraded Cards, Duplicate Card), the enemy is given one at random.")]
    public List<BonusSO> enemyBonusPool = new List<BonusSO>();

    [Tooltip("How many times an Extra Passive bonus can be rolled for one battle.")]
    [Range(1, MatchModifiers.MaxExtraPassives)] public int extraPassiveMaxStacks = 2;

    /// <summary>
    /// The bonus a save stored as <paramref name="assetName"/>: one of the pools' own first, then any
    /// under Resources/<see cref="BonusSO.ResourceFolder"/> (a bonus since taken out of its pool is still
    /// the bonus the run was rolled with). Null if there is none by that name.
    /// </summary>
    public BonusSO FindBonus(string assetName)
    {
        if (string.IsNullOrEmpty(assetName)) return null;

        foreach (var pool in new[] { randomBonusPool, finalBonusPool, enemyBonusPool })
        {
            if (pool == null) continue;
            foreach (var bonus in pool)
                if (bonus != null && bonus.name == assetName) return bonus;
        }
        if (levelProgression != null && levelProgression.bonusPool != null)
            foreach (var bonus in levelProgression.bonusPool)
                if (bonus != null && bonus.name == assetName) return bonus;
        if (shopPool != null && shopPool.bonuses != null)
            foreach (var entry in shopPool.bonuses)
                if (entry?.bonus != null && entry.bonus.name == assetName) return entry.bonus;
        if (tombPool != null && tombPool.bonuses != null)
            foreach (var entry in tombPool.bonuses)
                if (entry?.bonus != null && entry.bonus.name == assetName) return entry.bonus;
        return BonusSO.Find(assetName);
    }

    [Header("Scenes")]
    public string draftSceneName = "Draft";
    public string gameSceneName = "Game";
    public string menuSceneName = "MainMenu";

    private static GauntletConfigSO _cached;

    /// <summary>The config asset, or a default-valued instance if the asset is missing.</summary>
    public static GauntletConfigSO Load()
    {
        if (_cached != null) return _cached;

        _cached = Resources.Load<GauntletConfigSO>(ResourcePath);
        if (_cached == null)
        {
            Debug.LogWarning($"[Gauntlet] No config at Resources/{ResourcePath}; using defaults.");
            _cached = CreateInstance<GauntletConfigSO>();
        }
        return _cached;
    }
}
