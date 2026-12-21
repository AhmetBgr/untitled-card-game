using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// State of the Forged in Battle run in progress: the hero and deck the player drafted, which battle is
/// next, and the hero's statline carried out of the last won battle. Static so it crosses the scene
/// loads between the Draft and Game scenes, like <see cref="MatchModifiers"/>.
///
/// The run is saved (<see cref="GauntletSaveStore"/>) after every change to it, so quitting at any point
/// -- the draft, mid-battle, the end-of-match rewards -- resumes there (<see cref="TryResume"/>). Every
/// roll comes from the run's own seeded stream (<see cref="RunRandom"/>), every enemy is rolled up front
/// when the hero is picked, and every rolled option is saved as rolled, so a resume never rerolls
/// anything. A battle walked out of restarts against the same enemy, with the same opening shuffle.
///
/// Gameplay asks it three things, all no-ops while no run is active: which hero and deck each side
/// plays with (<see cref="HeroFor"/>, <see cref="DeckFor"/>, read in Agent.ApplySavedSelection), how to
/// adjust the heroes at match setup (<see cref="ApplyEnemySetup"/>, <see cref="RestorePlayerHero"/>),
/// and what to do with the result (<see cref="OnBattleWon"/>, <see cref="OnBattleLost"/>).
///
/// Both sides hold bonuses (<see cref="BonusSO"/>): the player earns them on the milestone track and in
/// the shop, later enemies are rolled with them. GameManager reads them, per side, through the same kind
/// of no-op-outside-a-run hooks: <see cref="OwnPassivesFor"/>, <see cref="ExtraPassivesFor"/>,
/// <see cref="StartingManaFor"/>, <see cref="ExtraStartingCardsFor"/> and <see cref="SummonStartingMinions"/>.
///
/// Each won battle's end-of-match score is added to the run's <see cref="Xp"/>, which reaches the
/// milestones of the progression track (<see cref="Milestones"/>): one every
/// <see cref="GauntletConfigSO.milestoneXpStep"/> XP, then a final one at
/// <see cref="GauntletConfigSO.finalMilestoneXp"/> rolled from its own pool. The track unlocks after the first win; reached
/// milestones are claimed with <see cref="ClaimMilestone"/>, and must all be claimed before the next
/// battle.
///
/// Winning a battle is itself worth new cards (<see cref="PendingBattleReward"/>), picked on the rewards
/// panel over the end-of-match screen rather than on the track.
/// </summary>
public static partial class GauntletRun
{
    public enum RunOutcome { InProgress, Won, Lost }

    /// <summary>The screen the run is on, which is where a resume takes the player back to.</summary>
    public enum RunLocation { Draft, Battle, Results }

    /// <summary>One encounter's enemy, rolled when the hero is picked.</summary>
    private class EnemyRoll
    {
        public HeroSO hero;
        public readonly List<CardSO> deck = new List<CardSO>();
        public readonly List<BonusSO> bonuses = new List<BonusSO>();
        public readonly List<HeroPassiveSO> ownPassives = new List<HeroPassiveSO>();
        public readonly List<HeroPassiveSO> extraPassives = new List<HeroPassiveSO>();
        public CardSO startingMinion;
        public WeatherSO weather;

        /// <summary>
        /// A copy of the player (the final battle, at <see cref="GauntletConfigSO.finalMirrorChance"/>): the
        /// fields above are filled from the player's hero, deck, perks and bonuses each time the enemy is
        /// loaded (<see cref="CopyPlayerInto"/>), so it fights the player as they stand when the fight begins.
        /// </summary>
        public bool mirror;
    }

    /// <summary>One milestone of this run's track, with its bonus already rolled.</summary>
    public class MilestoneState
    {
        public int Xp { get; }

        /// <summary>What the milestone gives, or null: a placeholder, when the pool had nothing left to offer.</summary>
        public BonusSO Bonus { get; }
        public bool Claimed { get; internal set; }

        /// <summary>The first pick of a card reward, rolled once reached so a preview and the claim agree.</summary>
        internal List<CardSO> cardOptions;
        internal List<HeroPassiveSO> perkOptions;

        public MilestoneState(int xp, BonusSO bonus)
        {
            Xp = xp;
            Bonus = bonus;
        }

        public bool Reached => GauntletRun.Xp >= Xp;
    }

    /// <summary>The player hero's statline and passive state at the end of the last won battle.</summary>
    private class HeroSnapshot
    {
        public int health;
        public int maxHealth;
        public int attack;
        public int appliedAttackBonus;
        public readonly Dictionary<string, int> counters = new Dictionary<string, int>();
    }

    public static bool IsActive { get; private set; }
    public static GauntletConfigSO Config { get; private set; }

    /// <summary>
    /// How the cards a won battle pays out read and look. A bonus's own wording and icon are on its
    /// <see cref="BonusSO"/>.
    /// </summary>
    public static MilestoneRewardCatalogSO Catalog => MilestoneRewardCatalogSO.Load();

    public static HeroSO Hero { get; private set; }
    private static readonly List<CardSO> _deck = new List<CardSO>();
    public static IReadOnlyList<CardSO> Deck => _deck;

    /// <summary>Index into Config.encounters of the battle to be fought next.</summary>
    public static int EncounterIndex { get; private set; }

    /// <summary>Card picks still owed before the next battle can start.</summary>
    public static int PendingPicks { get; private set; }

    /// <summary>Picks owed in the current draft step (5 at the start, 2 for a win or a card milestone), for "pick 2 of 5".</summary>
    public static int PicksThisStep { get; private set; }

    /// <summary>The card picks owed come from an Upgraded Cards milestone.</summary>
    public static bool PickingUpgraded { get; private set; }

    /// <summary>The card pick owed comes from a Duplicate milestone: its options are cards of the deck.</summary>
    public static bool PickingDuplicate { get; private set; }

    /// <summary>A New Perk milestone's pick is owed.</summary>
    public static bool PendingPerkPick { get; private set; }

    /// <summary>
    /// Cards the battle just won still owes. They are NOT a live pick session: the reward waits its turn
    /// beside whatever milestones the win reached, and only becomes one once the player asks for it
    /// (<see cref="BeginBattleCardPicks"/>). That is what lets the rewards panel offer every reward at
    /// once and let the player take them in any order -- were the win to seize
    /// <see cref="PendingPicks"/> the moment it was won, no milestone that owes a pick of its own could
    /// be claimed until the cards had been drafted.
    /// </summary>
    public static int BattleCardsOwed { get; private set; }

    /// <summary>The battle just won still owes its cards; see <see cref="BattleCardsOwed"/>.</summary>
    public static bool PendingBattleReward => BattleCardsOwed > 0;

    /// <summary>The pick session running right now is the battle reward's, rather than a milestone's.</summary>
    private static bool _pickingBattleCards;
    public static bool PickingBattleCards => _pickingBattleCards;

    /// <summary>Index of the milestone whose picks are owed, or -1.</summary>
    public static int ActiveMilestone { get; private set; } = -1;

    /// <summary>The options of the pick owed, rolled once so leaving and re-entering the scene can't reroll them.</summary>
    private static List<CardSO> _cardOptions;
    private static List<HeroPassiveSO> _perkOptions;

    public static RunOutcome Outcome { get; private set; }

    /// <summary>The summed end-of-match scores of the battles won so far.</summary>
    public static int Xp { get; private set; }

    /// <summary>The XP the Draft scene's track last showed, so it can animate what was gained since.</summary>
    public static int XpShown
    {
        get => _xpShown;
        set
        {
            if (_xpShown == value) return;
            _xpShown = value;
            Persist();
        }
    }
    private static int _xpShown;

    /// <summary>The track's lock has slid away once already: later visits show it unlocked straight away.</summary>
    public static bool MilestonesRevealed
    {
        get => _milestonesRevealed;
        set
        {
            if (_milestonesRevealed == value) return;
            _milestonesRevealed = value;
            Persist();
        }
    }
    private static bool _milestonesRevealed;

    // ---------------------------------------------------------------- Coins

    /// <summary>Coins banked: spent in the shop, shown on the match HUD.</summary>
    public static int Coins { get; private set; }

    /// <summary>
    /// Coins the battle just won still owes: its kills' mana times
    /// <see cref="GauntletConfigSO.coinsPerKilledMana"/>, plus the encounter's
    /// <see cref="GauntletConfigSO.Encounter.winCoins"/>. Collected on the rewards panel
    /// (<see cref="CollectCoins"/>), or on the way out of the battle if somehow left there.
    /// </summary>
    public static int CoinsOwed { get; private set; }

    /// <summary>Fires whenever <see cref="Coins"/> changes, with the new total.</summary>
    public static event System.Action<int> CoinsChanged;

    // ---------------------------------------------------------------- Shop

    /// <summary>The shop's stock for this visit; null until it is rolled.</summary>
    private static List<ShopItem> _shopItems;

    /// <summary>Bonuses bought in the shop, in buying order, for the hero's list of lasting bonuses.</summary>
    private static readonly List<BonusSO> _shopBonuses = new List<BonusSO>();
    public static IReadOnlyList<BonusSO> ShopBonuses => _shopBonuses;

    /// <summary>
    /// Bought bonuses that owe a pick (<see cref="BonusSO.OwesPick"/>) not yet begun, by index into
    /// <see cref="ShopBonuses"/>, in buying order. Like the won battle's cards, they are not a live pick
    /// session until the player takes them (<see cref="BeginShopPick(int)"/>): the shop sells them while
    /// another pick may well be open.
    /// </summary>
    private static readonly List<int> _shopPicksOwed = new List<int>();
    public static IReadOnlyList<int> ShopPicksOwed => _shopPicksOwed;

    /// <summary>Index into <see cref="ShopBonuses"/> of the bought bonus whose pick is running now, or -1.</summary>
    public static int ActiveShopPick { get; private set; } = -1;

    /// <summary>A bought bonus still owes its pick, begun or not.</summary>
    public static bool HasShopPickOwed => _shopPicksOwed.Count > 0 || ActiveShopPick >= 0;

    /// <summary>Fires after anything is bought, so every view of the run can catch up.</summary>
    public static event System.Action ShopChanged;

    /// <summary>What the last instantly applied bonus did ("+5 Max Health"), or null.</summary>
    public static string LastRewardMessage { get; private set; }

    private static readonly List<MilestoneState> _milestones = new List<MilestoneState>();
    public static IReadOnlyList<MilestoneState> Milestones => _milestones;

    /// <summary>The player hero's own passives, one maybe forged by a milestone, and the perks it drafted.</summary>
    private static readonly List<HeroPassiveSO> _playerOwnPassives = new List<HeroPassiveSO>();
    private static readonly List<HeroPassiveSO> _playerExtraPassives = new List<HeroPassiveSO>();

    /// <summary>Attack from the player's Bonus Attack bonuses, re-added when the hero's attack isn't carried.</summary>
    private static int _rewardAttack;

    /// <summary>Cards the player's Bigger Hand bonuses add to its starting hand.</summary>
    private static int _playerExtraStartingCards;

    /// <summary>The minions the player's Starting Minion bonuses rolled, one per bonus taken, in taking order.</summary>
    private static readonly List<CardSO> _playerStartingMinions = new List<CardSO>();

    /// <summary>
    /// Every bonus the player holds for good: the claimed milestones' and the shop's. Effects that act each
    /// battle (Starting Mana, Stronger Minions) are read from here rather than kept in fields of their own.
    /// </summary>
    private static IEnumerable<BonusSO> PlayerBonuses()
    {
        foreach (var milestone in _milestones)
            if (milestone.Claimed && milestone.Bonus != null) yield return milestone.Bonus;
        foreach (var bonus in _shopBonuses)
            if (bonus != null) yield return bonus;
        foreach (var bonus in LevelBonuses())
            yield return bonus;
    }

    /// <summary>The bonuses a side holds this battle.</summary>
    private static IEnumerable<BonusSO> BonusesOf(SelectionSide side) =>
        side == SelectionSide.Player ? PlayerBonuses() : _enemyBonuses;

    /// <summary>A battle was won and its score hasn't been added to the XP yet.</summary>
    private static bool _scorePending;

    private static HeroSnapshot _snapshot;

    private static HeroSO _enemyHero;
    private static readonly List<CardSO> _enemyDeck = new List<CardSO>();
    private static readonly List<BonusSO> _enemyBonuses = new List<BonusSO>();
    private static readonly List<HeroPassiveSO> _enemyOwnPassives = new List<HeroPassiveSO>();
    private static readonly List<HeroPassiveSO> _enemyExtraPassives = new List<HeroPassiveSO>();
    private static CardSO _enemyStartingMinion;
    private static WeatherSO _enemyWeather;

    /// <summary>The next battle's enemy is a copy of the player (<see cref="EnemyRoll.mirror"/>).</summary>
    private static bool _enemyMirror;

    /// <summary>Stronger Minions, per side (indexed by <see cref="SideIndex"/>): summons still owed the buff this battle.</summary>
    private static readonly int[] _strongerMinionsLeft = new int[2];

