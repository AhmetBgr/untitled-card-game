using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One window for the debug shortcuts scattered over menus and inspectors, plus the ones that had no home:
///
/// - Save: wipe the save (with or without the tutorial), re-arm the tutorial, inspect / delete the
///   Forged in Battle run save. Reuses SaveManagerEditor and GauntletSaveEditorTools, so behaviour matches
///   the existing menu items exactly.
/// - Gauntlet: start a run at any point (hero, battles won, XP, health, deck, perks, bonuses), at the
///   start of a battle (the draft panel for the first one) or at its end (won, on its rewards, or lost); poke a
///   live run (coins, XP, health, perks, bonuses, cards, shop, next encounter); and win or lose the fight
///   in progress.
///   See GauntletRun.Debug.cs.
/// - Battle: win, lose, mana, cards, damage and healing for a match in progress.
/// - Scenes: open any build scene, or play from it without changing what is open.
///
/// Open with Tools > Debug Tools.
/// </summary>
public class DebugToolsWindow : EditorWindow
{
    private enum Tab { Save, Gauntlet, Battle, Scenes }

    private static readonly string[] TabNames = { "Save", "Gauntlet", "Battle", "Scenes" };

    [SerializeField] private Tab _tab = Tab.Gauntlet;
    [SerializeField] private Vector2 _scroll;

    // Gauntlet: start-at form
    [SerializeField] private int _heroIndex;          // 0 = random
    [SerializeField] private int _wins;
    [SerializeField] private int _xp;
    [SerializeField] private int _level = 1;
    [SerializeField] private bool _oweLevelRewards;
    [SerializeField] private bool _fullHealth = true;
    [SerializeField] private int _health = 10;
    [SerializeField] private bool _defaultDeckSize = true;
    [SerializeField] private int _randomBaseCards = 5;
    [SerializeField] private int _randomUpgradedCards;
    [SerializeField] private List<CardSO> _extraCards = new List<CardSO>();
    [SerializeField] private List<HeroPassiveSO> _startPerks = new List<HeroPassiveSO>();
    [SerializeField] private List<BonusSO> _startBonuses = new List<BonusSO>();
    [SerializeField] private bool _showPerks;
    [SerializeField] private bool _showBonuses;
    [SerializeField] private GauntletRun.DebugStartPoint _startPoint = GauntletRun.DebugStartPoint.BattleStart;

    // Gauntlet: live run
    [SerializeField] private int _liveCoins = 100;
    [SerializeField] private int _liveXp;
    [SerializeField] private int _liveLevel = 1;
    [SerializeField] private bool _liveOweLevelRewards;
    [SerializeField] private int _liveHealth = 10;
    [SerializeField] private int _livePerkIndex;
    [SerializeField] private int _liveBonusIndex;
    [SerializeField] private CardSO _liveCard;
    [SerializeField] private int _liveEncounter;

    // Battle
    [SerializeField] private CardSO _handCard;
    [SerializeField] private int _damage = 5;

    private List<HeroSO> _heroes;
    private List<HeroPassiveSO> _passives;
    private List<BonusSO> _bonuses;
    private GauntletConfigSO _config;

    [MenuItem("Tools/Debug Tools")]
    public static void Open() => GetWindow<DebugToolsWindow>("Debug Tools").minSize = new Vector2(380, 420);

    private void OnEnable() => LoadAssets();
    private void OnFocus() => LoadAssets();

    // Live values (coins, HP, mana) change while playing.
    private void OnInspectorUpdate()
    {
        if (Application.isPlaying) Repaint();
    }

    private void LoadAssets()
    {
        _heroes = FindAssets<HeroSO>("Assets/Resources/Heroes", p => !p.Contains("/Other/"));
        _heroes.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        _passives = FindAssets<HeroPassiveSO>("Assets/Resources/Heroes/Passives", null);
        _passives.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        _bonuses = FindAssets<BonusSO>("Assets/Resources/" + BonusSO.ResourceFolder, null);
        _bonuses.RemoveAll(b => !b.ForPlayer);
        _bonuses.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        _config = GauntletConfigSO.Load();
    }

