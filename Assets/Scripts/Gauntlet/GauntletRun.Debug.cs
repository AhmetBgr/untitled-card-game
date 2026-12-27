#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only debug hooks for the Forged in Battle run, driven by the Debug Tools window
/// (Tools > Debug Tools). Nothing here ships: the whole file is compiled out of builds.
///
/// Two halves:
/// - <see cref="DebugStartAt"/> builds a run at a chosen point (hero, battles won, start or end of the battle, XP, health,
///   deck, perks, bonuses) through the run's own setup code, then saves it like any other run.
/// - The live helpers (<see cref="DebugAddCoins"/> etc.) poke the run in memory and save it.
///
/// A start requested from Edit Mode is handed over through <see cref="SessionState"/> and applied in
/// <see cref="ApplyPendingDebugStart"/>, BEFORE the first scene loads: the agents read the run's hero
/// and deck in Awake, so the run has to exist by then for a start straight into a battle to deal the
/// right decks.
/// </summary>
public static partial class GauntletRun
{
    /// <summary>
    /// Where a run with <see cref="DebugStart.wins"/> battles won starts. BattleStart: the start of the next
    /// battle (the draft panel before the first one, as a real run). BattleEnd: the end-of-match screen of
    /// the last battle won, with no fight: the win is booked the way a real one is and the run reopened
    /// from its save, as quitting on that screen and coming back does. After the final battle that is the
    /// run's result, with no rewards, as in a real run. BattleEndLost: the same for the next battle, lost
    /// instead: the defeat that ends the run.
    /// </summary>
    public enum DebugStartPoint
    {
        BattleStart,
        [InspectorName("Battle End (Victory)")] BattleEnd,
        [InspectorName("Battle End (Defeat)")] BattleEndLost,
    }

    /// <summary>A run to start at a given point. Assets are referenced by path so it survives the trip into Play Mode.</summary>
    [Serializable]
    public class DebugStart
    {
        public string heroPath;
        [Tooltip("Battles already won. BattleStart opens the next one; BattleEnd the end of the last one won; BattleEndLost the end of the next one, lost.")]
        public int wins;
        public int xp;
        [Tooltip("The hero's level, from 1. Above 1 the run's XP is raised to that level if it is short of it.")]
        public int level = 1;
        [Tooltip("The level-ups below that level still owe their rewards (picked on the rewards panel or the " +
                 "draft) instead of being skipped.")]
        public bool oweLevelRewards;
        public int health = -1;        // -1 = full
        public int randomBaseCards = -1;     // -1 = the config's initial deck size
        public int randomUpgradedCards;
        public List<string> deckPaths = new List<string>();     // added on top of the random cards
        public List<string> perkPaths = new List<string>();
        public List<string> bonusPaths = new List<string>();
        public DebugStartPoint point = DebugStartPoint.BattleStart;
    }

    /// <summary>
    /// The start of the first battle is the draft panel, as in a real run; any other battle start opens on
    /// the fight.
    /// </summary>
    public static bool DebugStartsInDraft(int wins, DebugStartPoint point) =>
        point == DebugStartPoint.BattleStart && wins <= 0;

    public const string PendingDebugStartKey = "GauntletRun.PendingDebugStart";

    // ---------------------------------------------------------------- Start at a point