    /// <summary>Stronger Minions, per side: the attack and health each of those summons gets.</summary>
    private static readonly int[] _strongerMinionsBonus = new int[2];

    private static int SideIndex(SelectionSide side) => side == SelectionSide.Player ? 0 : 1;

    // ---------------------------------------------------------------- Saved run state

    /// <summary>Every encounter's enemy, rolled when the hero is picked; the fight loads its own from here.</summary>
    private static readonly List<EnemyRoll> _enemies = new List<EnemyRoll>();

    /// <summary>The opening hero pick, rolled once so a resume offers the same heroes.</summary>
    private static List<HeroSO> _heroOptions;

    private static RunRandom _rng;
    private static uint _seed;
    private static string _runId;
    private static long _startedUtcTicks;

    /// <summary>The run's random stream. Only ever null before a run starts (a stray roll still works).</summary>
    private static RunRandom Rng => _rng ?? (_rng = new RunRandom(RunRandom.NewSeed()));

    public static RunLocation Location { get; private set; }

    /// <summary>The end-of-match screen of the battle just decided, while <see cref="Location"/> is Results.</summary>
    private static ResultsSave _results;

    /// <summary>Every battle fought this run, with its stats.</summary>
    private static readonly List<BattleRecord> _battles = new List<BattleRecord>();
    public static IReadOnlyList<BattleRecord> Battles => _battles;

    /// <summary>Times the battle being fought now was walked out of and restarted.</summary>
    private static int _currentBattleRestarts;

    /// <summary>
    /// The Game scene is entered to put a saved end-of-match screen back up rather than to play: no match
    /// is set up (GameManager.Start), and the panel is rebuilt from <see cref="Results"/>.
    /// </summary>
    public static bool RestoreResultsPending { get; private set; }

    /// <summary>The saved end-of-match screen, or null while the run is not on one.</summary>
    public static ResultsSave Results => Location == RunLocation.Results ? _results : null;

    /// <summary>Set while <see cref="FromSave"/> runs, so rebuilding the run doesn't write it back half-built.</summary>
    private static bool _loading;

    /// <summary>
    /// A mana curve for a 15-card upgraded deck. Upgraded cards cost 2 to 7, so
    /// <see cref="DeckSO.ManaCurve"/> (0 to 5) doesn't fit them.
    /// </summary>
    private static readonly (int[] costs, int count)[] UpgradedManaCurve =
    {
        (new[] { 2, 3 }, 4),
        (new[] { 4 }, 4),
        (new[] { 5 }, 4),
        (new[] { 6, 7 }, 3),
    };
    private const int UpgradedManaCurveSize = 15;

    /// <summary>The enemy rolled for the next battle, or null until <see cref="PrepareNextBattle"/> runs.</summary>
    public static HeroSO EnemyHero => _enemyHero;

    /// <summary>The bonuses rolled for the next battle's enemy, in roll order. Empty until it is rolled.</summary>
    public static IReadOnlyList<BonusSO> EnemyBonuses => _enemyBonuses;

    /// <summary>Every passive the next enemy plays with: its own (one maybe forged), then the extras.</summary>
    public static List<HeroPassiveSO> EnemyPassives
    {
        get
        {
            var all = new List<HeroPassiveSO>(_enemyOwnPassives);
            all.AddRange(_enemyExtraPassives);
            return all;
        }
    }

    /// <summary>The minion the next enemy starts with on the board (Starting Minion), or null.</summary>
    public static CardSO EnemyStartingMinion => _enemyStartingMinion;

    /// <summary>
    /// The weather the next battle is fought in, rolled with its enemy (<see cref="WeatherDatabaseSO"/>).
    /// Null outside a run, or for a run saved before weather existed.
    /// </summary>
    public static WeatherSO CurrentWeather => IsActive ? _enemyWeather : null;

    /// <summary>The next battle's enemy is a copy of the player.</summary>
    public static bool IsMirrorBattle => IsActive && _enemyMirror;

    /// <summary>
    /// Enemy hero health after the encounter's multiplier and Bonus Health -- or, for a copy of the
    /// player, the player's carried max health.
    /// </summary>
    public static int EnemyStartingHealth(int printedHealth)
    {
        if (IsMirrorBattle && TryGetCarriedStats(out _, out int mirrorMax, out _)) return mirrorMax;

        var encounter = CurrentEncounter;
        int hp = encounter != null
            ? Mathf.Max(1, Mathf.RoundToInt(printedHealth * encounter.enemyHealthMultiplier))
            : printedHealth;
        return hp + TotalAmount(_enemyBonuses, BonusEffect.BonusHealth);
    }

    /// <summary>Enemy hero attack after its Bonus Attack bonuses -- or, for a copy of the player, theirs.</summary>
    public static int EnemyStartingAttack(int printedAttack)
    {
        if (IsMirrorBattle && TryGetCarriedStats(out _, out _, out int mirrorAttack)) return mirrorAttack;
        return printedAttack + TotalAmount(_enemyBonuses, BonusEffect.BonusAttack);
    }

    /// <summary>The next battle's enemy was rolled a bonus with this effect.</summary>
    public static bool HasEnemyBonus(BonusEffect effect) => EnemyBonus(effect) != null;

    /// <summary>The first bonus with this effect the next battle's enemy was rolled, or null.</summary>
    private static BonusSO EnemyBonus(BonusEffect effect) =>
        _enemyBonuses.Find(b => b != null && b.effect == effect);

    /// <summary>The summed amounts of every bonus with this effect: two Bonus Health bonuses add up.</summary>
    private static int TotalAmount(IEnumerable<BonusSO> bonuses, BonusEffect effect)
    {
        int total = 0;
        foreach (var bonus in bonuses)
            if (bonus != null && bonus.effect == effect) total += bonus.amount;
        return total;
    }

    /// <summary>One encounter's enemy as rolled at the hero pick, for showing any fight of the run.</summary>
    public class EnemyPreview
    {
        public HeroSO Hero { get; internal set; }
        public IReadOnlyList<BonusSO> Bonuses { get; internal set; }
        public List<HeroPassiveSO> Passives { get; internal set; }
        public WeatherSO Weather { get; internal set; }

        /// <summary>A copy of the player (<see cref="GauntletConfigSO.finalMirrorChance"/>).</summary>
        public bool IsMirror { get; internal set; }

        /// <summary>Enemy hero health after this encounter's multiplier and Bonus Health.</summary>
        public int StartingHealth { get; internal set; }

        /// <summary>Enemy hero attack after Bonus Attack.</summary>
        public int StartingAttack { get; internal set; }
    }

    /// <summary>The enemy of encounter <paramref name="encounterIndex"/>, or null before the enemies are rolled.</summary>
    public static EnemyPreview PreviewEnemy(int encounterIndex)
    {
        if (Config == null || encounterIndex < 0 || encounterIndex >= Config.encounters.Count) return null;
        if (encounterIndex >= _enemies.Count || _enemies[encounterIndex]?.hero == null) return null;

        var roll = _enemies[encounterIndex];

        // A copy of the player still to be fought is previewed as the player stands now.
        if (roll.mirror && encounterIndex >= EncounterIndex) CopyPlayerInto(roll);

        var passives = new List<HeroPassiveSO>(roll.ownPassives);
        passives.AddRange(roll.extraPassives);

        int printed = roll.hero.defHealth > 0 ? roll.hero.defHealth : roll.hero.health;
        int hp = Mathf.Max(1, Mathf.RoundToInt(printed * Config.encounters[encounterIndex].enemyHealthMultiplier));
        hp += TotalAmount(roll.bonuses, BonusEffect.BonusHealth);
        int attack = roll.hero.attack + TotalAmount(roll.bonuses, BonusEffect.BonusAttack);

        if (roll.mirror && TryGetCarriedStats(out _, out int mirrorMax, out int mirrorAttack))
        {
            hp = mirrorMax;
            attack = mirrorAttack;
        }

        return new EnemyPreview
        {
            Hero = roll.hero,
            Bonuses = roll.bonuses,
            Passives = passives,
            Weather = roll.weather,
            IsMirror = roll.mirror,
            StartingHealth = hp,
            StartingAttack = attack,
        };
    }

    public static int EncounterCount => Config != null ? Config.encounters.Count : 0;

    public static GauntletConfigSO.Encounter CurrentEncounter =>
        Config != null && EncounterIndex >= 0 && EncounterIndex < Config.encounters.Count
            ? Config.encounters[EncounterIndex]
            : null;

    // Statics survive between play sessions when domain reload is off; start each session clean.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewSession() => Reset();

    private static void Reset()
    {
        IsActive = false;
        Config = null;
        Hero = null;
        _deck.Clear();
        EncounterIndex = 0;
        PendingPicks = 0;
        PicksThisStep = 0;
        PickingUpgraded = false;
        PickingDuplicate = false;
        PendingPerkPick = false;
        BattleCardsOwed = 0;
        _pickingBattleCards = false;
        ActiveMilestone = -1;
        _cardOptions = null;
        _perkOptions = null;
        Outcome = RunOutcome.InProgress;
        Xp = 0;
        _xpShown = 0;
        _milestonesRevealed = false;
        LastRewardMessage = null;
        _milestones.Clear();
        ResetLevels();
        _playerOwnPassives.Clear();
        _playerExtraPassives.Clear();
        _rewardAttack = 0;
        _playerExtraStartingCards = 0;
        _playerStartingMinions.Clear();
        Coins = 0;
        CoinsOwed = 0;
        _shopItems = null;
        _shopBonuses.Clear();
        _shopPicksOwed.Clear();
        ActiveShopPick = -1;
        _scorePending = false;
        _snapshot = null;
        ClearEnemy();

        _enemies.Clear();
        _heroOptions = null;
        _rng = null;
        _seed = 0;
        _runId = null;
        _startedUtcTicks = 0;
        Location = RunLocation.Draft;
        _results = null;
        _battles.Clear();
        _currentBattleRestarts = 0;
        RestoreResultsPending = false;
        _loading = false;
    }

    private static void ClearEnemy()
    {
        _enemyHero = null;
        _enemyDeck.Clear();
        _enemyBonuses.Clear();
        _enemyOwnPassives.Clear();
        _enemyExtraPassives.Clear();
        _enemyStartingMinion = null;
        _enemyWeather = null;
        _enemyMirror = false;
        StopStrongerMinions();
    }

    /// <summary>Starts a fresh run: no hero yet, and the opening draft owed. Replaces any saved run.</summary>
    public static void StartNew()
    {
        Reset();
        IsActive = true;
        Config = GauntletConfigSO.Load();
        PendingPicks = PicksThisStep = Config.initialDeckSize;
        Coins = Config.StartingCoins;

        _seed = RunRandom.NewSeed();
        _rng = new RunRandom(_seed);
        _runId = System.Guid.NewGuid().ToString("N");
        _startedUtcTicks = System.DateTime.UtcNow.Ticks;
        Persist();
    }

    /// <summary>
    /// Finishes with the run for good: what leaving a decided run's result screen for the menu does. The
    /// save goes with it.
    /// </summary>
    public static void End()
    {
        Reset();
        GauntletSaveStore.Delete();
    }

    /// <summary>Gives the run up mid-way (the pause menu's Abandon Run): it is gone, saved copy and all.</summary>
    public static void Abandon() => End();

    /// <summary>
    /// Lets go of the run in memory but keeps it saved, so the Forged in Battle button picks it up again.
    /// What the main menu does on arrival.
    /// </summary>
    public static void Unload() => Reset();

    /// <summary>A run is saved and can be resumed.</summary>
    public static bool HasSavedRun => GauntletSaveStore.Has();

    /// <summary>
    /// Loads the saved run and says which scene carries on from where it was left: the Draft scene, or the
    /// Game scene -- to fight again a battle that was walked out of, or to put the end-of-match screen
    /// back up. A save that can't be read back (a card or hero since renamed, a changed config) is
    /// discarded, and false returned so a fresh run starts instead.
    /// </summary>
    public static bool TryResume(out string sceneName)
    {
        sceneName = null;
        var data = GauntletSaveStore.Load();
        if (data == null) return false;

        Reset();
        if (!FromSave(data))
        {
            End();
            return false;
        }

        switch (Location)
        {
            case RunLocation.Battle:
                // Walked out of mid-fight: the battle starts over, same enemy, same opening shuffle.
                _currentBattleRestarts++;
                Persist();
                sceneName = Config.gameSceneName;
                break;

            case RunLocation.Results:
                RestoreResultsPending = true;
                sceneName = Config.gameSceneName;
                break;

            default:
                // Between battles: the Game scene opens on the run's draft.
                sceneName = Config.gameSceneName;
                break;
        }
        return true;
    }

    /// <summary>The fight is starting: a quit from here on restarts it. Called as the Game scene is loaded.</summary>
    public static void BeginBattle()
    {
        if (!IsActive) return;
        // A copy of the player is copied again now: the deck, perks and bonuses may have changed since
        // the Draft scene previewed it.
        if (EnemyHero == null || _enemyMirror) PrepareNextBattle();
        Location = RunLocation.Battle;
        Persist();
    }

