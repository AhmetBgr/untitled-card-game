using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a <see cref="BonusSO"/> does. <see cref="GauntletRun"/> applies it, to either side's hero: every
/// effect works for the player and for an enemy alike, except <see cref="UpgradedDeck"/> (enemy only, see
/// <see cref="BonusSO.ForPlayer"/>). Where the player gets a choice, an enemy is dealt the same options and
/// one is taken for it at random.
/// </summary>
public enum BonusEffect
{
    /// <summary>Nothing: a bonus still being authored. Never rolled.</summary>
    None = 0,
    /// <summary>Upgraded cards join the deck. Player: drafted one pick at a time. Enemy: random. Amount = cards.</summary>
    UpgradedCards = 1,
    /// <summary>One extra perk for the hero. Player: picked out of Amount offered. Enemy: random.</summary>
    NewPerk = 2,
    /// <summary>One of the hero's perks, picked at random, is swapped for its forged version.</summary>
    ForgePerk = 3,
    /// <summary>More health for the hero. Amount = health.</summary>
    BonusHealth = 4,
    /// <summary>More attack for the hero. Amount = attack.</summary>
    BonusAttack = 5,
    /// <summary>More cards in the starting hand, every battle. Amount = cards.</summary>
    BiggerHand = 6,
    /// <summary>
    /// Amount random cards of the deck are offered; a second copy of one is added. Player: picks it.
    /// Enemy: random.
    /// </summary>
    DuplicateCard = 7,
    /// <summary>The first Count minions summoned each battle get +Amount/+Amount.</summary>
    StrongerMinions = 8,
    /// <summary>Enemy only: its deck is made of upgraded cards, on a balanced curve, duplicates allowed. Amount = deck size.</summary>
    UpgradedDeck = 9,
    /// <summary>A random extra perk for the hero. The only bonus an enemy can roll more than once.</summary>
    ExtraPassive = 10,
    /// <summary>Every battle starts with a random minion already on the hero's spawn row. Amount = the minion's mana cost.</summary>
    StartingMinion = 11,
    /// <summary>The mana ramp starts higher. Amount = max mana on the first turn.</summary>
    StartingMana = 12,
    /// <summary>
    /// Player only, one use: heals the hero's carried health by Amount, never past its max. Spent on the
    /// spot, so it is not a lasting bonus. Only offered while the hero is hurt.
    /// </summary>
    Rest = 13,
}

/// <summary>
/// One bonus of the Forged in Battle mode: what it does (<see cref="effect"/>, <see cref="amount"/>), and how
/// it reads and looks wherever it is listed -- a milestone node, the rewards rows, the shop shelf, an enemy's
/// briefing, the hero's list of lasting bonuses.
///
/// The same asset type serves every pool of <see cref="GauntletConfigSO"/>: the milestone pools
/// (<see cref="GauntletConfigSO.randomBonusPool"/>, <see cref="GauntletConfigSO.finalBonusPool"/>), the shop
/// (<see cref="GauntletConfigSO.shopPool"/>, which also holds its price) and the enemies'
/// (<see cref="GauntletConfigSO.enemyBonusPool"/>).
/// A bonus is not tied to a side: the same asset can sit on a milestone, in the shop and in the enemy
/// pool, so its wording should read for either hero ("Start every battle at {0} mana", not "It starts...").
/// The few limits come from the effect: see <see cref="ForPlayer"/>, <see cref="ForEnemy"/> and
/// <see cref="OwesPick"/>. Two assets can share an effect (a +3 and a +5 health bonus, say); they are
/// told apart by asset, never by effect, and named for what they give rather than for who gets it.
///
/// Every line of wording is a format string: <c>{0}</c> is <see cref="amount"/> -- or, on the lines that
/// name something the bonus touched, that name -- and <c>{1}</c> is <see cref="count"/>.
///
/// Saves store a bonus by asset name and resolve it back through <see cref="GauntletConfigSO.FindBonus"/>,
/// so asset names must be unique; the assets live under Resources/<see cref="ResourceFolder"/>. A renamed
/// bonus keeps its old names in <see cref="formerNames"/>, so runs saved before the rename still load.
/// </summary>
[CreateAssetMenu(fileName = "Bonus", menuName = "Game Modes/Bonus")]
public class BonusSO : ScriptableObject
{
    public const string ResourceFolder = "Gauntlet/Bonuses";

    /// <summary>How a milestone with no bonus on it reads: the pool had nothing left to offer.</summary>
    public const string NoBonusName = "Coming Soon";
    public const string NoBonusDescription = "Nothing here yet";

    [Header("Effect")]
    public BonusEffect effect = BonusEffect.BonusHealth;

    [Tooltip("How much of the effect. {0} in the wording.\n" +
             "Bonus Health / Bonus Attack: the stat added.\n" +
             "Bigger Hand: extra starting cards.\n" +
             "Upgraded Cards: cards added (the player drafts each one).\n" +
             "New Perk / Duplicate Card: options offered (an enemy takes one at random).\n" +
             "Stronger Minions: attack and health added to each minion.\n" +
             "Upgraded Deck (enemy only): cards in the deck.\n" +
             "Starting Minion: the minion's mana cost.\n" +
             "Starting Mana: max mana on the first turn.\n" +
             "Rest: health restored.\n" +
             "Forge Perk / Extra Passive: unused.")]
    [Min(0)] public int amount = 1;

    [Tooltip("Stronger Minions only: how many of the first summoned minions are buffed. {1} in the wording.")]
    [Min(0)] public int count = 0;

    [Header("Wording")]
    [Tooltip("Short name: on the milestone node, at the head of its row, on the shop shelf. {0} is the " +
             "amount. Empty uses the asset's name.")]
    public string displayName = "";