    /// <summary>
    /// Replaces any run with one set up as <paramref name="start"/> describes, and saves it. Returns a
    /// line describing what was built, or an error. Does not load a scene.
    /// </summary>
    public static string DebugStartAt(DebugStart start)
    {
        if (start == null) return "No start given.";

        StartNew();

        var hero = Load<HeroSO>(start.heroPath);
        if (hero == null)
        {
            var heroes = Resources.LoadAll<HeroSO>("Heroes");
            var pool = new List<HeroSO>();
            var tutorial = Resources.LoadAll<HeroSO>(HeroDatabase.TutorialHeroesFolder);
            foreach (var h in heroes) if (Array.IndexOf(tutorial, h) < 0) pool.Add(h);
            hero = pool.Count > 0 ? pool[UnityEngine.Random.Range(0, pool.Count)] : null;
        }
        if (hero == null) return "No hero found.";
        SetHero(hero);

        // Deck: random cards first, then the hand-picked ones. The opening draft is then done.
        _deck.Clear();
        int baseCount = start.randomBaseCards < 0 ? Config.initialDeckSize : start.randomBaseCards;
        _deck.AddRange(TakeRandom(BaseCardPool(), baseCount, distinct: !Config.allowDuplicates));
        _deck.AddRange(TakeRandom(UpgradedCardPool(), Mathf.Max(0, start.randomUpgradedCards), distinct: !Config.allowDuplicates));
        foreach (var path in start.deckPaths)
        {
            var card = Load<CardSO>(path);
            if (card != null) _deck.Add(card);
        }
        PendingPicks = PicksThisStep = 0;

        // BattleEnd books the last battle won as won below, which brings the count back up to start.wins.
        int fightIndex = start.point == DebugStartPoint.BattleEnd ? start.wins - 1 : start.wins;
        EncounterIndex = Mathf.Clamp(fightIndex, 0, Mathf.Max(0, Config.encounters.Count - 1));
        Xp = Mathf.Max(0, start.xp);
        _xpShown = Xp;
        _milestonesRevealed = EncounterIndex > 0 || Xp > 0;
        if (start.level > 1) ApplyDebugLevel(start.level, start.oweLevelRewards, keepXpWithinLevel: true);

        // Health is carried in the snapshot. A real run only has one after its first win; made up front
        // here so the requested health, and health bonuses applied below, have somewhere to land.
        int maxHealth = Mathf.Max(1, hero.health);
        int health = start.health < 0 ? maxHealth : Mathf.Clamp(start.health, 1, maxHealth);
        _snapshot = new HeroSnapshot { maxHealth = maxHealth, health = health, attack = hero.attack };

        foreach (var path in start.perkPaths) DebugAddPerkInternal(Load<HeroPassiveSO>(path));
        foreach (var path in start.bonusPaths) DebugApplyBonusInternal(Load<BonusSO>(path));

        Location = RunLocation.Draft;
        _shopItems = null;
        Persist();

        string where;
        if (start.point == DebugStartPoint.BattleEnd)
        {
            // Won on paper, booked as a real win is (WinBattle: coins, cards owed, heal, the saved
            // end-of-match screen), then read back from the save the way a run quit on that screen is.
            // The Game scene then opens straight onto the restored panel; no match is set up.
            int won = EncounterIndex + 1;
            WinBattle(null, DebugBattleStats(won: true, health));
            if (!TryResume(out _)) return "The won battle could not be read back from the run save.";
            where = Outcome == RunOutcome.Won
                ? "on the run's result (final battle won)"
                : $"on the end-of-match screen of battle {won}";
        }
        else if (start.point == DebugStartPoint.BattleEndLost)
        {
            // The same way, booked as a real loss is.
            LoseBattle(DebugBattleStats(won: false, 0));
            if (!TryResume(out _)) return "The lost battle could not be read back from the run save.";
            where = $"on the end-of-match screen of battle {EncounterIndex + 1}, lost";
        }
        else if (DebugStartsInDraft(EncounterIndex, start.point))
        {
            where = "on the draft panel";
        }
        else
        {
            BeginBattle();
            where = $"at the start of battle {EncounterIndex + 1}";
        }

        CoinsChanged?.Invoke(Coins);
        TryGetCarriedStats(out int hp, out int maxHp, out _);
        return $"Run started: {Hero.cardName}, {_deck.Count} cards, {Coins} coins (+{CoinsOwed} owed), {Xp} XP, " +
               $"{hp}/{maxHp} HP, {where}.";
    }

    /// <summary>
    /// The stats a battle decided without being fought is booked with: no kills, no cards played, the hero
    /// ending on <paramref name="heroHp"/>, scored by the project's score config like a real match.
    /// </summary>
    private static MatchStats DebugBattleStats(bool won, int heroHp)
    {
        var stats = new MatchStats { won = won, playerTurns = 1, heroFinalHp = heroHp, heroMinHp = heroHp };
        var guids = AssetDatabase.FindAssets("t:" + nameof(ScoreConfig));
        var config = guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<ScoreConfig>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        stats.ComputeScore(config != null ? config : ScriptableObject.CreateInstance<ScoreConfig>());
        return stats;
    }

    /// <summary>Starts a run as <see cref="DebugStartAt"/> does and loads the Game scene for it, from a game already running.</summary>
    public static string DebugStartAndLoad(DebugStart start)
    {
        string result = DebugStartAt(start);
        LoadScene(Config != null ? Config.gameSceneName : "Game");
        return result;
    }