    /// <summary>
    /// The seed the battle being fought shuffles a side's deck with, or null outside a run. Fixed per
    /// battle, so a battle restarted after a quit deals the same opening hands rather than a reroll.
    /// </summary>
    public static int? BattleShuffleSeed(SelectionSide side)
    {
        if (!IsActive || RestoreResultsPending) return null;
        return RunRandom.Derive(_seed, EncounterIndex, (int)side);
    }

    /// <summary>
    /// Seed for the battle's weather rolls (bramble tiles, fog column, meteor spots, wind direction), so a
    /// fight walked out of and restarted is laid out the same. Null outside a run.
    /// </summary>
    public static int? BattleWeatherSeed
    {
        get
        {
            if (!IsActive || RestoreResultsPending) return null;
            return RunRandom.Derive(_seed, EncounterIndex, 0x5745);
        }
    }

    /// <summary>
    /// Remembers that a row of the end-of-match rewards was taken, and what it then read, so a resume
    /// rebuilds the panel as it was left.
    /// </summary>
    public static void RecordTakenRow(int milestone, string label)
    {
        if (!IsActive || _results == null) return;

        var row = _results.takenRows.Find(r => r.milestone == milestone);
        if (row == null) _results.takenRows.Add(row = new TakenRowSave { milestone = milestone });
        row.label = label;
        Persist();
    }

    // ---------------------------------------------------------------- Draft

    public static void SetHero(HeroSO hero)
    {
        if (!IsActive || hero == null) return;
        Hero = hero;

        _playerOwnPassives.Clear();
        _playerExtraPassives.Clear();
        foreach (var passive in hero.passives)
            if (passive != null && !_playerOwnPassives.Contains(passive)) _playerOwnPassives.Add(passive);

        // Rolled now rather than at the start of the run: whether Forge Perk can apply depends on the hero.
        RollMilestones();
        BuildLevels();

        // Every enemy of the run is decided here, up front -- not at the start of the run, because
        // avoiding a mirror match needs the player's hero.
        RollAllEnemies();
        Persist();
    }

    public static void AddDraftedCard(CardSO card)
    {
        if (!IsActive || card == null || PendingPicks <= 0) return;
        _deck.Add(card);
        _cardOptions = null;
        if (PickingDuplicate)
            LastRewardMessage = ActiveBonus != null ? ActiveBonus.Acquired(card.cardName) : null;
        // Drained as they are taken, so walking away part-way through leaves the rest owed.
        if (_pickingBattleCards) BattleCardsOwed = PendingPicks - 1;
        if (--PendingPicks > 0)
        {
            Persist();
            return;
        }

        PickingUpgraded = false;
        PickingDuplicate = false;
        _pickingBattleCards = false;
        ActiveMilestone = -1;
        ActiveShopPick = -1;
        ActiveLevel = -1;
        Persist();
    }

    /// <summary>
    /// Turns the cards the won battle owes into the pick session, so they can be drafted now. Refuses
    /// while another pick is already under way -- only one choice can be on screen at a time -- which is
    /// the only thing that ever holds a reward back.
    /// </summary>
    /// <returns>True when the session is now the battle reward's and its options can be shown.</returns>
    public static bool BeginBattleCardPicks()
    {
        if (!IsActive || !PendingBattleReward || PickOpen) return false;

        PendingPicks = PicksThisStep = BattleCardsOwed;
        PickingUpgraded = false;
        PickingDuplicate = false;
        ActiveMilestone = -1;
        ActiveShopPick = -1;
        ActiveLevel = -1;
        _cardOptions = null;
        _pickingBattleCards = true;
        Persist();
        return true;
    }

    /// <summary>
    /// Heroes offered for the opening pick: distinct, random, never tutorial heroes. Rolled once per run,
    /// so leaving and coming back offers the same heroes.
    /// </summary>
    public static List<HeroSO> RollHeroOptions()
    {
        if (_heroOptions != null) return _heroOptions;

        var pool = new List<HeroSO>(HeroDatabase.Instance.AllHeroes);
        pool.RemoveAll(h => h == null);
        _heroOptions = TakeRandom(pool, Config.heroChoiceCount, distinct: true);
        Persist();
        return _heroOptions;
    }

    /// <summary>The cards offered for the pick owed now. Rolled once per pick.</summary>
    public static List<CardSO> CurrentCardOptions()
    {
        if (_cardOptions == null)
        {
            _cardOptions = PickingDuplicate
                ? RollDuplicateOptions(ActiveBonus != null ? ActiveBonus.amount : 0)
                : RollCardOptions(PickingUpgraded);
            Persist();
        }
        return _cardOptions;
    }

    /// <summary>
    /// Cards offered for one draft pick, from the base cards (or the upgraded ones). The opening draft is
    /// capped at <see cref="GauntletConfigSO.initialDraftMaxCost"/>; milestone picks are not.
    /// </summary>
    private static List<CardSO> RollCardOptions(bool upgraded)
    {
        var pool = upgraded ? UpgradedCardPool() : BaseCardPool();
        if (!Config.allowDuplicates) pool.RemoveAll(c => _deck.Contains(c));

        if (!upgraded && EncounterIndex == 0 && Config.initialDraftMaxCost > 0)
            pool.RemoveAll(c => c.cost > Config.initialDraftMaxCost);

        return TakeRandom(pool, Config.cardChoiceCount, Config.distinctOptionsPerPick);
    }

    /// <summary><paramref name="choices"/> distinct cards of the deck, offered for a Duplicate Card pick.</summary>
    private static List<CardSO> RollDuplicateOptions(int choices)
    {
        var pool = new List<CardSO>();
        foreach (var card in _deck)
            if (card != null && !pool.Contains(card)) pool.Add(card);
        return TakeRandom(pool, Mathf.Max(1, choices), distinct: true);
    }

    // ---------------------------------------------------------------- Milestones

    /// <summary>The track opens once the first battle is won.</summary>
    public static bool MilestonesUnlocked => IsActive && (EncounterIndex > 0 || Outcome == RunOutcome.Won);

    /// <summary>A reached milestone is still waiting to be claimed; the next battle can't start until it is.</summary>
    public static bool HasUnclaimedMilestone => _milestones.Exists(IsClaimable);

    private static bool IsClaimable(MilestoneState m) => m.Reached && !m.Claimed && m.Bonus != null;

    /// <summary>
    /// The bonus whose picks are owed: the milestone's (<see cref="ActiveMilestone"/>) or the bought one's
    /// (<see cref="ActiveShopPick"/>), or null.
    /// </summary>
    private static BonusSO ActiveBonus =>
        ActiveMilestone >= 0 && ActiveMilestone < _milestones.Count ? _milestones[ActiveMilestone].Bonus
        : ActiveShopPick >= 0 && ActiveShopPick < _shopBonuses.Count ? _shopBonuses[ActiveShopPick]
        : ActiveLevelBonus;

    /// <summary>
    /// The milestone can be claimed right now: reached, unclaimed, and -- only if its bonus owes a pick
    /// of its own (<see cref="BonusSO.OwesPick"/>) -- with no other pick already under way: they all run
    /// through the same <see cref="PendingPicks"/> session, and starting a second would throw away the
    /// options of the first. A bonus that applies itself (health, attack, hand size, a forged perk) has
    /// nothing to collide with, so it can be taken the moment it is listed, including while the won
    /// battle's own card picks are still owed.
    /// </summary>
    public static bool CanClaim(int index)
    {
        if (!IsActive || Outcome != RunOutcome.InProgress || !MilestonesUnlocked) return false;
        if (index < 0 || index >= _milestones.Count) return false;

        var milestone = _milestones[index];
        if (!IsClaimable(milestone)) return false;

        return !milestone.Bonus.OwesPick || !PickOpen;
    }

    /// <summary>
    /// Claims a reached milestone. Card and perk rewards owe picks (<see cref="PendingPicks"/>,
    /// <see cref="PendingPerkPick"/>) that the Draft scene then shows; the rest apply on the spot and
    /// leave a <see cref="LastRewardMessage"/>.
    /// </summary>
    public static bool ClaimMilestone(int index)
    {
        if (!CanClaim(index)) return false;

        var milestone = _milestones[index];
        milestone.Claimed = true;
        LastRewardMessage = null;
        _pickingBattleCards = false;

        var bonus = milestone.Bonus;
        switch (bonus.effect)
        {
            case BonusEffect.UpgradedCards:
                PickingUpgraded = true;
                PendingPicks = PicksThisStep = Mathf.Max(1, bonus.amount);
                _cardOptions = MilestoneCardOptions(index);
                ActiveMilestone = index;
                break;

            case BonusEffect.DuplicateCard:
                var options = MilestoneCardOptions(index);
                if (options == null || options.Count == 0)
                {
                    LastRewardMessage = bonus.Unavailable;
                    break;
                }
                PickingDuplicate = true;
                PendingPicks = PicksThisStep = 1;
                _cardOptions = options;
                ActiveMilestone = index;
                break;

            case BonusEffect.NewPerk:
                var perks = MilestonePerkOptions(index);
                if (perks.Count == 0)
                {
                    LastRewardMessage = bonus.Unavailable;
                    break;
                }
                _perkOptions = perks;
                PendingPerkPick = true;
                ActiveMilestone = index;
                break;

            default:
                LastRewardMessage = ApplyInstantBonus(bonus);
                break;
        }
        Persist();
        return true;
    }

    /// <summary>
    /// The player's bonuses that apply on the spot rather than owing a pick: the milestone track's and the
    /// shop's alike. Returns what the bonus did, as it words it (empty if it has no line for that); null
    /// for any other bonus.
    /// </summary>
    private static string ApplyInstantBonus(BonusSO bonus)
    {
        if (bonus == null) return null;

        switch (bonus.effect)
        {
            case BonusEffect.ForgePerk:
                var forged = ForgeRandomPlayerPassive();
                return forged != null ? bonus.Acquired(forged.passiveName) : bonus.Unavailable;

            case BonusEffect.BonusHealth:
                if (_snapshot != null)
                {
                    _snapshot.maxHealth += bonus.amount;
                    _snapshot.health += bonus.amount;
                }
                return bonus.Acquired();

            case BonusEffect.BonusAttack:
                if (_snapshot != null) _snapshot.attack += bonus.amount;
                _rewardAttack += bonus.amount;
                return bonus.Acquired();

            case BonusEffect.BiggerHand:
                _playerExtraStartingCards += bonus.amount;
                return bonus.Acquired();

            case BonusEffect.ExtraPassive:
                var perks = PlayerPerkPool();
                if (perks.Count == 0) return bonus.Unavailable;
                var perk = perks[Rng.Range(0, perks.Count)];
                _playerExtraPassives.Add(perk);
                return bonus.Acquired(perk.passiveName);

            case BonusEffect.StartingMinion:
                var minion = RollStartingMinion(bonus.amount);
                if (minion == null) return bonus.Unavailable;
                _playerStartingMinions.Add(minion);
                return bonus.Acquired(minion.cardName);

            case BonusEffect.Rest:
                if (_snapshot == null) return bonus.Unavailable;
                int before = _snapshot.health;
                _snapshot.health = Mathf.Min(_snapshot.health + bonus.amount, _snapshot.maxHealth);
                return bonus.Acquired((_snapshot.health - before).ToString());

            // Read from the held bonuses each battle (StartingManaFor, ArmStrongerMinions).
            case BonusEffect.StartingMana:
            case BonusEffect.StrongerMinions:
                return bonus.Acquired();

            default:
                return null;
        }
    }

    /// <summary>A random base minion costing <paramref name="cost"/>, or null if there is none.</summary>
    private static CardSO RollStartingMinion(int cost)
    {
        var minions = StartingMinionPool(cost);
        return minions.Count > 0 ? minions[Rng.Range(0, minions.Count)] : null;
    }

    private static List<CardSO> StartingMinionPool(int cost) =>
        BaseCardPool().FindAll(c => c.cost == cost && c.health > 0);

    // ---------------------------------------------------------------- Coins

    /// <summary>Banks the coins the battle just won owes. Idempotent: whoever gets there first collects them.</summary>
    public static int CollectCoins()
    {
        if (!IsActive || CoinsOwed <= 0) return 0;

        int collected = CoinsOwed;
        CoinsOwed = 0;
        Coins += collected;
        Persist();
        CoinsChanged?.Invoke(Coins);
        return collected;
    }

    /// <summary>What a won battle pays: its kills' mana at the configured rate, plus the encounter's win bonus.</summary>
    private static int CoinsForWin(int encounterIndex, MatchStats stats)
    {
        int kills = stats != null ? Mathf.Max(0, stats.enemyManaKilled) * Config.coinsPerKilledMana : 0;
        int win = encounterIndex >= 0 && encounterIndex < Config.encounters.Count
            ? Config.encounters[encounterIndex].winCoins
            : 0;
        return GauntletConfigSO.EvenCoins(kills + win);
    }

    // ---------------------------------------------------------------- Shop