    [Tooltip("What the bonus does, worded for either side's hero. {0} is the amount ({1} the count) -- " +
             "except on Starting Minion, where {0} is the minion the hero starts with (\"a random 3-mana " +
             "minion\" until one is rolled).")]
    [TextArea(2, 3)] public string description = "";

    [Tooltip("What its row reads once the player has taken the bonus. {0} is the amount, except on Forge " +
             "Perk (the perk forged), New Perk / Extra Passive (the perk gained), Duplicate Card (the card " +
             "copied) and Starting Minion (the minion). Empty uses the name.")]
    public string acquired = "";

    [Tooltip("Instead of 'acquired' when the bonus had nothing left to give -- no perk to forge or learn, " +
             "no card to copy, no minion of that cost.")]
    public string unavailable = "";

    [Header("Look")]
    [Tooltip("Icon on the milestone node, the rewards row and the shop shelf. Empty keeps whatever icon " +
             "the view was authored with.")]
    public Sprite icon;

    [Tooltip("Tint for that icon. Ignored while the icon above is empty.")]
    public Color iconTint = Color.white;

    [Header("Saves")]
    [Tooltip("Asset names this bonus went by before a rename. Runs saved under an old name still find it.")]
    public List<string> formerNames = new List<string>();

    // ---------------------------------------------------------------- Who can hold it

    /// <summary>
    /// The player's hero can hold it: every effect but Upgraded Deck, which would throw away the deck the
    /// player drafted.
    /// </summary>
    public bool ForPlayer => effect != BonusEffect.None && effect != BonusEffect.UpgradedDeck;

    /// <summary>An enemy can be rolled with it: every effect but Rest (an enemy starts each battle unhurt).</summary>
    public bool ForEnemy => effect != BonusEffect.None && effect != BonusEffect.Rest;

    /// <summary>
    /// Taken by the player, it hands over a choice -- cards, or a perk -- instead of applying itself.
    /// Such a bonus can sit on a milestone but is never sold: the shop only stocks what applies on the spot.
    /// An enemy never waits on a choice: one is taken for it when it is rolled.
    /// </summary>
    public bool OwesPick =>
        effect == BonusEffect.UpgradedCards
        || effect == BonusEffect.DuplicateCard
        || effect == BonusEffect.NewPerk;

    /// <summary>
    /// Taken by the player, it lasts for the rest of the run, so it is listed with the hero's bonuses. A
    /// card pick is spent the moment it is taken.
    /// </summary>
    public bool Lasting =>
        effect == BonusEffect.BonusHealth
        || effect == BonusEffect.BonusAttack
        || effect == BonusEffect.BiggerHand
        || effect == BonusEffect.ForgePerk
        || effect == BonusEffect.NewPerk
        || effect == BonusEffect.ExtraPassive
        || effect == BonusEffect.StrongerMinions
        || effect == BonusEffect.StartingMinion
        || effect == BonusEffect.StartingMana;

    // ---------------------------------------------------------------- Wording

    /// <summary>Player-facing name, with the amount filled in.</summary>
    public string DisplayName => string.IsNullOrEmpty(displayName) ? name : Fill(displayName, null);

    /// <param name="subject">What <c>{0}</c> stands for in place of the amount, when the line names something.</param>
    public string Description(string subject = null) => Fill(description, subject);

    /// <summary>
    /// What the bonus reads once taken, or empty when the line is not authored (callers then fall back to
    /// the name, or to their own wording).
    /// </summary>
    /// <param name="subject">The perk forged or picked, the card copied; left null, <c>{0}</c> is the amount.</param>
    public string Acquired(string subject = null) => Fill(acquired, subject);

    public string Unavailable => unavailable ?? string.Empty;

    /// <summary>The tint that goes with <see cref="icon"/>; <paramref name="fallback"/> when it has none.</summary>
    public Color IconTint(Color fallback) => icon != null ? iconTint : fallback;

    /// <summary>
    /// A line is authored, so its <c>{0}</c> may well be mistyped. A bad format string reads as itself
    /// rather than throwing out of whatever was drawing it.
    /// </summary>
    private string Fill(string line, string subject)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;

        try
        {
            return string.Format(line, (object)subject ?? amount, count);
        }
        catch (FormatException)
        {
            Debug.LogWarning($"[Gauntlet] Bonus '{name}': line '{line}' is not a valid format string.", this);
            return line;
        }
    }

    // ---------------------------------------------------------------- Lookup

    private static Dictionary<string, BonusSO> _byName;

    // Statics survive between play sessions when domain reload is off; a bonus added since must be found.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() => _byName = null;

    /// <summary>The bonus under Resources/<see cref="ResourceFolder"/> named <paramref name="assetName"/>, or null.</summary>
    public static BonusSO Find(string assetName)
    {
        if (string.IsNullOrEmpty(assetName)) return null;

        if (_byName == null)
        {
            _byName = new Dictionary<string, BonusSO>();
            var all = Resources.LoadAll<BonusSO>(ResourceFolder);
            foreach (var bonus in all)
                if (bonus != null && !_byName.ContainsKey(bonus.name)) _byName.Add(bonus.name, bonus);

            // After every current name, so an old name never shadows a bonus that goes by it today.
            foreach (var bonus in all)
                if (bonus != null && bonus.formerNames != null)
                    foreach (var former in bonus.formerNames)
                        if (!string.IsNullOrEmpty(former) && !_byName.ContainsKey(former)) _byName.Add(former, bonus);
        }
        return _byName.TryGetValue(assetName, out var found) ? found : null;
    }
}