    /// <summary>Hands a start to the next Play Mode session. Applied before its first scene loads.</summary>
    public static void QueueDebugStart(DebugStart start) =>
        SessionState.SetString(PendingDebugStartKey, JsonUtility.ToJson(start));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyPendingDebugStart()
    {
        string json = SessionState.GetString(PendingDebugStartKey, null);
        if (string.IsNullOrEmpty(json)) return;
        SessionState.EraseString(PendingDebugStartKey);

        var start = JsonUtility.FromJson<DebugStart>(json);
        Debug.Log("[Debug Tools] " + DebugStartAt(start));
    }

    // ---------------------------------------------------------------- Live run

    public static void DebugAddCoins(int amount)
    {
        if (!IsActive) return;
        Coins = Mathf.Max(0, Coins + amount);
        Persist();
        CoinsChanged?.Invoke(Coins);
    }

    public static void DebugSetCoins(int amount)
    {
        if (!IsActive) return;
        Coins = Mathf.Max(0, amount);
        Persist();
        CoinsChanged?.Invoke(Coins);
    }

    public static void DebugAddXp(int amount) => DebugSetXp(Xp + amount);

    /// <summary>
    /// Sets the run's XP. Level-ups it reaches are owed, as if the XP had been won: the rewards panel or
    /// the draft offers them. Refused while a level-up's pick is open.
    /// </summary>
    public static void DebugSetXp(int xp)
    {
        if (!IsActive || DebugLevelPickOpen) return;
        Xp = Mathf.Max(0, xp);
        _xpShown = Xp;
        UnclaimLevelsAbove(CurrentLevel);
        Persist();
        DebugRefreshProgressViews();
    }

    /// <summary>
    /// Puts the hero at <paramref name="level"/>: the XP becomes that level's threshold, the level-ups below
    /// it are skipped (claimed, no reward) -- or still owed when <paramref name="oweRewards"/> -- and the
    /// ones above are unclaimed again. Refused while a level-up's pick is open.
    /// </summary>
    public static void DebugSetLevel(int level, bool oweRewards)
    {
        if (!IsActive || DebugLevelPickOpen) return;
        ApplyDebugLevel(level, oweRewards, keepXpWithinLevel: false);
        Persist();
        DebugRefreshProgressViews();
    }

    /// <summary>A level-up's pick (or a pick its bonus handed over) is open: the levels can't be moved under it.</summary>
    public static bool DebugLevelPickOpen => ActiveLevel >= 0 && PickOpen;

    private static void ApplyDebugLevel(int level, bool oweRewards, bool keepXpWithinLevel)
    {
        level = Mathf.Clamp(level, 1, MaxLevel);
        int floor = LevelThreshold(level);
        int ceiling = level < MaxLevel ? LevelThreshold(level + 1) : int.MaxValue;
        if (!keepXpWithinLevel || Xp < floor || Xp >= ceiling) Xp = floor;
        _xpShown = Xp;

        for (int i = 0; i < _levels.Count; i++)
        {
            var l = _levels[i];
            if (l.Number <= level)
            {
                if (!oweRewards) l.Claimed = true;
            }
            else ResetLevel(l);
        }
    }

    /// <summary>The level-ups past <paramref name="level"/> can be reached again. What they gave stays given.</summary>
    private static void UnclaimLevelsAbove(int level)
    {
        foreach (var l in _levels)
            if (l.Number > level) ResetLevel(l);
    }

    private static void ResetLevel(LevelState level)
    {
        string gem = LevelGem(_levels.IndexOf(level));
        _brokenGems.Remove(gem);
        _gemPerks.Remove(gem);
        level.Claimed = false;
        level.TakenBonus = null;
        level.TakenPerk = null;
        level.bonusOptions = null;
        level.perkOptions = null;
    }