    /// <summary>
    /// The shop tab opens once <see cref="GauntletConfigSO.shopUnlockAfterWins"/> battles are won, for as
    /// long as the run still has a battle to fight.
    /// </summary>
    public static bool ShopUnlocked =>
        IsActive && Config != null && Hero != null && Outcome == RunOutcome.InProgress
        && EncounterIndex >= Config.shopUnlockAfterWins;

    /// <summary>Battles still to win before the shop opens; 0 once it is open (or outside a run).</summary>
    public static int WinsUntilShop =>
        IsActive && Config != null ? Mathf.Max(0, Config.shopUnlockAfterWins - EncounterIndex) : 0;

    /// <summary>
    /// The shop's stock for this visit, rolled the first time it is asked for. Empty while locked.
    /// <paramref name="bonusSlots"/> is how many bonuses the shelf has room for (the shop panel's
    /// authored slots); it only matters when the stock is rolled, a stocked shelf keeps what it has.
    /// </summary>
    public static IReadOnlyList<ShopItem> GetShopItems(int bonusSlots)
    {
        if (!ShopUnlocked) return System.Array.Empty<ShopItem>();
        if (_shopItems == null) RollShopStock(bonusSlots);
        return _shopItems;
    }

    /// <summary>
    /// Stocks the shelf: <paramref name="bonusSlots"/> distinct bonuses drawn by weight from the shop pool's
    /// eligible entries (<see cref="ShopBonusEntries"/>), then <see cref="GauntletConfigSO.shopCardCount"/> random base cards and
    /// <see cref="GauntletConfigSO.shopUpgradedCardCount"/> upgraded ones, of which
    /// <see cref="GauntletConfigSO.shopSaleCount"/> are put on sale. Every won battle drops the old
    /// stock (<see cref="OnBattleWon"/>), so each visit gets a fresh shelf.
    /// </summary>
    private static void RollShopStock(int bonusSlots)
    {
        _shopItems = new List<ShopItem>();

        foreach (var entry in TakeWeighted(ShopBonusEntries(), Mathf.Max(0, bonusSlots), e => e.weight))
            _shopItems.Add(ShopItem.ForBonus(entry.bonus, entry.Price));

        // Rest has a slot of its own, so it is stocked every visit instead of competing for a bonus slot.
        // Stocked even at full health, so the slot is always there; buying it waits until the hero is hurt.
        var rest = ShopRestEntry();
        if (rest != null) _shopItems.Add(ShopItem.ForBonus(rest.bonus, rest.Price));

        var cards = new List<CardSO>();
        cards.AddRange(TakeRandom(ShopCardPool(upgraded: false), Config.shopCardCount, distinct: true));
        cards.AddRange(TakeRandom(ShopCardPool(upgraded: true), Config.shopUpgradedCardCount, distinct: true));

        var indices = new List<int>();
        for (int i = 0; i < cards.Count; i++) indices.Add(i);
        var onSale = new HashSet<int>(TakeRandom(indices, Config.shopSaleCount, distinct: true));

        for (int i = 0; i < cards.Count; i++)
        {
            int price = Config.CardPrice(cards[i]);
            _shopItems.Add(onSale.Contains(i)
                ? ShopItem.ForCard(cards[i], Config.SalePrice(price), price)
                : ShopItem.ForCard(cards[i], price));
        }

        Persist();
    }

    /// <summary>
    /// The shop pool's bonuses that can be stocked right now: each bonus once (its first entry), sellable
    /// to this hero, unlocked by the battles won so far, and not yet bought as often as a run allows.
    /// </summary>
    private static List<ShopPoolSO.BonusEntry> ShopBonusEntries()
    {
        var entries = new List<ShopPoolSO.BonusEntry>();
        var pool = Config.shopPool;
        if (pool == null || pool.bonuses == null) return entries;

        // The Rest bonus is sold from its own slot (ShopRestEntry), never from the bonus slots too.
        var seen = new HashSet<BonusSO>();
        if (pool.rest != null && pool.rest.bonus != null) seen.Add(pool.rest.bonus);
        foreach (var entry in pool.bonuses)
        {
            if (entry == null || entry.bonus == null || !seen.Add(entry.bonus)) continue;
            if (!CanSellBonus(entry.bonus) || EncounterIndex < entry.minWins) continue;
            if (entry.maxPerRun > 0 && TimesBought(entry.bonus) >= entry.maxPerRun) continue;
            entries.Add(entry);
        }
        return entries;
    }

    /// <summary>
    /// The shop pool's Rest entry, when it can be stocked this visit: a Rest bonus, unlocked by the battles
    /// won so far, and not yet bought as often as a run allows. Null otherwise.
    /// </summary>
    private static ShopPoolSO.BonusEntry ShopRestEntry()
    {
        var rest = Config.shopPool != null ? Config.shopPool.rest : null;
        if (rest == null || rest.bonus == null || rest.bonus.effect != BonusEffect.Rest) return null;
        if (!rest.bonus.ForPlayer || EncounterIndex < rest.minWins) return null;
        if (rest.maxPerRun > 0 && TimesBought(rest.bonus) >= rest.maxPerRun) return null;
        return rest;
    }

    /// <summary>The shop item is the Rest slot's.</summary>
    public static bool IsRestItem(ShopItem item) =>
        item != null && item.Kind == ShopItemKind.Bonus && item.Bonus != null && item.Bonus.effect == BonusEffect.Rest;

    /// <summary>The player's hero has health to restore between battles.</summary>
    public static bool HeroIsHurt => _snapshot != null && _snapshot.health < _snapshot.maxHealth;

    private static int TimesBought(BonusSO bonus)
    {
        int times = 0;
        foreach (var bought in _shopBonuses)
            if (bought == bonus) times++;
        return times;
    }

    /// <summary>
    /// Cards the shop can stock: the shop pool's base or upgraded cards (the whole game's when it names
    /// none), minus the deck's unless duplicates are allowed.
    /// </summary>
    private static List<CardSO> ShopCardPool(bool upgraded)
    {
        var authored = Config.shopPool != null
            ? (upgraded ? Config.shopPool.upgradedCards : Config.shopPool.baseCards)
            : null;

        List<CardSO> cards;
        if (authored != null)
        {
            // In authored order, each card once: one listed twice is not twice as likely.
            var seen = new HashSet<CardSO>();
            cards = authored.UsableCards();
            cards.RemoveAll(c => c.isUpgraded != upgraded || c is HeroSO || !seen.Add(c));
        }
        else cards = upgraded ? UpgradedCardPool() : BaseCardPool();

        if (!Config.allowDuplicates) cards.RemoveAll(c => _deck.Contains(c));
        return cards;
    }

    /// <summary>
    /// Only bonuses that can do something for this hero are sold. One that owes a pick (New Perk,
    /// Upgraded Cards, Duplicate Card) is taken afterwards, from the rewards list (<see cref="BeginShopPick(int)"/>).
    /// </summary>
    private static bool CanSellBonus(BonusSO bonus) => bonus != null && CanOfferBonus(bonus);

    /// <summary>The bought bonus at <paramref name="index"/> in <see cref="ShopBonuses"/>, or null.</summary>
    public static BonusSO ShopBonusAt(int index) =>
        index >= 0 && index < _shopBonuses.Count ? _shopBonuses[index] : null;

    /// <summary>The owed pick of bought bonus <paramref name="index"/> can be begun now: no other pick is open.</summary>
    public static bool CanBeginShopPick(int index) =>
        IsActive && _shopPicksOwed.Contains(index) && !PickOpen;

    /// <summary>
    /// Begins the owed pick of bought bonus <paramref name="index"/>, the way claiming a milestone with that
    /// bonus would: card picks (<see cref="PendingPicks"/>) or a perk pick (<see cref="PendingPerkPick"/>).
    /// A bonus left with nothing to offer (no card to copy, no perk to learn) is settled on the spot with
    /// its <see cref="BonusSO.Unavailable"/> line in <see cref="LastRewardMessage"/>, and no pick is opened.
    /// </summary>
    /// <returns>False when it can't be begun now (<see cref="CanBeginShopPick"/>).</returns>
    public static bool BeginShopPick(int index)
    {
        if (!CanBeginShopPick(index)) return false;

        _shopPicksOwed.Remove(index);
        var bonus = _shopBonuses[index];
        LastRewardMessage = null;
        _pickingBattleCards = false;
        ActiveMilestone = -1;
        ActiveLevel = -1;

        if (OpenBonusPick(bonus)) ActiveShopPick = index;

        Persist();
        return true;
    }

    /// <summary>
    /// Begins the first owed shop pick that opens one, settling any with nothing left to offer on the way.
    /// For the draft, which takes whatever is owed in order rather than row by row.
    /// </summary>
    /// <returns>True when a pick is now open.</returns>
    public static bool BeginShopPick()
    {
        while (_shopPicksOwed.Count > 0 && !PickOpen)
            if (!BeginShopPick(_shopPicksOwed[0])) return false;
        return PickOpen;
    }

    public static bool CanAfford(ShopItem item) => item != null && Coins >= item.Price;

    public static bool CanBuy(ShopItem item) =>
        ShopUnlocked && item != null && !item.Sold && CanAfford(item)
        && _shopItems != null && _shopItems.Contains(item)
        && (!IsRestItem(item) || HeroIsHurt);

    /// <summary>
    /// Spends the coins and hands the item over. Returns what it did ("+3 Max Health", the card's name),
    /// or null when it could not be bought.
    /// </summary>
    public static string BuyShopItem(ShopItem item)
    {
        if (!CanBuy(item)) return null;

        string did;
        switch (item.Kind)
        {
            case ShopItemKind.Card:
                _deck.Add(item.Card);
                did = item.Card.cardName;
                break;

            case ShopItemKind.Bonus:
                _shopBonuses.Add(item.Bonus);
                if (item.Bonus.OwesPick)
                {
                    // Owed, not begun: the rewards list takes it from here (BeginShopPick).
                    _shopPicksOwed.Add(_shopBonuses.Count - 1);
                    did = item.Name;
                }
                else did = ApplyInstantBonus(item.Bonus);
                break;

            default:
                return null;
        }

        item.Sold = true;
        Coins -= item.Price;
        Persist();
        CoinsChanged?.Invoke(Coins);
        ShopChanged?.Invoke();
        return string.IsNullOrEmpty(did) ? item.Name : did;
    }

    /// <summary>
    /// The first pick an Upgraded Cards milestone offers, or the deck cards a Duplicate Card milestone
    /// offers; null for any other milestone.
    /// </summary>
    public static List<CardSO> MilestoneCardOptions(int index)
    {
        if (index < 0 || index >= _milestones.Count) return null;

        var milestone = _milestones[index];
        if (milestone.cardOptions != null) return milestone.cardOptions;

        if (milestone.Bonus == null) return null;

        switch (milestone.Bonus.effect)
        {
            case BonusEffect.UpgradedCards: milestone.cardOptions = RollCardOptions(upgraded: true); break;
            case BonusEffect.DuplicateCard: milestone.cardOptions = RollDuplicateOptions(milestone.Bonus.amount); break;
            default: return null;
        }
        Persist();
        return milestone.cardOptions;
    }

    /// <summary>The passives a New Perk milestone offers, or null for any other milestone.</summary>
    public static List<HeroPassiveSO> MilestonePerkOptions(int index)
    {
        if (index < 0 || index >= _milestones.Count) return null;

        var milestone = _milestones[index];
        if (milestone.Bonus == null || milestone.Bonus.effect != BonusEffect.NewPerk) return null;

        if (milestone.perkOptions == null)
        {
            milestone.perkOptions = TakeRandom(PlayerPerkPool(), Mathf.Max(1, milestone.Bonus.amount), distinct: true);
            Persist();
        }
        return milestone.perkOptions;
    }

    /// <summary>The passives offered for the perk pick owed now.</summary>
    public static IReadOnlyList<HeroPassiveSO> CurrentPerkOptions =>
        (IReadOnlyList<HeroPassiveSO>)_perkOptions ?? System.Array.Empty<HeroPassiveSO>();

    public static void AddPerk(HeroPassiveSO passive)
    {
        if (!IsActive || !PendingPerkPick || passive == null || _perkOptions == null || !_perkOptions.Contains(passive)) return;

        // The upgrade of a perk the hero has (a level-up can offer one) takes that perk's place instead
        // of a new slot.
        if (!ApplyPerkUpgrade(passive)) _playerExtraPassives.Add(passive);
        if (ActiveLevel >= 0 && ActiveLevel < _levels.Count && _levels[ActiveLevel].Reward == LevelRewardKind.PerkChoice)
            _levels[ActiveLevel].TakenPerk = passive;
        PendingPerkPick = false;
        _perkOptions = null;
        ActiveMilestone = -1;
        ActiveShopPick = -1;
        ActiveLevel = -1;
        Persist();
    }

    /// <summary>Every passive the player's hero plays with: its own (maybe forged), then its drafted perks.</summary>
    public static List<HeroPassiveSO> PlayerPassives
    {
        get
        {
            var all = new List<HeroPassiveSO>(_playerOwnPassives);
            all.AddRange(_playerExtraPassives);
            return all;
        }
    }

