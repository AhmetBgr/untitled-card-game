using System;
using UnityEngine;

/// <summary>
/// How the cards a won Forged in Battle battle pays out read and look on the rewards panel
/// (<see cref="BattleCards"/>): the row while the picks are owed, the row once they are drafted, the
/// prompt over the options, the icon.
///
/// The bonuses of the milestone track used to be worded here too, one entry per reward. They are their
/// own assets now (<see cref="BonusSO"/>): a bonus carries its name, description, icon and what it does.
/// The card reward stays here because it is not a bonus -- winning the battle is what pays for it, not
/// the XP track or the shop.
///
/// This is presentation only: how many cards a win is worth stays in <see cref="GauntletConfigSO"/>.
/// The two meet through <c>{0}</c>: every line here is a format string. Every line is optional; left
/// empty, it falls back to whatever <see cref="BattleRewardsPanel"/> has in its inspector. Loaded from
/// <see cref="ResourcePath"/>, like the other Resources-backed configs.
/// </summary>
[CreateAssetMenu(fileName = "MilestoneRewardCatalog", menuName = "Game Modes/Milestone Reward Catalog")]
public class MilestoneRewardCatalogSO : ScriptableObject
{
    public const string ResourcePath = "Gauntlet/MilestoneRewardCatalog";

    /// <summary>The cards a won battle is worth -- the rewards panel's card row.</summary>
    [Serializable]
    public class CardRewardEntry
    {
        [Header("Wording")]
        [Tooltip("The row while the picks are still owed. {0} is how many cards the win is worth.")]
        public string offered = "";

        [Tooltip("The row once they have been drafted. {0} is how many cards.")]
        public string acquired = "";

        [Tooltip("Prompt over the card options while one is being picked. {0} is the pick being made, " +
                 "{1} how many the reward is worth.")]
        public string pickPrompt = "";

        [Header("When the win is worth one card")]
        [Tooltip("Used in place of the lines above when there is a single card. Leave empty to use them " +
                 "whatever the count.")]
        public string offeredOne = "";
        public string acquiredOne = "";

        [Header("Look")]
        [Tooltip("Icon on the row. Empty falls back to the card icon on BattleRewardsPanel.")]
        public Sprite icon;

        [Tooltip("Tint for that icon. Ignored while the icon above is empty.")]
        public Color iconTint = Color.white;
    }

    [Header("Battle cards")]
    [Tooltip("The cards a won battle pays out. Every line left empty keeps whatever BattleRewardsPanel " +
             "has in its own inspector.")]
    [SerializeField] private CardRewardEntry battleCards = new CardRewardEntry();

    private static MilestoneRewardCatalogSO _cached;

    /// <summary>The catalog asset, or an empty one (the rewards panel's own wording) if the asset is missing.</summary>
    public static MilestoneRewardCatalogSO Load()
    {
        if (_cached != null) return _cached;

        _cached = Resources.Load<MilestoneRewardCatalogSO>(ResourcePath);
        if (_cached == null) _cached = CreateInstance<MilestoneRewardCatalogSO>();
        return _cached;
    }

    /// <summary>The won-battle card reward's wording and look; never null.</summary>
    public CardRewardEntry BattleCards => battleCards ?? (battleCards = new CardRewardEntry());

    /// <param name="cards">How many cards the win is worth.</param>
    /// <returns>The authored line, or empty to keep the rewards panel's own wording.</returns>
    public string BattleCardsOffered(int cards) =>
        Fill(Pick(BattleCards.offered, BattleCards.offeredOne, cards), cards);

    /// <returns>The authored line, or empty to keep the rewards panel's own wording.</returns>
    public string BattleCardsAcquired(int cards) =>
        Fill(Pick(BattleCards.acquired, BattleCards.acquiredOne, cards), cards);

    /// <param name="pick">The pick being made, counting from 1.</param>
    /// <param name="of">How many picks the reward is worth.</param>
    /// <returns>The authored line, or empty to keep the rewards panel's own wording.</returns>
    public string BattleCardsPrompt(int pick, int of) => Fill(BattleCards.pickPrompt, pick, of);

    /// <summary>The singular wording when there is one of something and the entry spells one out.</summary>
    private static string Pick(string many, string one, int amount) =>
        amount == 1 && !string.IsNullOrEmpty(one) ? one : many;

    /// <summary>
    /// A line is authored, so its <c>{0}</c> may well be mistyped. A bad format string reads as itself
    /// rather than throwing out of whatever was drawing it.
    /// </summary>
    private static string Fill(string line, params object[] args)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;

        try
        {
            return string.Format(line, args);
        }
        catch (FormatException)
        {
            Debug.LogWarning($"[Gauntlet] Card reward line '{line}' is not a valid format string.");
            return line;
        }
    }
}