    private static List<T> FindAssets<T>(string folder, System.Func<string, bool> pathFilter) where T : Object
    {
        var list = new List<T>();
        if (!AssetDatabase.IsValidFolder(folder)) return list;
        foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (pathFilter != null && !pathFilter(path)) continue;
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) list.Add(asset);
        }
        return list;
    }

    private void OnGUI()
    {
        _tab = (Tab)GUILayout.Toolbar((int)_tab, TabNames);
        EditorGUILayout.Space(4);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        switch (_tab)
        {
            case Tab.Save: DrawSave(); break;
            case Tab.Gauntlet: DrawGauntlet(); break;
            case Tab.Battle: DrawBattle(); break;
            case Tab.Scenes: DrawScenes(); break;
        }
        EditorGUILayout.EndScrollView();
    }

    // ================================================================ Save

    private void DrawSave()
    {
        Header("Game Save");
        var saveManager = SaveManagerEditor.Resolve();
        if (saveManager == null)
        {
            EditorGUILayout.HelpBox("No SaveManager found (scene or prefab).", MessageType.Warning);
        }
        else
        {
            string path = saveManager.SaveFilePath;
            EditorGUILayout.HelpBox((File.Exists(path) ? "Save file:\n" : "No save file yet:\n") + path, MessageType.None);

            if (GUILayout.Button("Clear Save Data")) SaveManagerEditor.Clear(saveManager, markTutorialCompleted: false);
            if (GUILayout.Button("Clear Save Data (Tutorial Completed)")) SaveManagerEditor.Clear(saveManager, markTutorialCompleted: true);
            if (GUILayout.Button("Replay Tutorial")) SaveManagerEditor.ReplayTutorial(saveManager);
            if (GUILayout.Button("Reveal Save Folder")) EditorUtility.RevealInFinder(path);
        }

        EditorGUILayout.Space();
        Header("Forged in Battle Run Save");
        var data = GauntletSaveStore.Has() ? GauntletSaveStore.Load() : null;
        if (data == null)
        {
            EditorGUILayout.HelpBox(GauntletSaveStore.Has() ? "A run is saved but could not be read." : "No run saved.", MessageType.None);
        }
        else
        {
            EditorGUILayout.HelpBox(
                $"Hero: {(string.IsNullOrEmpty(data.hero) ? "(not picked)" : data.hero)}   At: {data.location}" +
                (string.IsNullOrEmpty(data.outcome) ? "" : $"   Outcome: {data.outcome}") +
                $"\nNext battle: {data.encounterIndex + 1}   Coins: {data.coins}   XP: {data.xp}   Deck: {data.deck.Count} cards", MessageType.None);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Log")) GauntletSaveEditorTools.LogRunSave();
            if (GUILayout.Button("Delete")) GauntletSaveEditorTools.DeleteRunSave();
            if (GUILayout.Button("Reveal")) GauntletSaveEditorTools.RevealRunSave();
        }

        EditorGUILayout.Space();
        Header("PlayerPrefs");
        if (GUILayout.Button("Delete All PlayerPrefs") &&
            EditorUtility.DisplayDialog("Delete all PlayerPrefs?",
                "Removes every PlayerPrefs key for this project (settings such as volume and resolution included). " +
                "The save file and the run save are not touched.\n\nThis cannot be undone.", "Delete", "Cancel"))
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            Debug.Log("[Debug Tools] All PlayerPrefs deleted.");
        }
    }

    // ================================================================ Gauntlet

    private void DrawGauntlet()
    {
        if (_config == null)
        {
            EditorGUILayout.HelpBox("No GauntletConfigSO found under Assets/Resources/Gauntlet.", MessageType.Error);
            return;
        }

        DrawStartAt();
        EditorGUILayout.Space(8);
        DrawLiveRun();
    }

    private void DrawStartAt()
    {
        Header("Start Run At");

        var heroNames = new List<string> { "Random" };
        foreach (var h in _heroes) heroNames.Add($"{h.cardName}  ({h.name})");
        _heroIndex = Mathf.Clamp(EditorGUILayout.Popup("Hero", _heroIndex, heroNames.ToArray()), 0, heroNames.Count - 1);
        HeroSO hero = _heroIndex > 0 ? _heroes[_heroIndex - 1] : null;

        int encounters = Mathf.Max(1, _config.encounters.Count);
        _wins = EditorGUILayout.IntSlider("Battles Won", _wins, 0, encounters);
        _startPoint = (GauntletRun.DebugStartPoint)EditorGUILayout.EnumPopup("Start at", _startPoint);
        bool validStart = DescribeStart(encounters, out string opensOn);
        if (validStart)
            EditorGUILayout.LabelField(" ", "Opens on " + opensOn, EditorStyles.miniLabel);
        else
            EditorGUILayout.HelpBox(opensOn, MessageType.Error);

        _xp = Mathf.Max(0, EditorGUILayout.IntField("XP", _xp));
        if (_config.progression == RunProgression.Levels && _config.levelProgression != null)
        {
            var thresholds = _config.levelProgression.Thresholds();
            int maxLevel = thresholds.Count + 1;
            _level = EditorGUILayout.IntSlider("Hero Level", Mathf.Clamp(_level, 1, maxLevel), 1, maxLevel);
            if (_level > 1)
            {
                _oweLevelRewards = EditorGUILayout.ToggleLeft("Owe the rewards of the level-ups below it", _oweLevelRewards);
                EditorGUILayout.LabelField(" ", $"Level {_level} starts at {thresholds[_level - 2]} XP; XP below that is raised to it.",
                    EditorStyles.miniLabel);
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            _fullHealth = EditorGUILayout.ToggleLeft("Full health", _fullHealth, GUILayout.Width(170));
            int max = hero != null ? Mathf.Max(1, hero.health) : 30;
            using (new EditorGUI.DisabledScope(_fullHealth)) _health = EditorGUILayout.IntSlider(_health, 1, max);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            _defaultDeckSize = EditorGUILayout.ToggleLeft($"Random base cards ({_config.initialDeckSize})", _defaultDeckSize, GUILayout.Width(170));
            using (new EditorGUI.DisabledScope(_defaultDeckSize)) _randomBaseCards = Mathf.Max(0, EditorGUILayout.IntField(_randomBaseCards));
        }
        _randomUpgradedCards = Mathf.Max(0, EditorGUILayout.IntField("Random upgraded cards", _randomUpgradedCards));
        DrawObjectList("Extra cards", _extraCards);

        _showPerks = EditorGUILayout.Foldout(_showPerks, $"Perks ({_startPerks.Count} picked)", true);
        if (_showPerks) DrawToggleList(_passives, _startPerks, p => p.passiveName + (p.isForged ? " (forged)" : "") + $"  [{p.name}]");

        _showBonuses = EditorGUILayout.Foldout(_showBonuses, $"Bonuses ({_startBonuses.Count} picked)", true);
        if (_showBonuses) DrawToggleList(_bonuses, _startBonuses, b => $"{b.DisplayName}  [{b.name}]");

        EditorGUILayout.Space(2);
        var style = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fixedHeight = 28 };
        using (new EditorGUI.DisabledScope(!validStart))
            if (GUILayout.Button(Application.isPlaying ? "Start Run (replaces the current one)" : "Start Run (enters Play Mode)", style))
                StartRun(hero);

        EditorGUILayout.HelpBox("Replaces any saved run. Battle End opens straight on the end-of-match screen of the " +
                                "last battle won (Victory) or of the next one, lost (Defeat), the way a run quit there comes back (no fight; no kills or " +
                                "cards played in its stats). Picks owed by bonuses (New Perk, Upgraded Cards, " +
                                "Duplicate Card) open in the draft, or with the rewards.", MessageType.None);
    }

    /// <summary>
    /// What the start form opens on, as a line for the window; false, with the reason instead, when the
    /// combination has no such point (the end of a battle before any is won, the start of one after the last).
    /// </summary>
    private bool DescribeStart(int encounters, out string text)
    {
        string Label(int index) => index >= 0 && index < _config.encounters.Count ? _config.encounters[index].label : "";
        string shop = _wins >= _config.shopUnlockAfterWins ? "shop open" : $"shop opens after {_config.shopUnlockAfterWins} wins";

        if (_startPoint == GauntletRun.DebugStartPoint.BattleEndLost)
        {
            if (_wins >= encounters)
            {
                text = "Every battle is already won: there is none left to lose. Lower Battles Won.";
                return false;
            }
            text = $"the end of battle {_wins + 1}/{encounters} ({Label(_wins)}), lost: the end of the run";
            return true;
        }

        if (_startPoint == GauntletRun.DebugStartPoint.BattleStart)
        {
            if (_wins >= encounters)
            {
                text = "Every battle is already won: there is no next battle to start. Use Battle End (Victory) for the run's result.";
                return false;
            }
            text = GauntletRun.DebugStartsInDraft(_wins, _startPoint)
                ? $"the draft panel, before battle 1/{encounters}"
                : $"the start of battle {_wins + 1}/{encounters} ({Label(_wins)}), {shop}";
            return true;
        }

        if (_wins <= 0)
        {
            text = "No battle is won yet, so there is no battle end to open on. Set Battles Won to 1 or more.";
            return false;
        }
        text = _wins >= encounters
            ? $"the end of the final battle, won: the run's result (no rewards after the final battle, as in a real run)"
            : $"the end of battle {_wins}/{encounters} ({Label(_wins - 1)}), won, with its rewards; {shop}";
        return true;
    }

    private void StartRun(HeroSO hero)
    {
        var start = new GauntletRun.DebugStart
        {
            heroPath = hero != null ? AssetDatabase.GetAssetPath(hero) : null,
            wins = _wins,
            xp = _xp,
            level = _level,
            oweLevelRewards = _oweLevelRewards,
            health = _fullHealth ? -1 : _health,
            randomBaseCards = _defaultDeckSize ? -1 : _randomBaseCards,
            randomUpgradedCards = _randomUpgradedCards,
            point = _startPoint,
        };
        foreach (var c in _extraCards) if (c != null) start.deckPaths.Add(AssetDatabase.GetAssetPath(c));
        foreach (var p in _startPerks) if (p != null) start.perkPaths.Add(AssetDatabase.GetAssetPath(p));
        foreach (var b in _startBonuses) if (b != null) start.bonusPaths.Add(AssetDatabase.GetAssetPath(b));

        if (Application.isPlaying)
        {
            Debug.Log("[Debug Tools] " + GauntletRun.DebugStartAndLoad(start));
            return;
        }

        GauntletRun.QueueDebugStart(start);
        PlayFromScene(_config.gameSceneName);
    }

    private void DrawLiveRun()
    {
        Header("Live Run");
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Enter Play Mode to edit the run in memory.", MessageType.Info);
            return;
        }
        if (!GauntletRun.IsActive)
        {
            EditorGUILayout.HelpBox("No Forged in Battle run in memory.", MessageType.Info);
            return;
        }

        EditorGUILayout.HelpBox(GauntletRun.DebugSummary(), MessageType.None);

        bool fighting = DebugMatchEnd.TryGetLiveMatch(out _, out _, out _);
        using (new EditorGUI.DisabledScope(!fighting))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Win Battle")) DebugMatchEnd.Queue(playerWins: true);
            if (GUILayout.Button("Lose Battle")) DebugMatchEnd.Queue(playerWins: false);
        }
        if (!fighting)
            EditorGUILayout.LabelField(" ", "Win / Lose work once a battle is in progress.", EditorStyles.miniLabel);
        else if (DebugMatchEnd.IsQueued)
            EditorGUILayout.LabelField(" ", "Queued: ends once the intro and the opening deal are done.", EditorStyles.miniLabel);
        EditorGUILayout.Space(4);

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label($"Coins ({GauntletRun.Coins})", GUILayout.Width(90));
            _liveCoins = Mathf.Max(0, EditorGUILayout.IntField(_liveCoins, GUILayout.Width(60)));
            if (GUILayout.Button("Set", GUILayout.Width(40))) GauntletRun.DebugSetCoins(_liveCoins);
            if (GUILayout.Button("+10")) GauntletRun.DebugAddCoins(10);
            if (GUILayout.Button("+50")) GauntletRun.DebugAddCoins(50);
            if (GUILayout.Button("+200")) GauntletRun.DebugAddCoins(200);
            if (GUILayout.Button("Zero")) GauntletRun.DebugAddCoins(-GauntletRun.Coins);
        }
        using (new EditorGUI.DisabledScope(GauntletRun.DebugLevelPickOpen))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"XP ({GauntletRun.Xp})", GUILayout.Width(90));
                _liveXp = Mathf.Max(0, EditorGUILayout.IntField(_liveXp, GUILayout.Width(60)));
                if (GUILayout.Button("Set", GUILayout.Width(40))) GauntletRun.DebugSetXp(_liveXp);
                if (GUILayout.Button("+50")) GauntletRun.DebugAddXp(50);
                if (GUILayout.Button("+200")) GauntletRun.DebugAddXp(200);
                if (GUILayout.Button("+1000")) GauntletRun.DebugAddXp(1000);
            }
            if (GauntletRun.UsesLevels && GauntletRun.Levels.Count > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"Level ({GauntletRun.CurrentLevel})", GUILayout.Width(90));
                    _liveLevel = EditorGUILayout.IntSlider(Mathf.Clamp(_liveLevel, 1, GauntletRun.MaxLevel), 1, GauntletRun.MaxLevel);
                    if (GUILayout.Button("Set", GUILayout.Width(40))) GauntletRun.DebugSetLevel(_liveLevel, _liveOweLevelRewards);
                }
                _liveOweLevelRewards = EditorGUILayout.ToggleLeft("Set Level: owe the rewards of the level-ups below it", _liveOweLevelRewards);
            }
        }
        if (GauntletRun.DebugLevelPickOpen)
            EditorGUILayout.LabelField(" ", "A level-up pick is open: take it before changing XP or level.", EditorStyles.miniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Carried HP", GUILayout.Width(60));
            int max = GauntletRun.TryGetCarriedStats(out _, out int m, out _) ? m : 30;
            _liveHealth = EditorGUILayout.IntSlider(_liveHealth, 1, Mathf.Max(1, max));
            if (GUILayout.Button("Set", GUILayout.Width(40))) GauntletRun.DebugSetCarriedHealth(_liveHealth);
            if (GUILayout.Button("Full", GUILayout.Width(40))) GauntletRun.DebugSetCarriedHealth(max);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            var names = _passives.ConvertAll(p => p.passiveName + (p.isForged ? " (forged)" : "")).ToArray();
            _livePerkIndex = EditorGUILayout.Popup("Add perk", Mathf.Clamp(_livePerkIndex, 0, Mathf.Max(0, names.Length - 1)), names);
            if (GUILayout.Button("Add", GUILayout.Width(50)) && _passives.Count > 0) GauntletRun.DebugAddPerk(_passives[_livePerkIndex]);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            var names = _bonuses.ConvertAll(b => b.DisplayName).ToArray();
            _liveBonusIndex = EditorGUILayout.Popup("Give bonus", Mathf.Clamp(_liveBonusIndex, 0, Mathf.Max(0, names.Length - 1)), names);
            if (GUILayout.Button("Give", GUILayout.Width(50)) && _bonuses.Count > 0)
                Debug.Log("[Debug Tools] Bonus: " + GauntletRun.DebugApplyBonus(_bonuses[_liveBonusIndex]));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            _liveCard = (CardSO)EditorGUILayout.ObjectField("Deck card", _liveCard, typeof(CardSO), false);
            using (new EditorGUI.DisabledScope(_liveCard == null))
            {
                if (GUILayout.Button("Add", GUILayout.Width(50))) GauntletRun.DebugAddCard(_liveCard);
                if (GUILayout.Button("Remove", GUILayout.Width(60))) GauntletRun.DebugRemoveCard(_liveCard);
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            int count = GauntletRun.Config != null ? GauntletRun.Config.encounters.Count : 1;
            _liveEncounter = EditorGUILayout.IntSlider("Next battle", _liveEncounter, 1, Mathf.Max(1, count));
            if (GUILayout.Button("Set", GUILayout.Width(50))) GauntletRun.DebugSetEncounter(_liveEncounter - 1);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Restock Shop")) GauntletRun.DebugRestockShop();
            if (GUILayout.Button("Reload Game Scene"))
                GauntletRun.LoadScene(GauntletRun.Config != null ? GauntletRun.Config.gameSceneName : "Game");
        }
        EditorGUILayout.HelpBox("Changes are saved at once. Open panels show them after a tab switch or a scene reload.",
            MessageType.None);
    }

    // ================================================================ Battle

    private void DrawBattle()
    {
        Header("Battle");
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Enter Play Mode and start a match.", MessageType.Info);
            return;
        }

        var gm = GameManager.Instance;
        if (gm == null || gm.player == null || gm.opponent == null)
        {
            EditorGUILayout.HelpBox("No match in this scene.", MessageType.Info);
            return;
        }

        bool live = DebugMatchEnd.TryGetLiveMatch(out _, out var playerHero, out var enemyHero);

        EditorGUILayout.HelpBox(
            $"State: {gm.currentState}   Player turn: {gm.isPlayerTurn}\n" +
            $"You: {Hp(playerHero)}   Mana {gm.player.availibleMana}/{gm.PlayerMaxMana}   Hand {gm.player.hand.Count}   Deck {gm.player.deck.Count}\n" +
            $"Enemy: {Hp(enemyHero)}   Minions {gm.opponent.minions.Count}   Hand {gm.opponent.hand.Count}",
            MessageType.None);

        if (VersusIntro.IsUp && GUILayout.Button("Skip Versus Intro")) VersusIntro.Instance.Dismiss();

        if (!live)
        {
            EditorGUILayout.HelpBox("The match is not in progress (draft, intro or end screen).", MessageType.Info);
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Win Now")) DebugMatchEnd.Queue(playerWins: true);
            if (GUILayout.Button("Lose Now")) DebugMatchEnd.Queue(playerWins: false);
        }
        if (DebugMatchEnd.IsQueued)
            EditorGUILayout.LabelField(" ", "Queued: ends once the intro and the opening deal are done.", EditorStyles.miniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+1 Mana")) gm.player.availibleMana += 1;
            if (GUILayout.Button("+5 Mana")) gm.player.availibleMana += 5;
            if (GUILayout.Button("Draw Card")) gm.player.DrawCard();
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Heal My Hero")) SetHealth(playerHero, playerHero.modal.defHealth);
            if (GUILayout.Button("Enemy Hero to 1 HP")) SetHealth(enemyHero, 1);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            _damage = Mathf.Max(1, EditorGUILayout.IntField("Damage", _damage));
            if (GUILayout.Button("Hit Enemy Hero")) enemyHero.TakeDamage(_damage);
            if (GUILayout.Button("Hit My Hero")) playerHero.TakeDamage(_damage);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Kill Enemy Minions")) KillAll(gm.opponent);
            if (GUILayout.Button("Kill My Minions")) KillAll(gm.player);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            _handCard = (CardSO)EditorGUILayout.ObjectField("Card to hand", _handCard, typeof(CardSO), false);
            using (new EditorGUI.DisabledScope(_handCard == null))
                if (GUILayout.Button("Add", GUILayout.Width(50))) gm.player.AddCard(_handCard);
        }
    }

    private static string Hp(MinionController hero) =>
        hero != null && hero.modal != null ? $"{hero.modal.health}/{hero.modal.defHealth} HP, {hero.modal.attack} ATK" : "-";

    /// <summary>Sets health directly; GameManager's own win check picks up a hero at 0 on its next Update.</summary>
    private static void SetHealth(MinionController unit, int health)
    {
        if (unit == null || unit.modal == null) return;
        unit.modal.health = health;
        unit.view.UpdateView(unit.modal);
    }

    private static void KillAll(Agent agent)
    {
        foreach (var m in new List<MinionController>(agent.minions))
            if (m != null && m.modal != null && m.modal.health > 0 && m != agent.hero)
                m.TakeDamage(m.modal.health + m.modal.armor);
    }

    // ================================================================ Scenes

    private void DrawScenes()
    {
        Header("Build Scenes");
        foreach (var scene in EditorBuildSettings.scenes)
        {
            if (string.IsNullOrEmpty(scene.path)) continue;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Path.GetFileNameWithoutExtension(scene.path) + (scene.enabled ? "" : " (disabled)"));
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    if (GUILayout.Button("Open", GUILayout.Width(60)) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                        EditorSceneManager.OpenScene(scene.path);
                    if (GUILayout.Button("Play", GUILayout.Width(60))) PlayFromScene(scene.path);
                }
            }
        }
        EditorGUILayout.HelpBox("Play starts Play Mode in that scene without changing the scenes you have open.",
            MessageType.None);
    }

    // ================================================================ Helpers

    /// <summary>
    /// Enters Play Mode starting in <paramref name="sceneNameOrPath"/>, leaving the open scenes as they are.
    /// The start scene override is cleared again when Play Mode ends (DebugToolsPlayModeHook).
    /// </summary>
    private static void PlayFromScene(string sceneNameOrPath)
    {
        string path = sceneNameOrPath.EndsWith(".unity") ? sceneNameOrPath : null;
        if (path == null)
            foreach (var scene in EditorBuildSettings.scenes)
                if (Path.GetFileNameWithoutExtension(scene.path) == sceneNameOrPath) { path = scene.path; break; }

        var asset = path != null ? AssetDatabase.LoadAssetAtPath<SceneAsset>(path) : null;
        if (asset == null)
        {
            Debug.LogError($"[Debug Tools] Scene '{sceneNameOrPath}' not found in the build settings.");
            SessionState.EraseString(GauntletRun.PendingDebugStartKey);
            return;
        }

        DebugToolsPlayModeHook.OverrideStartScene(asset);
        EditorApplication.EnterPlaymode();
    }

    private static void Header(string text) => EditorGUILayout.LabelField(text, EditorStyles.boldLabel);

    private static void DrawObjectList<T>(string label, List<T> list) where T : Object
    {
        EditorGUILayout.LabelField(label);
        EditorGUI.indentLevel++;
        for (int i = 0; i < list.Count; i++)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                list[i] = (T)EditorGUILayout.ObjectField(list[i], typeof(T), false);
                if (GUILayout.Button("-", GUILayout.Width(22))) { list.RemoveAt(i); GUIUtility.ExitGUI(); }
            }
        }
        if (GUILayout.Button("+ Add", GUILayout.Width(70))) list.Add(null);
        EditorGUI.indentLevel--;
    }

    private static void DrawToggleList<T>(List<T> all, List<T> picked, System.Func<T, string> label) where T : Object
    {
        EditorGUI.indentLevel++;
        foreach (var item in all)
        {
            bool on = picked.Contains(item);
            bool now = EditorGUILayout.ToggleLeft(label(item), on);
            if (now && !on) picked.Add(item);
            else if (!now && on) picked.Remove(item);
        }
        EditorGUI.indentLevel--;
    }
}

/// <summary>Clears the window's Play Mode start-scene override once Play Mode ends.</summary>
[InitializeOnLoad]
internal static class DebugToolsPlayModeHook
{
    private const string OverrideKey = "DebugTools.StartSceneOverridden";
    private const string PreviousKey = "DebugTools.PreviousStartScene";

    static DebugToolsPlayModeHook() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

    public static void OverrideStartScene(SceneAsset scene)
    {
        if (!SessionState.GetBool(OverrideKey, false))
        {
            var previous = EditorSceneManager.playModeStartScene;
            SessionState.SetString(PreviousKey, previous != null ? AssetDatabase.GetAssetPath(previous) : "");
        }
        SessionState.SetBool(OverrideKey, true);
        EditorSceneManager.playModeStartScene = scene;
    }

    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredEditMode) return;

        // A start that never got applied (Play Mode refused or aborted) must not fire on some later Play.
        SessionState.EraseString(GauntletRun.PendingDebugStartKey);

        if (!SessionState.GetBool(OverrideKey, false)) return;
        string previous = SessionState.GetString(PreviousKey, "");
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
            ? null
            : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
        SessionState.EraseBool(OverrideKey);
        SessionState.EraseString(PreviousKey);
    }
}