    /// <summary>Player-facing name of a bonus. Null is a milestone with nothing on it.</summary>
    public static string BonusName(BonusSO bonus) => bonus != null ? bonus.DisplayName : BonusSO.NoBonusName;

    /// <summary>
    /// What a bonus does, with its amount filled in -- and, for Starting Minion, the minion that side's
    /// hero starts with: the next enemy's, or the ones the player's bonuses rolled. Before one is rolled (a
    /// milestone not yet claimed, a shop item) it reads "a random N-mana minion".
    /// </summary>
    /// <param name="side">Whose bonus it is: only Starting Minion reads differently.</param>
    public static string BonusDescription(BonusSO bonus, SelectionSide side = SelectionSide.Player)
    {
        if (bonus == null) return BonusSO.NoBonusDescription;
        if (bonus.effect != BonusEffect.StartingMinion) return bonus.Description();

        var names = new List<string>();
        if (side == SelectionSide.Opponent)
        {
            if (_enemyStartingMinion != null) names.Add(_enemyStartingMinion.cardName);
        }
        else
        {
            // A minion's cost is what rolled it, so it tells which Starting Minion bonus it came from.
            foreach (var minion in _playerStartingMinions)
                if (minion != null && minion.cost == bonus.amount) names.Add(minion.cardName);
        }

        return bonus.Description(names.Count > 0
            ? string.Join(", ", names)
            : $"a random {bonus.amount}-mana minion");
    }

    /// <summary>
    /// Builds this run's track: <see cref="GauntletConfigSO.milestoneCount"/> milestones, one every
    /// <see cref="GauntletConfigSO.milestoneXpStep"/> XP, each rolled a bonus from the random pool, then
    /// the final milestone at <see cref="GauntletConfigSO.finalMilestoneXp"/>, rolled from the final pool.
    /// Each pooled bonus comes up once before any repeats; bonuses that can't apply to the hero are left out.
    /// </summary>
    private static void RollMilestones()
    {
        _milestones.Clear();

        // The run levels up instead: the track is kept, but never rolled.
        if (UsesLevels) return;

        var random = OfferableBonuses(Config.randomBonusPool);

        int next = 0;
        int step = Mathf.Max(1, Config.milestoneXpStep);
        for (int i = 1; i <= Config.milestoneCount; i++)
        {
            BonusSO bonus = null;
            if (random.Count > 0)
            {
                if (next >= random.Count)
                {
                    Shuffle(random);
                    next = 0;
                }
                bonus = random[next++];
            }
            _milestones.Add(new MilestoneState(i * step, bonus));
        }

        if (Config.finalMilestoneXp > 0)
        {
            var final = OfferableBonuses(Config.finalBonusPool);
            _milestones.Add(new MilestoneState(Config.finalMilestoneXp, final.Count > 0 ? final[0] : null));
        }
    }

    /// <summary>The pool's distinct bonuses that can apply to the hero, shuffled.</summary>
    private static List<BonusSO> OfferableBonuses(List<BonusSO> pool)
    {
        var bonuses = new List<BonusSO>();
        if (pool != null)
            foreach (var bonus in pool)
                if (!bonuses.Contains(bonus) && CanOfferBonus(bonus))
                    bonuses.Add(bonus);
        Shuffle(bonuses);
        return bonuses;
    }

    /// <summary>The player's hero can hold the bonus, and it would do something for it right now.</summary>
    private static bool CanOfferBonus(BonusSO bonus)
    {
        if (bonus == null || !bonus.ForPlayer) return false;

        switch (bonus.effect)
        {
            case BonusEffect.ForgePerk: return _playerOwnPassives.Exists(p => p.forgedVersion != null);
            case BonusEffect.NewPerk:
            case BonusEffect.ExtraPassive: return PlayerPerkPool().Count > 0;
            case BonusEffect.StartingMinion: return StartingMinionPool(bonus.amount).Count > 0;
            // Only while hurt: a full-health hero would pay for nothing.
            case BonusEffect.Rest: return _snapshot != null && _snapshot.health < _snapshot.maxHealth;
            default: return true;
        }
    }

    /// <summary>Base passives the player's hero doesn't have in either form, while it has room for another perk.</summary>
    private static List<HeroPassiveSO> PlayerPerkPool()
    {
        var pool = new List<HeroPassiveSO>();
        if (HeroDatabase.Instance == null || _playerExtraPassives.Count >= MatchModifiers.MaxExtraPassives) return pool;

        var owned = PlayerPassives;
        foreach (var passive in HeroDatabase.Instance.AllPassives)
        {
            if (passive == null || passive.isForged) continue;
            if (owned.Exists(own => own == passive || own == passive.forgedVersion)) continue;
            pool.Add(passive);
        }
        return pool;
    }

