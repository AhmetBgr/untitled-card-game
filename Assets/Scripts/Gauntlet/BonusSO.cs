using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a <see cref="BonusSO"/> does. <see cref="GauntletRun"/> applies it; who can hold which effect is
/// <see cref="BonusSO.ForPlayer"/> and <see cref="BonusSO.ForEnemy"/>.
/// </summary>
public enum BonusEffect
{
    /// <summary>Nothing: a bonus still being authored. Never rolled.</summary>
    None = 0,
    /// <summary>Player: draft upgraded cards, one pick at a time. Amount = picks.</summary>
    UpgradedCards = 1,
    /// <summary>Player: draft one extra passive for the hero. Amount = passives offered.</summary>
    NewPerk = 2,
    /// <summary>Either side: one of the hero's passives, picked at random, is swapped for its forged version.</summary>
    ForgePerk = 3,
    /// <summary>Either side: more health for the hero. Amount = health.</summary>
    BonusHealth = 4,
    /// <summary>Player: more attack for the hero. Amount = attack.</summary>
    BonusAttack = 5,
    /// <summary>Either side: more cards in the starting hand, every battle. Amount = cards.</summary>
    BiggerHand = 6,
    /// <summary>Player: pick one of a few random cards of the deck; a second copy is added. Amount = cards offered.</summary>
    DuplicateCard = 7,
    /// <summary>Enemy: the first few minions it summons get +Amount/+Amount. Count = how many minions.</summary>
    StrongerMinions = 8,
    /// <summary>Enemy: its deck is made of upgraded cards, on a balanced curve, duplicates allowed. Amount = deck size.</summary>
    UpgradedDeck = 9,
    /// <summary>Enemy: a random extra passive. The only bonus an enemy can roll more than once.</summary>
    ExtraPassive = 10,
    /// <summary>Enemy: it starts with a random minion already on its spawn row. Amount = the minion's mana cost.</summary>
    StartingMinion = 11,
    /// <summary>Enemy: its mana ramp starts higher. Amount = max mana on its first turn.</summary>
    StartingMana = 12,
}

/// <summary>
/// One bonus of the Forged in Battle mode: what it does (<see cref="effect"/>, <see cref="amount"/>), and how
/// it reads and looks wherever it is listed -- a milestone node, the rewards rows, the shop shelf, an enemy's
/// briefing, the hero's list of lasting bonuses.
///
/// The same asset type serves every pool of <see cref="GauntletConfigSO"/>: the milestone pools
/// (<see cref="GauntletConfigSO.randomBonusPool"/>, <see cref="GauntletConfigSO.finalBonusPool"/>), the shop
/// (<see cref="GauntletConfigSO.shopBonuses"/>) and the enemies' (<see cref="GauntletConfigSO.enemyBonusPool"/>).
/// Which pools a bonus makes sense in depends on its effect: see <see cref="ForPlayer"/>,
/// <see cref="ForEnemy"/> and <see cref="OwesPick"/>. Two assets can share an effect (a +3 and a +6 health
/// bonus, say); they are told apart by asset, never by effect.
///
/// Every line of wording is a format string: <c>{0}</c> is <see cref="amount"/> -- or, on the lines that
/// name something the bonus touched, that name -- and <c>{1}</c> is <see cref="count"/>.
///
/// Saves store a bonus by asset name and resolve it back through <see cref="GauntletConfigSO.FindBonus"/>,
/// so asset names must be unique; the assets live under Resources/<see cref="ResourceFolder"/>.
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
             "Upgraded Cards: cards drafted (one pick each).\n" +
             "New Perk / Duplicate Card: options offered.\n" +
             "Stronger Minions: attack and health added to each minion.\n" +
             "Upgraded Deck: cards in the deck.\n" +
             "Starting Minion: the minion's mana cost.\n" +
             "Starting Mana: max mana on the first turn.\n" +
             "Forge Perk / Extra Passive: unused.")]
    [Min(0)] public int amount = 1;

    [Tooltip("Stronger Minions only: how many of the first summoned minions are buffed. {1} in the wording.")]
    [Min(0)] public int count = 0;

    [Header("Wording")]
    [Tooltip("Short name: on the milestone node, at the head of its row, on the shop shelf. {0} is the " +
             "amount. Empty uses the asset's name.")]
    public string displayName = "";

    [Tooltip("What the bonus does. {0} is the amount ({1} the count) -- except on Starting Minion, where " +
             "{0} is the minion the enemy starts with.")]
    [TextArea(2, 3)] public string description = "";

    [Tooltip("What its row reads once the bonus has been taken. {0} is the amount, except on Forge Perk " +
             "(the perk forged), New Perk (the perk picked) and Duplicate Card (the card copied). Empty " +
             "uses the name.")]
    public string acquired = "";

    [Tooltip("Instead of 'acquired' when the bonus had nothing left to give -- no perk to forge, no card " +
             "to copy. Only Forge Perk, New Perk and Duplicate Card can land here.")]
    public string unavailable = "";

    [Header("Look")]
    [Tooltip("Icon on the milestone node, the rewards row and the shop shelf. Empty keeps whatever icon " +
             "the view was authored with.")]
    public Sprite icon;

    [Tooltip("Tint for that icon. Ignored while the icon above is empty.")]
    public Color iconTint = Color.white;

    [Header("Shop")]
    [Tooltip("What it sells for when the shop stocks it. Always even.")]
    [Min(0)] public int price = 30;

    // ---------------------------------------------------------------- Who can hold it

    /// <summary>The player's hero can hold it: it can sit on a milestone, and maybe in the shop.</summary>
    public bool ForPlayer
    {
        get
        {
            switch (effect)
            {
                case BonusEffect.UpgradedCards:
                case BonusEffect.NewPerk:
                case BonusEffect.ForgePerk:
                case BonusEffect.BonusHealth:
                case BonusEffect.BonusAttack:
                case BonusEffect.BiggerHand:
                case BonusEffect.DuplicateCard:
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>An enemy can be rolled with it.</summary>
    public bool ForEnemy
    {
        get
        {
            switch (effect)
            {
                case BonusEffect.ForgePerk:
                case BonusEffect.BonusHealth:
                case BonusEffect.BiggerHand:
                case BonusEffect.StrongerMinions:
                case BonusEffect.UpgradedDeck:
                case BonusEffect.ExtraPassive:
                case BonusEffect.StartingMinion:
                case BonusEffect.StartingMana:
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Taken by the player, it hands over a choice -- cards, or a perk -- instead of applying itself.
    /// Such a bonus can sit on a milestone but is never sold: the shop only stocks what applies on the spot.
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
        || effect == BonusEffect.NewPerk;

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
            foreach (var bonus in Resources.LoadAll<BonusSO>(ResourceFolder))
                if (bonus != null && !_byName.ContainsKey(bonus.name)) _byName.Add(bonus.name, bonus);
        }
        return _byName.TryGetValue(assetName, out var found) ? found : null;
    }

#if UNITY_EDITOR
    // Every coin amount in the game is even; keeps what is typed what is paid.
    private void OnValidate() => price = GauntletConfigSO.EvenCoins(price);
#endif
}