    /// <summary>
    /// Brings what is on screen up to a debug change of XP or level: the level bars, the rewards panel's
    /// level-up rows, and the draft, which then asks for any level-up now owed.
    /// </summary>
    private static void DebugRefreshProgressViews()
    {
        foreach (var track in UnityEngine.Object.FindObjectsByType<LevelTrack>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            track.ShowDriven(Xp);

        var rewards = BattleRewardsPanel.Resolve();
        if (rewards != null && rewards.isActiveAndEnabled) rewards.DebugRefreshLevels();

        // Only between picks: one already open takes the draft on to the next step by itself once taken.
        if (GameOverDraft.Active && !PickOpen)
        {
            var draft = GameOverDraft.Resolve();
            if (draft != null) draft.Refresh();
        }
    }

    /// <summary>Sets the health the hero starts the next battle with (makes the carried snapshot if there is none).</summary>
    public static void DebugSetCarriedHealth(int health)
    {
        if (!IsActive || Hero == null) return;
        if (_snapshot == null)
            _snapshot = new HeroSnapshot { maxHealth = Mathf.Max(1, Hero.health), health = Hero.health, attack = Hero.attack };
        _snapshot.health = Mathf.Clamp(health, 1, _snapshot.maxHealth);
        Persist();
    }

    public static void DebugAddPerk(HeroPassiveSO passive)
    {
        if (!IsActive) return;
        DebugAddPerkInternal(passive);
        Persist();
    }

    /// <summary>Gives the player a bonus as if bought: applied now, or its pick owed on the rewards list.</summary>
    public static string DebugApplyBonus(BonusSO bonus)
    {
        if (!IsActive) return null;
        string did = DebugApplyBonusInternal(bonus);
        Persist();
        ShopChanged?.Invoke();
        return did;
    }

    public static void DebugAddCard(CardSO card)
    {
        if (!IsActive || card == null) return;
        _deck.Add(card);
        Persist();
    }

    public static void DebugRemoveCard(CardSO card)
    {
        if (!IsActive || card == null) return;
        _deck.Remove(card);
        Persist();
    }

    /// <summary>Throws the shop's shelf away so the next look restocks it.</summary>
    public static void DebugRestockShop()
    {
        if (!IsActive) return;
        _shopItems = null;
        Persist();
        ShopChanged?.Invoke();
    }

    /// <summary>Makes the next battle encounter <paramref name="index"/> (0-based). Takes effect from the draft.</summary>
    public static void DebugSetEncounter(int index)
    {
        if (!IsActive || Config == null) return;
        EncounterIndex = Mathf.Clamp(index, 0, Config.encounters.Count - 1);
        ClearEnemy();
        Persist();
    }

    /// <summary>One line per fact about the run in memory, for the window to show.</summary>
    public static string DebugSummary()
    {
        if (!IsActive) return "No run in memory.";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Hero: {(Hero != null ? Hero.cardName : "(not picked)")}   Location: {Location}   Outcome: {Outcome}");
        sb.AppendLine($"Battle: {EncounterIndex + 1}/{(Config != null ? Config.encounters.Count : 0)}   " +
                      $"Coins: {Coins} (+{CoinsOwed} owed)   XP: {Xp}");
        if (UsesLevels && _levels.Count > 0)
        {
            int owed = 0;
            foreach (var l in _levels) if (l.Reached && !l.Claimed) owed++;
            sb.AppendLine($"Level: {CurrentLevel}/{MaxLevel}   Level-ups owed: {owed}" +
                          (ActiveLevel >= 0 ? $"   Pick open: level {_levels[ActiveLevel].Number}" : ""));
        }
        if (TryGetCarriedStats(out int hp, out int max, out int atk))
            sb.AppendLine($"Hero stats: {hp}/{max} HP, {atk} ATK");
        sb.AppendLine($"Deck: {_deck.Count} cards   Picks owed: {PendingPicks}   Battle cards owed: {BattleCardsOwed}");

        var perks = PlayerPassives;
        sb.Append("Perks: ");
        sb.Append(perks.Count == 0 ? "none" : string.Join(", ", perks.ConvertAll(p => p != null ? p.passiveName + (p.isForged ? "+" : "") : "?")));
        if (EnemyHero != null) sb.Append($"\nEnemy: {EnemyHero.cardName}");
        return sb.ToString();
    }

    // ---------------------------------------------------------------- Helpers

    private static void DebugAddPerkInternal(HeroPassiveSO passive)
    {
        if (passive == null) return;
        if (_playerOwnPassives.Contains(passive) || _playerExtraPassives.Contains(passive)) return;
        _playerExtraPassives.Add(passive);
    }

    private static string DebugApplyBonusInternal(BonusSO bonus)
    {
        if (bonus == null || !bonus.ForPlayer) return null;

        // Held the way a bought bonus is, so per-battle effects (Starting Mana, Stronger Minions) see it
        // and it is listed with the hero's bonuses.
        _shopBonuses.Add(bonus);
        if (bonus.OwesPick)
        {
            _shopPicksOwed.Add(_shopBonuses.Count - 1);
            return bonus.DisplayName + " (pick owed on the rewards list)";
        }
        return ApplyInstantBonus(bonus, ShopGem(_shopBonuses.Count - 1));
    }

    private static T Load<T>(string path) where T : UnityEngine.Object =>
        string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
}
#endif