    /// <summary>Swaps a random forgeable passive of the player's hero (own or perk) for its forged version.</summary>
    private static HeroPassiveSO ForgeRandomPlayerPassive()
    {
        var candidates = new List<(List<HeroPassiveSO> list, int index)>();
        foreach (var list in new[] { _playerOwnPassives, _playerExtraPassives })
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].forgedVersion != null) candidates.Add((list, i));
        if (candidates.Count == 0) return null;

        var (target, at) = candidates[Rng.Range(0, candidates.Count)];
        var forged = target[at].forgedVersion;
        target[at] = forged;
        return forged;
    }

    // ---------------------------------------------------------------- Battles

    /// <summary>
    /// Puts the next battle's enemy -- rolled with the rest when the hero was picked -- in place for the
    /// preview and the fight. The Draft scene calls it once the player has a hero, so the upcoming enemy
    /// can be previewed before the fight.
    /// </summary>
    public static void PrepareNextBattle()
    {
        var encounter = CurrentEncounter;
        if (!IsActive || encounter == null) return;

        // Every encounter is rolled at the hero pick; only a run that somehow lacks this one rolls it now.
        while (_enemies.Count <= EncounterIndex)
        {
            RollEnemy(Config.encounters[_enemies.Count], _enemies.Count);
            _enemies.Add(TakeRolledEnemy());
        }

        LoadEnemy(_enemies[EncounterIndex]);
    }

    /// <summary>Rolls every encounter's enemy, in order, from the run's stream.</summary>
    private static void RollAllEnemies()
    {
        _enemies.Clear();
        foreach (var encounter in Config.encounters)
        {
            RollEnemy(encounter, _enemies.Count);
            _enemies.Add(TakeRolledEnemy());
        }
        ClearEnemy();

        // Rolled after every enemy so it leaves their rolls of the stream where they were. The enemy
        // rolled for the final battle stays in the roll, overwritten once the copy is made.
        if (_enemies.Count > 0 && Hero != null && Rng.Range(0, 100) < Config.finalMirrorChance)
        {
            var final = _enemies[_enemies.Count - 1];
            final.mirror = true;
            CopyPlayerInto(final);
        }
    }

    /// <summary>
    /// Fills a copy-of-the-player roll from the player as they stand now: hero, deck, own passives (a
    /// forged one included), extra passives and held bonuses. The weather stays the roll's own. What the
    /// bonuses already did to the player (more cards, perks, a starting minion, health and attack) is
    /// carried by the copy itself, read live while the battle is set up.
    /// </summary>
    private static void CopyPlayerInto(EnemyRoll roll)
    {
        if (roll == null || Hero == null) return;

        roll.hero = Hero;
        roll.deck.Clear();
        roll.deck.AddRange(_deck);
        roll.bonuses.Clear();
        roll.bonuses.AddRange(PlayerBonuses());
        roll.ownPassives.Clear();
        roll.ownPassives.AddRange(_playerOwnPassives);
        roll.extraPassives.Clear();
        roll.extraPassives.AddRange(_playerExtraPassives);
        roll.startingMinion = null;
    }

    /// <summary>The enemy just rolled into the live fields, copied out.</summary>
    private static EnemyRoll TakeRolledEnemy()
    {
        var roll = new EnemyRoll { hero = _enemyHero, startingMinion = _enemyStartingMinion, weather = _enemyWeather };
        roll.deck.AddRange(_enemyDeck);
        roll.bonuses.AddRange(_enemyBonuses);
        roll.ownPassives.AddRange(_enemyOwnPassives);
        roll.extraPassives.AddRange(_enemyExtraPassives);
        return roll;
    }

    private static void LoadEnemy(EnemyRoll roll)
    {
        ClearEnemy();
        if (roll == null) return;

        if (roll.mirror) CopyPlayerInto(roll);
        _enemyMirror = roll.mirror;
        _enemyHero = roll.hero;
        _enemyStartingMinion = roll.startingMinion;
        _enemyWeather = roll.weather;
        _enemyDeck.AddRange(roll.deck);
        _enemyBonuses.AddRange(roll.bonuses);
        _enemyOwnPassives.AddRange(roll.ownPassives);
        _enemyExtraPassives.AddRange(roll.extraPassives);
    }

    /// <summary>
    /// Rolls one encounter's enemy into the live enemy fields: random hero, its bonuses, then the deck,
    /// passives and starting minion those bonuses call for, and last the weather
    /// (<see cref="RollWeather"/>). Encounter <paramref name="index"/> is the one rolled after every
    /// earlier one, so <see cref="_enemies"/> holds exactly the encounters before it.
    /// </summary>
    private static void RollEnemy(GauntletConfigSO.Encounter encounter, int index)
    {
        ClearEnemy();

        var heroes = new List<HeroSO>(HeroDatabase.Instance.AllHeroes);
        heroes.RemoveAll(h => h == null);
        if (Config.avoidMirrorHero && heroes.Count > 1) heroes.Remove(Hero);
        _enemyHero = heroes.Count > 0 ? heroes[Rng.Range(0, heroes.Count)] : null;

        if (_enemyHero != null)
            foreach (var passive in _enemyHero.passives)
                if (passive != null && !_enemyOwnPassives.Contains(passive)) _enemyOwnPassives.Add(passive);

        _enemyBonuses.AddRange(RollEnemyBonuses(encounter.enemyBonuses));

        foreach (var bonus in _enemyBonuses)
            if (bonus.effect == BonusEffect.ForgePerk) ForgeRandomOwnPassive();

        // A New Perk is an Extra Passive the enemy doesn't get to choose.
        int extraPassives = _enemyBonuses.FindAll(b =>
            b.effect == BonusEffect.ExtraPassive || b.effect == BonusEffect.NewPerk).Count;
        if (extraPassives > 0) _enemyExtraPassives.AddRange(RollExtraPassives(extraPassives));

        var vanguard = EnemyBonus(BonusEffect.StartingMinion);
        if (vanguard != null) _enemyStartingMinion = RollStartingMinion(vanguard.amount);

        var upgradedDeck = EnemyBonus(BonusEffect.UpgradedDeck);
        _enemyDeck.AddRange(upgradedDeck != null
            ? GenerateEnemyDeck(Mathf.Max(1, upgradedDeck.amount), UpgradedCardPool(), UpgradedManaCurve, UpgradedManaCurveSize, allowDuplicates: true)
            : GenerateEnemyDeck(encounter.enemyDeckSize, BaseCardPool(), DeckSO.ManaCurve, 10, allowDuplicates: false));

        // The card bonuses the player drafts, taken for the enemy at random, on top of the deck just built.
        foreach (var bonus in _enemyBonuses)
        {
            if (bonus.effect == BonusEffect.UpgradedCards)
                _enemyDeck.AddRange(TakeRandom(UpgradedCardPool(), Mathf.Max(1, bonus.amount), distinct: true));
            else if (bonus.effect == BonusEffect.DuplicateCard)
            {
                var offered = TakeRandom(_enemyDeck, Mathf.Max(1, bonus.amount), distinct: true);
                if (offered.Count > 0) _enemyDeck.Add(offered[Rng.Range(0, offered.Count)]);
            }
        }

        // Rolled last so adding weather left every earlier roll of the stream where it was.
        _enemyWeather = RollWeather(index);
    }

    /// <summary>
    /// The weather of encounter <paramref name="index"/>, given the ones rolled before it in
    /// <see cref="_enemies"/>. One battle among the first <see cref="GauntletConfigSO.clearWeatherWithinFirst"/>
    /// is clear (null) -- each of them is equally likely to be it. The rest go through the pool without a
    /// repeat: every weather comes up once before any comes round again, and never twice in a row.
    /// </summary>
    private static WeatherSO RollWeather(int index)
    {
        var before = new List<WeatherSO>();
        for (int i = 0; i < index && i < _enemies.Count; i++) before.Add(_enemies[i].weather);

        // Still owed a clear sky: this battle is it with 1 in (how many chances are left).
        int clearWithin = Mathf.Min(Config.clearWeatherWithinFirst, Config.encounters.Count);
        if (index < clearWithin && !before.Contains(null) && Rng.Range(0, clearWithin - index) == 0)
            return null;

        var pool = WeatherDatabaseSO.Load().Pool();
        if (pool.Count == 0) return null;

        var seen = before.FindAll(w => w != null);
        var candidates = new List<WeatherSO>(pool);
        for (int i = seen.Count - seen.Count % pool.Count; i < seen.Count; i++) candidates.Remove(seen[i]);
        if (candidates.Count > 1 && seen.Count > 0) candidates.Remove(seen[seen.Count - 1]);
        if (candidates.Count == 0) candidates.AddRange(pool);

        return candidates[Rng.Range(0, candidates.Count)];
    }

    // ---------------------------------------------------------------- Enemy bonuses

    /// <summary>
    /// <paramref name="count"/> distinct bonuses from <see cref="GauntletConfigSO.enemyBonusPool"/>, except
    /// that an Extra Passive can come up to <see cref="GauntletConfigSO.extraPassiveMaxStacks"/> times.
    /// Bonuses that would do nothing on the rolled enemy (Forge Perk on a hero with nothing to forge) are
    /// left out.
    /// </summary>
    private static List<BonusSO> RollEnemyBonuses(int count)
    {
        var bag = new List<BonusSO>();
        foreach (var bonus in Config.enemyBonusPool)
        {
            if (bag.Contains(bonus) || !CanRollEnemyBonus(bonus)) continue;

            int copies = bonus.effect == BonusEffect.ExtraPassive ? Config.extraPassiveMaxStacks : 1;
            for (int i = 0; i < copies; i++) bag.Add(bonus);
        }

        return TakeRandom(bag, count, distinct: true);
    }

    /// <summary>An enemy can hold the bonus, and it would do something for the one being rolled.</summary>
    private static bool CanRollEnemyBonus(BonusSO bonus)
    {
        if (bonus == null || !bonus.ForEnemy) return false;

        switch (bonus.effect)
        {
            case BonusEffect.ForgePerk:
                return _enemyOwnPassives.Exists(p => p.forgedVersion != null);
            case BonusEffect.ExtraPassive:
            case BonusEffect.NewPerk:
                return ExtraPassivePool().Count > 0;
            case BonusEffect.StartingMinion:
                return StartingMinionPool(bonus.amount).Count > 0;
            case BonusEffect.UpgradedCards:
                return UpgradedCardPool().Count > 0;
            default:
                return true;
        }
    }

    private static void ForgeRandomOwnPassive()
    {
        var forgeable = new List<int>();
        for (int i = 0; i < _enemyOwnPassives.Count; i++)
            if (_enemyOwnPassives[i].forgedVersion != null) forgeable.Add(i);
        if (forgeable.Count == 0) return;

        int index = forgeable[Rng.Range(0, forgeable.Count)];
        _enemyOwnPassives[index] = _enemyOwnPassives[index].forgedVersion;
    }

    /// <summary>Base passives the enemy hero doesn't already have, in either its base or forged form.</summary>
    private static List<HeroPassiveSO> ExtraPassivePool()
    {
        var pool = new List<HeroPassiveSO>();
        if (HeroDatabase.Instance == null) return pool;

        foreach (var passive in HeroDatabase.Instance.AllPassives)
        {
            if (passive == null || passive.isForged) continue;
            if (_enemyOwnPassives.Exists(own => own == passive || own == passive.forgedVersion)) continue;
            pool.Add(passive);
        }
        return pool;
    }

    private static List<HeroPassiveSO> RollExtraPassives(int count) =>
        TakeRandom(ExtraPassivePool(), Mathf.Min(count, MatchModifiers.MaxExtraPassives), distinct: true);

    /// <summary>
    /// The passives a side's hero plays with in place of its HeroSO's own list, or null to keep that
    /// list: one of them may be forged (a Forge Perk bonus, on either side).
    /// </summary>
    public static IReadOnlyList<HeroPassiveSO> OwnPassivesFor(SelectionSide side)
    {
        if (!IsActive) return null;
        if (side == SelectionSide.Player) return Hero != null ? _playerOwnPassives : null;
        return _enemyHero != null ? _enemyOwnPassives : null;
    }

    /// <summary>
    /// The extra passives a side plays with this battle (the enemy's Extra Passive bonuses, the
    /// player's drafted perks), or null for none.
    /// </summary>
    public static IReadOnlyList<HeroPassiveSO> ExtraPassivesFor(SelectionSide side)
    {
        if (!IsActive) return null;
        var extras = side == SelectionSide.Player ? _playerExtraPassives : _enemyExtraPassives;
        return extras.Count > 0 ? extras : null;
    }

    /// <summary>A side's max mana on its first turn: <paramref name="standard"/>, or more with Starting Mana.</summary>
    public static int StartingManaFor(SelectionSide side, int standard)
    {
        if (!IsActive) return standard;

        int mana = standard;
        foreach (var bonus in BonusesOf(side))
            if (bonus != null && bonus.effect == BonusEffect.StartingMana) mana = Mathf.Max(mana, bonus.amount);
        return mana;
    }

    /// <summary>Cards a side draws on top of the normal starting hand (its Bigger Hand bonuses).</summary>
    public static int ExtraStartingCardsFor(SelectionSide side)
    {
        if (!IsActive) return 0;
        if (side == SelectionSide.Player || _enemyMirror) return _playerExtraStartingCards;
        return TotalAmount(_enemyBonuses, BonusEffect.BiggerHand);
    }

    /// <summary>
    /// Starting Minion: puts the side's rolled minions (the enemy's one, the player's one per bonus taken)
    /// on random free tiles of its spawn row. Runs at match setup, after the heroes' passives register so
    /// their auras stamp them like any other summon.
    /// </summary>
    public static void SummonStartingMinions(Agent agent, SelectionSide side)
    {
        if (!IsActive || agent == null || GameManager.Instance == null) return;

        var minions = new List<CardSO>();
        if (side == SelectionSide.Player || _enemyMirror) minions.AddRange(_playerStartingMinions);
        else if (_enemyStartingMinion != null) minions.Add(_enemyStartingMinion);

        // Same row convention as ActionHolder.SpawnRowOf: the player summons on row 2, the opponent on 0.
        int spawnRow = agent == GameManager.Instance.player ? 2 : 0;
        foreach (var minion in minions)
        {
            if (minion == null) continue;

            var free = new List<Transform>();
            foreach (var cell in GridManager.Instance.GetGrid())
                if (cell.index.y == spawnRow && cell.cellObj != null && cell.obj == null)
                    free.Add(cell.cellObj.transform);
            if (free.Count == 0) return;

            GameManager.Instance.SummonMinion(minion, free[Random.Range(0, free.Count)].position, agent);
        }
    }

    /// <summary>The hero a side plays with this battle, or null to leave the saved selection alone.</summary>
    public static HeroSO HeroFor(SelectionSide side)
    {
        if (!IsActive) return null;
        if (side != SelectionSide.Opponent) return Hero;

        // Putting a saved end-of-match screen back up: the enemy that was fought stands behind it.
        var fought = ResultsEnemy;
        return fought != null ? fought.hero : _enemyHero;
    }

    /// <summary>The enemy of the battle whose end-of-match screen is being restored, or null.</summary>
    private static EnemyRoll ResultsEnemy =>
        RestoreResultsPending && _results != null && _results.encounterIndex >= 0 && _results.encounterIndex < _enemies.Count
            ? _enemies[_results.encounterIndex]
            : null;

    /// <summary>
    /// The deck a side plays with this battle: always the drafted base cards for the player, since
    /// upgrades earned during a battle are not kept.
    /// </summary>
    public static IReadOnlyList<CardSO> DeckFor(SelectionSide side)
    {
        if (!IsActive) return System.Array.Empty<CardSO>();
        if (side != SelectionSide.Opponent) return _deck;
        var fought = ResultsEnemy;
        return fought != null ? fought.deck : _enemyDeck;
    }

    /// <summary>
    /// Scales the enemy hero's health by the encounter's multiplier (plus Bonus Health), adds its Bonus
    /// Attack, and arms both sides' Stronger Minions for this battle. Runs before passives register.
    /// </summary>
    public static void ApplyEnemySetup(MinionController hero)
    {
        StopStrongerMinions();

        var encounter = CurrentEncounter;
        if (!IsActive || encounter == null) return;

        ArmStrongerMinions();

        // A copy of the player takes the player's carried statline after passives register instead
        // (RestoreMirrorHero), the same way the player's own hero does.
        if (hero == null || hero.modal == null || _enemyMirror) return;

        int hp = EnemyStartingHealth(hero.modal.defHealth);
        hero.modal.defHealth = hp;
        hero.modal.health = hp;
        hero.modal.attack = EnemyStartingAttack(hero.modal.attack);

        if (hero.view != null) hero.view.UpdateViewWithoutStatFlash(hero.modal);
    }

    /// <summary>
    /// Stronger Minions, for each side holding it: the buffs add up, and the longest run of summons wins
    /// (two +1/+1 for 3 minions make +2/+2 for 3).
    /// </summary>
    private static void ArmStrongerMinions()
    {
        bool any = false;
        foreach (var side in new[] { SelectionSide.Player, SelectionSide.Opponent })
        {
            int at = SideIndex(side);
            foreach (var bonus in BonusesOf(side))
            {
                if (bonus == null || bonus.effect != BonusEffect.StrongerMinions || bonus.count <= 0) continue;
                _strongerMinionsBonus[at] += bonus.amount;
                _strongerMinionsLeft[at] = Mathf.Max(_strongerMinionsLeft[at], bonus.count);
            }
            any |= _strongerMinionsLeft[at] > 0;
        }

        if (any) GameManager.OnMinionSummoned += BuffSummon;
    }

    private static void StopStrongerMinions()
    {
        for (int i = 0; i < 2; i++) _strongerMinionsLeft[i] = _strongerMinionsBonus[i] = 0;
        GameManager.OnMinionSummoned -= BuffSummon;
    }

    /// <summary>Stronger Minions: +N/+N on each of a side's first summons this battle.</summary>
    private static void BuffSummon(MinionController minion)
    {
        var game = GameManager.Instance;
        if (!IsActive || game == null || minion == null || minion.modal == null) return;

        SelectionSide side;
        if (minion.owner == game.player) side = SelectionSide.Player;
        else if (minion.owner == game.opponent) side = SelectionSide.Opponent;
        else return;

        int at = SideIndex(side);
        if (_strongerMinionsLeft[at] <= 0) return;

        int bonus = _strongerMinionsBonus[at];
        minion.modal.attack += bonus;
        minion.modal.health += bonus;
        minion.modal.defHealth += bonus;
        if (minion.view != null) minion.view.UpdateView(minion.modal);

        _strongerMinionsLeft[at]--;
        if (_strongerMinionsLeft[0] <= 0 && _strongerMinionsLeft[1] <= 0) StopStrongerMinions();
    }

    /// <summary>
    /// Puts the statline and passive state carried from the last won battle back onto the player's
    /// hero. Runs AFTER passives register, so it overwrites their one-time self-stat stamp (the
    /// Summoner's -2 Attack) with the carried value, which already has the stamp in it, instead of
    /// stacking it a second time.
    /// </summary>
    public static void RestorePlayerHero(MinionController hero)
    {
        if (!IsActive || _snapshot == null) return;
        ApplyCarried(hero, fullHealth: false);
    }

    /// <summary>
    /// A copy of the player (<see cref="IsMirrorBattle"/>) on the enemy's hero: the player's carried
    /// statline and passive state, as <see cref="RestorePlayerHero"/> puts them on the player's -- but at
    /// full health. Runs after passives register, for the same reason.
    /// </summary>
    public static void RestoreMirrorHero(MinionController hero)
    {
        if (!IsMirrorBattle || _snapshot == null) return;
        ApplyCarried(hero, fullHealth: true);
    }

    private static void ApplyCarried(MinionController hero, bool fullHealth)
    {
        if (hero == null || hero.modal == null) return;

        hero.modal.defHealth = _snapshot.maxHealth;
        hero.modal.health = fullHealth ? _snapshot.maxHealth : Mathf.Clamp(_snapshot.health, 1, _snapshot.maxHealth);
        if (Config.keepHeroAttack) hero.modal.attack = _snapshot.attack;
        else hero.modal.attack += _rewardAttack;

        var runtime = HeroRuntime.For(hero);
        if (runtime != null && Config.keepPassiveState)
        {
            // The Berserker's granted bonus only travels with the attack it was granted into; with the
            // attack reset, the passive must be free to grant it again.
            if (Config.keepHeroAttack) runtime.appliedAttackBonus = _snapshot.appliedAttackBonus;
            foreach (var pair in _snapshot.counters) runtime.SetCounter(pair.Key, pair.Value);
        }

        if (hero.view != null) hero.view.UpdateViewWithoutStatFlash(hero.modal);
        HeroPassiveIndicatorView.For(hero)?.Refresh();
    }

    /// <summary>Records the player's hero as it ended the battle and advances the run.</summary>
    public static void OnBattleWon(MinionController playerHero) => WinBattle(playerHero, null);

    /// <summary>
    /// The run's side of a won battle. <paramref name="playerHero"/> null keeps the carried snapshot as it
    /// is; <paramref name="stats"/> null reads the battle's stats off the live match (RecordBattle).
    /// </summary>
    private static void WinBattle(MinionController playerHero, MatchStats stats)
    {
        if (!IsActive || Outcome != RunOutcome.InProgress) return;

        int fought = EncounterIndex;
        int baseXp = Xp;

        Capture(playerHero);
        EncounterIndex++;

        // The score becomes XP on the way out of the battle (LeaveBattle), when the end-of-match panel
        // has finished tallying it, so the XP gained is exactly the score the player was shown.
        _scorePending = true;
        LastRewardMessage = null;

        // The next battle gets a freshly rolled enemy.
        ClearEnemy();

        if (EncounterIndex >= Config.encounters.Count)
        {
            Outcome = RunOutcome.Won;
        }
        else
        {
            HealSnapshot();
            GrantBattleReward();
        }

        // A new visit to the shop gets a new shelf.
        _shopItems = null;

        RecordBattle(won: true, fought, baseXp, BattleCardsOwed, stats);

        // Coins are only worth paying while there is a shop left to spend them in.
        if (Outcome == RunOutcome.InProgress)
        {
            CoinsOwed = CoinsForWin(fought, _results != null ? _results.stats : null);
            if (_results != null) _results.coinsAtWin = CoinsOwed;
            if (_battles.Count > 0) _battles[_battles.Count - 1].coinsGained = CoinsOwed;
            Persist();
        }
    }

    /// <summary>
    /// Keeps the decided battle: its stats for the run's record, and its end-of-match screen as the
    /// place a resume comes back to until the player leaves it. The stats are built here, as the match
    /// ends -- the same moment, and the same object, the end-of-match panel then shows -- so the score
    /// that becomes XP is exactly the one on screen.
    /// </summary>
    private static void RecordBattle(bool won, int encounterIndex, int baseXp, int battleCardsAtWin, MatchStats statsGiven = null)
    {
        var tracker = StatsTracker.Instance;
        var stats = statsGiven ?? (tracker != null ? CopyStats(tracker.BuildStats(won)) : null);

        var enemy = encounterIndex >= 0 && encounterIndex < _enemies.Count ? _enemies[encounterIndex] : null;
        var record = new BattleRecord
        {
            encounterIndex = encounterIndex,
            enemyHero = enemy != null ? HeroKey(enemy.hero) : HeroKey(_enemyHero),
            won = won,
            restarts = _currentBattleRestarts,
            endedUtcTicks = System.DateTime.UtcNow.Ticks,
            stats = stats,
        };
        foreach (var bonus in enemy != null ? enemy.bonuses : _enemyBonuses)
            record.enemyBonuses.Add(BonusKey(bonus));
        _battles.Add(record);
        _currentBattleRestarts = 0;

        _results = new ResultsSave
        {
            won = won,
            encounterIndex = encounterIndex,
            baseXp = baseXp,
            battleCardsAtWin = battleCardsAtWin,
            stats = stats,
        };
        Location = RunLocation.Results;
        Persist();
    }

    /// <summary>A detached copy: the tracker's own object keeps being refinalized while the panel is up.</summary>
    private static MatchStats CopyStats(MatchStats stats) =>
        stats != null ? JsonUtility.FromJson<MatchStats>(JsonUtility.ToJson(stats)) : null;

    /// <summary>
    /// Owes the won battle's card picks. They are taken on the rewards panel over the end-of-match screen;
    /// should the player get to the Draft scene with them still owed, it asks for them as a draft step.
    /// </summary>
    private static void GrantBattleReward()
    {
        BattleCardsOwed = Mathf.Max(1, Config.battleCardPicks);
    }

    /// <summary>
    /// Adds the won battle's end-of-match score (never below zero) to the run's XP. Idempotent: whoever
    /// gets there first collects it. The rewards panel does, so the milestones the win reaches are
    /// already reached while it lists them; <see cref="LeaveBattle"/> catches every other way out.
    /// </summary>
    public static void CollectScore()
    {
        if (!_scorePending) return;
        _scorePending = false;

        // The score captured as the battle was won (RecordBattle); the live tracker only stands in for a
        // battle decided without one.
        var stats = _results != null ? _results.stats : null;
        if (stats == null)
        {
            var tracker = StatsTracker.Instance;
            stats = tracker != null ? tracker.BuildStats(won: true) : null;
        }

        int gained = stats != null ? Mathf.Max(0, stats.TotalScore) : 0;
        Xp += gained;
        if (_battles.Count > 0) _battles[_battles.Count - 1].xpGained = gained;
        Persist();
    }

    public static void OnBattleLost()
    {
        if (!IsActive || Outcome != RunOutcome.InProgress) return;
        Outcome = RunOutcome.Lost;
        StopStrongerMinions();
        RecordBattle(won: false, EncounterIndex, Xp, 0);
    }

    /// <summary>
    /// Leaves a finished battle for the run's draft, which the Game scene opens on with no match behind
    /// it (<see cref="GameOverDraft"/>). What the end-of-match Proceed button does during a run.
    /// </summary>
    public static void LeaveBattle()
    {
        CollectScore();
        CollectCoins();

        // Off the end-of-match screen: a resume from here on comes back to the Draft scene.
        if (IsActive)
        {
            Location = RunLocation.Draft;
            _results = null;
            RestoreResultsPending = false;
            Persist();
        }

        LoadScene(Config != null ? Config.gameSceneName : "Game");
    }

    /// <summary>
    /// Goes from a finished battle straight into the next one, with no Draft scene in between: what the
    /// Fight button on the end-of-match panel's Battles tab does once the win's rewards have been taken.
    /// The score is credited and the saved end-of-match screen dropped exactly as <see cref="LeaveBattle"/>
    /// does, so a quit from the next battle restarts that battle rather than coming back to a screen that
    /// has already been proceeded past.
    ///
    /// A run with nothing left to fight -- won, or lost -- has no next battle, so it leaves for the Draft
    /// scene instead, which is where a run's result is shown.
    /// </summary>
    public static void FightNextBattle()
    {
        CollectScore();
        CollectCoins();

        if (!IsActive || Outcome != RunOutcome.InProgress)
        {
            LeaveBattle();
            return;
        }

        _results = null;
        RestoreResultsPending = false;

        // Puts the rolled enemy in place and marks the run as being in a battle again, saving as it goes.
        BeginBattle();
        LoadScene(Config != null ? Config.gameSceneName : "Game");
    }

    public static void LoadScene(string sceneName)
    {
        if (SceneTransitionManager.Instance != null)
            SceneTransitionManager.Instance.TransitionToScene(sceneName);
        else
            SceneManager.LoadScene(sceneName);
    }

    /// <summary>Current health / max health / attack the player's hero will start the next battle with.</summary>
    public static bool TryGetCarriedStats(out int health, out int maxHealth, out int attack)
    {
        if (_snapshot != null)
        {
            health = _snapshot.health;
            maxHealth = _snapshot.maxHealth;
            attack = Config.keepHeroAttack || Hero == null ? _snapshot.attack : Hero.attack + _rewardAttack;
            return true;
        }

        health = maxHealth = attack = 0;
        if (Hero == null) return false;

        health = Hero.health;
        maxHealth = Hero.defHealth > 0 ? Hero.defHealth : Hero.health;
        attack = Hero.attack;
        return true;
    }

    // ---------------------------------------------------------------- Save

    /// <summary>Writes the run as it stands now. A no-op outside a run, and while a save is being read back.</summary>
    private static void Persist()
    {
        if (!IsActive || _loading) return;
        GauntletSaveStore.Write(ToSave());
    }

    /// <summary>
    /// Upgraded cards are keyed apart from base ones: DeckDatabase lets a card and its upgraded version
    /// share a cardName, so the name alone could come back as the wrong one.
    /// </summary>
    private const string UpgradedCardPrefix = "^";

    private static string CardKey(CardSO card) =>
        card == null ? null : (card.isUpgraded ? UpgradedCardPrefix : string.Empty) + card.cardName;

    private static string HeroKey(HeroSO hero) => hero != null ? hero.name : null;

    private static string PassiveKey(HeroPassiveSO passive) => passive != null ? passive.name : null;

    private static string BonusKey(BonusSO bonus) => bonus != null ? bonus.name : null;

    private static List<string> CardKeys(IEnumerable<CardSO> cards)
    {
        var keys = new List<string>();
        if (cards != null) foreach (var card in cards) keys.Add(CardKey(card));
        return keys;
    }

    private static List<string> PassiveKeys(IEnumerable<HeroPassiveSO> passives)
    {
        var keys = new List<string>();
        if (passives != null) foreach (var passive in passives) keys.Add(PassiveKey(passive));
        return keys;
    }

    /// <summary>The run as plain data.</summary>
    public static GauntletSaveData ToSave()
    {
        var data = new GauntletSaveData
        {
            runId = _runId,
            startedUtcTicks = _startedUtcTicks,
            savedUtcTicks = System.DateTime.UtcNow.Ticks,
            seed = _seed,
            rngState = Rng.State,
            location = Location.ToString(),
            outcome = Outcome.ToString(),

            hasHeroOptions = _heroOptions != null,
            hero = HeroKey(Hero),
            deck = CardKeys(_deck),
            encounterIndex = EncounterIndex,

            pendingPicks = PendingPicks,
            picksThisStep = PicksThisStep,
            pickingUpgraded = PickingUpgraded,
            pickingDuplicate = PickingDuplicate,
            pendingPerkPick = PendingPerkPick,
            battleCardsOwed = BattleCardsOwed,
            pickingBattleCards = _pickingBattleCards,
            activeMilestone = ActiveMilestone,
            hasCardOptions = _cardOptions != null,
            cardOptions = CardKeys(_cardOptions),
            hasPerkOptions = _perkOptions != null,
            perkOptions = PassiveKeys(_perkOptions),

            xp = Xp,
            xpShown = _xpShown,
            milestonesRevealed = _milestonesRevealed,
            lastRewardMessage = LastRewardMessage,
            scorePending = _scorePending,

            playerOwnPassives = PassiveKeys(_playerOwnPassives),
            playerExtraPassives = PassiveKeys(_playerExtraPassives),
            rewardAttack = _rewardAttack,
            playerExtraStartingCards = _playerExtraStartingCards,
            playerStartingMinions = CardKeys(_playerStartingMinions),

            coins = Coins,
            coinsOwed = CoinsOwed,

            hasSnapshot = _snapshot != null,
            hasResults = _results != null,
            results = _results ?? new ResultsSave(),
            currentBattleRestarts = _currentBattleRestarts,
        };

        if (_heroOptions != null)
            foreach (var hero in _heroOptions) data.heroOptions.Add(HeroKey(hero));

        foreach (var milestone in _milestones)
        {
            data.milestones.Add(new MilestoneSave
            {
                xp = milestone.Xp,
                bonus = BonusKey(milestone.Bonus),
                claimed = milestone.Claimed,
                hasCardOptions = milestone.cardOptions != null,
                cardOptions = CardKeys(milestone.cardOptions),
                hasPerkOptions = milestone.perkOptions != null,
                perkOptions = PassiveKeys(milestone.perkOptions),
            });
        }

        if (_snapshot != null)
        {
            data.snapshot.health = _snapshot.health;
            data.snapshot.maxHealth = _snapshot.maxHealth;
            data.snapshot.attack = _snapshot.attack;
            data.snapshot.appliedAttackBonus = _snapshot.appliedAttackBonus;
            foreach (var pair in _snapshot.counters)
                data.snapshot.counters.Add(new CounterEntry { key = pair.Key, value = pair.Value });
        }

        foreach (var enemy in _enemies)
        {
            var save = new EnemySave
            {
                hero = HeroKey(enemy.hero),
                deck = CardKeys(enemy.deck),
                ownPassives = PassiveKeys(enemy.ownPassives),
                extraPassives = PassiveKeys(enemy.extraPassives),
                startingMinion = CardKey(enemy.startingMinion),
                weather = enemy.weather != null ? enemy.weather.name : null,
                mirror = enemy.mirror,
            };
            foreach (var bonus in enemy.bonuses) save.bonuses.Add(BonusKey(bonus));
            data.enemies.Add(save);
        }

        if (_shopItems != null)
            foreach (var item in _shopItems)
                data.shopItems.Add(new ShopItemSave
                {
                    kind = item.Kind.ToString(),
                    bonus = BonusKey(item.Bonus),
                    card = CardKey(item.Card),
                    price = item.Price,
                    fullPrice = item.FullPrice,
                    sold = item.Sold,
                });
        foreach (var bonus in _shopBonuses) data.shopBonuses.Add(BonusKey(bonus));
        data.shopPicksOwed.AddRange(_shopPicksOwed);
        data.hasActiveShopPick = ActiveShopPick >= 0;
        data.activeShopPick = ActiveShopPick;

        WriteLevels(data);

        data.battles.AddRange(_battles);
        return data;
    }

    /// <summary>
    /// Thrown while reading a save back when something in it no longer resolves -- a card, hero,
    /// passive or bonus since renamed or removed, an enum value that is gone. The save is then discarded whole:
    /// a run with a hole in it is worse than a fresh one.
    /// </summary>
    private class SaveMismatchException : System.Exception
    {
        public SaveMismatchException(string message) : base(message) { }
    }

    /// <summary>Rebuilds the run from <paramref name="data"/>. False (and the run reset) if it can't be.</summary>
    private static bool FromSave(GauntletSaveData data)
    {
        Reset();
        _loading = true;
        try
        {
            ReadSave(data);
            _loading = false;
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"GauntletRun: the saved run can't be resumed and is discarded. {e.Message}");
            Reset();
            return false;
        }
    }

    private static void ReadSave(GauntletSaveData data)
    {
        if (data.version != GauntletSaveData.CurrentVersion)
            throw new SaveMismatchException($"save version {data.version}, expected {GauntletSaveData.CurrentVersion}");

        if (HeroDatabase.Instance == null) throw new SaveMismatchException("no HeroDatabase to resolve heroes with");

        IsActive = true;
        Config = GauntletConfigSO.Load();
        if (Config == null) throw new SaveMismatchException("no GauntletConfig");

        var cards = new Dictionary<string, CardSO>();
        foreach (var card in CardPool(upgraded: false)) if (!cards.ContainsKey(CardKey(card))) cards.Add(CardKey(card), card);
        foreach (var card in CardPool(upgraded: true)) if (!cards.ContainsKey(CardKey(card))) cards.Add(CardKey(card), card);

        CardSO Card(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!cards.TryGetValue(key, out var card)) throw new SaveMismatchException($"unknown card '{key}'");
            return card;
        }

        HeroSO HeroOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var hero = HeroDatabase.Instance.GetHeroByName(key);
            if (hero == null) throw new SaveMismatchException($"unknown hero '{key}'");
            return hero;
        }

        HeroPassiveSO Passive(string key)
        {
            var passive = HeroDatabase.Instance.GetPassiveByName(key);
            if (passive == null) throw new SaveMismatchException($"unknown passive '{key}'");
            return passive;
        }

        // Null for a milestone with nothing on it; a named bonus that is gone is a mismatch.
        BonusSO Bonus(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var bonus = Config.FindBonus(key);
            if (bonus == null) throw new SaveMismatchException($"unknown bonus '{key}'");
            return bonus;
        }

        // Where the save can only mean a bonus: a shop item, a bought bonus, an enemy's.
        BonusSO Required(string key)
        {
            var bonus = Bonus(key);
            if (bonus == null) throw new SaveMismatchException("a bonus with no name");
            return bonus;
        }

        void Cards(List<string> keys, List<CardSO> into)
        {
            foreach (var key in keys) into.Add(Card(key));
        }

        void Passives(List<string> keys, List<HeroPassiveSO> into)
        {
            foreach (var key in keys) into.Add(Passive(key));
        }

        T Enum<T>(string name) where T : struct
        {
            if (!System.Enum.TryParse(name, out T value)) throw new SaveMismatchException($"unknown {typeof(T).Name} '{name}'");
            return value;
        }

        _runId = data.runId;
        _startedUtcTicks = data.startedUtcTicks;
        _seed = data.seed;
        _rng = RunRandom.FromState(data.rngState);
        Location = Enum<RunLocation>(data.location);
        Outcome = Enum<RunOutcome>(data.outcome);

        if (data.hasHeroOptions)
        {
            _heroOptions = new List<HeroSO>();
            foreach (var key in data.heroOptions) _heroOptions.Add(HeroOf(key));
        }

        Hero = HeroOf(data.hero);
        Cards(data.deck, _deck);
        EncounterIndex = data.encounterIndex;
        if (EncounterIndex < 0 || EncounterIndex > Config.encounters.Count)
            throw new SaveMismatchException($"encounter {EncounterIndex} out of range");

        PendingPicks = data.pendingPicks;
        PicksThisStep = data.picksThisStep;
        PickingUpgraded = data.pickingUpgraded;
        PickingDuplicate = data.pickingDuplicate;
        PendingPerkPick = data.pendingPerkPick;
        BattleCardsOwed = data.battleCardsOwed;
        _pickingBattleCards = data.pickingBattleCards;
        ActiveMilestone = data.activeMilestone;
        if (data.hasCardOptions) Cards(data.cardOptions, _cardOptions = new List<CardSO>());
        if (data.hasPerkOptions) Passives(data.perkOptions, _perkOptions = new List<HeroPassiveSO>());

        Xp = data.xp;
        _xpShown = data.xpShown;
        _milestonesRevealed = data.milestonesRevealed;
        LastRewardMessage = string.IsNullOrEmpty(data.lastRewardMessage) ? null : data.lastRewardMessage;
        _scorePending = data.scorePending;

        foreach (var save in data.milestones)
        {
            var milestone = new MilestoneState(save.xp, Bonus(save.bonus)) { Claimed = save.claimed };
            if (save.hasCardOptions) Cards(save.cardOptions, milestone.cardOptions = new List<CardSO>());
            if (save.hasPerkOptions) Passives(save.perkOptions, milestone.perkOptions = new List<HeroPassiveSO>());
            _milestones.Add(milestone);
        }

        Passives(data.playerOwnPassives, _playerOwnPassives);
        Passives(data.playerExtraPassives, _playerExtraPassives);
        _rewardAttack = data.rewardAttack;
        _playerExtraStartingCards = data.playerExtraStartingCards;
        if (data.playerStartingMinions != null) Cards(data.playerStartingMinions, _playerStartingMinions);

        Coins =GauntletConfigSO.EvenCoins(data.coins);
        CoinsOwed = GauntletConfigSO.EvenCoins(data.coinsOwed);
        if (data.shopItems != null && data.shopItems.Count > 0)
        {
            _shopItems = new List<ShopItem>();
            foreach (var save in data.shopItems)
            {
                var item = Enum<ShopItemKind>(save.kind) == ShopItemKind.Card
                    ? ShopItem.ForCard(Card(save.card), GauntletConfigSO.EvenCoins(save.price), GauntletConfigSO.EvenCoins(save.fullPrice))
                    : ShopItem.ForBonus(Required(save.bonus), GauntletConfigSO.EvenCoins(save.price), GauntletConfigSO.EvenCoins(save.fullPrice));
                item.Sold = save.sold;
                _shopItems.Add(item);
            }
        }
        if (data.shopBonuses != null)
            foreach (var key in data.shopBonuses) _shopBonuses.Add(Required(key));

        int ShopIndex(int index)
        {
            if (index < 0 || index >= _shopBonuses.Count) throw new SaveMismatchException($"shop pick {index} out of range");
            return index;
        }
        if (data.shopPicksOwed != null)
            foreach (var index in data.shopPicksOwed) _shopPicksOwed.Add(ShopIndex(index));
        ActiveShopPick = data.hasActiveShopPick ? ShopIndex(data.activeShopPick) : -1;

        if (data.hasSnapshot)
        {
            _snapshot = new HeroSnapshot
            {
                health = data.snapshot.health,
                maxHealth = data.snapshot.maxHealth,
                attack = data.snapshot.attack,
                appliedAttackBonus = data.snapshot.appliedAttackBonus,
            };
            foreach (var counter in data.snapshot.counters)
                if (!string.IsNullOrEmpty(counter.key)) _snapshot.counters[counter.key] = counter.value;
        }

        foreach (var save in data.enemies)
        {
            // A missing or since-removed weather just means a clear sky: not worth discarding the run over.
            var enemy = new EnemyRoll
            {
                hero = HeroOf(save.hero),
                startingMinion = Card(save.startingMinion),
                weather = WeatherDatabaseSO.Load().GetByName(save.weather),
                mirror = save.mirror,
            };
            Cards(save.deck, enemy.deck);
            foreach (var key in save.bonuses) enemy.bonuses.Add(Required(key));
            Passives(save.ownPassives, enemy.ownPassives);
            Passives(save.extraPassives, enemy.extraPassives);
            _enemies.Add(enemy);
        }

        // A run whose hero is picked was rolled against this many encounters; a config that has since
        // changed the count can't carry it on.
        if (Hero != null && _enemies.Count != Config.encounters.Count)
            throw new SaveMismatchException($"{_enemies.Count} enemies saved for {Config.encounters.Count} encounters");

        _results = data.hasResults ? data.results : null;
        if (Location == RunLocation.Results && _results == null) Location = RunLocation.Draft;
        if (_results != null && _results.takenRows == null) _results.takenRows = new List<TakenRowSave>();

        if (data.battles != null) _battles.AddRange(data.battles);
        _currentBattleRestarts = data.currentBattleRestarts;

        ReadLevels(data, Required, Passive);

        // The enemy the next battle is against, for the Draft preview and the fight.
        if (Outcome == RunOutcome.InProgress && Hero != null && CurrentEncounter != null)
            LoadEnemy(_enemies[EncounterIndex]);
    }

    // ---------------------------------------------------------------- Internals

    private static void Capture(MinionController hero)
    {
        if (hero == null || hero.modal == null) return;

        var snapshot = new HeroSnapshot
        {
            maxHealth = Mathf.Max(1, hero.modal.defHealth),
            health = hero.modal.health,
            attack = hero.modal.attack,
        };

        var runtime = HeroRuntime.For(hero);
        if (runtime != null)
        {
            snapshot.appliedAttackBonus = runtime.appliedAttackBonus;
            foreach (var pair in runtime.Counters) snapshot.counters[pair.Key] = pair.Value;
        }

        _snapshot = snapshot;
    }

    private static void HealSnapshot()
    {
        if (_snapshot == null) return;

        int heal = Config.healAfterWin + Mathf.RoundToInt(_snapshot.maxHealth * Config.healAfterWinPercent);
        _snapshot.health = Mathf.Clamp(_snapshot.health + heal, 1, _snapshot.maxHealth);
    }

    private static List<CardSO> BaseCardPool() => CardPool(upgraded: false);

    private static List<CardSO> UpgradedCardPool() => CardPool(upgraded: true);

    private static List<CardSO> CardPool(bool upgraded)
    {
        var all = DeckDatabase.Instance != null
            ? DeckDatabase.Instance.AllCards
            : new List<CardSO>(Resources.LoadAll<CardSO>("Cards"));

        var pool = new List<CardSO>(all.Count);
        foreach (var card in all)
            if (card != null && card.isUpgraded == upgraded && !(card is HeroSO)) pool.Add(card);
        return pool;
    }

    /// <summary>
    /// A random deck of <paramref name="size"/> out of <paramref name="all"/>, shaped like
    /// SaveManager.GenerateRandomDeck: <paramref name="curve"/> (authored for a
    /// <paramref name="curveSize"/>-card deck) scaled to the size, then padded at random. Without
    /// <paramref name="allowDuplicates"/>, a card repeats only once the pool runs out.
    /// </summary>
    private static List<CardSO> GenerateEnemyDeck(int size, List<CardSO> all, (int[] costs, int count)[] curve,
        int curveSize, bool allowDuplicates)
    {
        var pool = new List<CardSO>(all);
        var deck = new List<CardSO>(size);
        float scale = size / (float)curveSize;

        foreach (var tier in curve)
        {
            int want = Mathf.RoundToInt(tier.count * scale);
            var tierCards = pool.FindAll(c => System.Array.IndexOf(tier.costs, c.cost) >= 0);
            while (want > 0 && deck.Count < size && tierCards.Count > 0)
            {
                int index = Rng.Range(0, tierCards.Count);
                CardSO card = tierCards[index];
                deck.Add(card);
                want--;

                if (allowDuplicates) continue;
                tierCards.RemoveAt(index);
                pool.Remove(card);
            }
        }

        while (deck.Count < size && all.Count > 0)
        {
            if (!allowDuplicates && pool.Count > 0)
            {
                int index = Rng.Range(0, pool.Count);
                deck.Add(pool[index]);
                pool.RemoveAt(index);
            }
            else
            {
                deck.Add(all[Rng.Range(0, all.Count)]);
            }
        }

        return deck;
    }

    private static List<T> TakeRandom<T>(List<T> pool, int count, bool distinct)
    {
        var result = new List<T>(count);
        if (pool.Count == 0) return result;

        if (distinct)
        {
            var copy = new List<T>(pool);
            Shuffle(copy);
            for (int i = 0; i < count && i < copy.Count; i++) result.Add(copy[i]);
        }
        else
        {
            for (int i = 0; i < count; i++) result.Add(pool[Rng.Range(0, pool.Count)]);
        }
        return result;
    }

    /// <summary>
    /// Up to <paramref name="count"/> distinct entries of <paramref name="pool"/>, each draw picking among
    /// those left in proportion to <paramref name="weight"/> (at least 1).
    /// </summary>
    private static List<T> TakeWeighted<T>(List<T> pool, int count, System.Func<T, int> weight)
    {
        var result = new List<T>(count);
        var left = new List<T>(pool);

        while (result.Count < count && left.Count > 0)
        {
            int total = 0;
            foreach (var item in left) total += Mathf.Max(1, weight(item));

            int roll = Rng.Range(0, total);
            int at = 0;
            for (; at < left.Count - 1; at++)
            {
                roll -= Mathf.Max(1, weight(left[at]));
                if (roll < 0) break;
            }

            result.Add(left[at]);
            left.RemoveAt(at);
        }
        return result;
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Rng.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
