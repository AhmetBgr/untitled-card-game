using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// One bonus (<see cref="BonusSO"/>) on a hero's list (Assets/Prefabs/UI/Draft/BonusRow): its name and
/// what it does, one row per bonus. A bonus held more than once (an enemy's Extra Passive, a player's
/// Bonus Health taken twice) gets one row, with a count. An opponent briefing lists the enemy's with it
/// (<see cref="Fill"/>); the versus intro and the Hero Info tab list the player's lasting ones
/// (<see cref="GauntletPlayerBonuses"/>).
/// </summary>
public class BonusRow : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI text;
    [SerializeField] private string nameColor = "#FFD36B";

    /// <param name="side">Whose bonus it is, for the wording that names something of that side's.</param>
    public void Show(BonusSO bonus, int stacks, SelectionSide side) =>
        Show(GauntletRun.BonusName(bonus), GauntletRun.BonusDescription(bonus, side), stacks);

    /// <summary>Anything named, worded like a bonus: "Name x2: what it does".</summary>
    public void Show(string name, string description, int stacks)
    {
        if (text == null) text = GetComponentInChildren<TextMeshProUGUI>(true);
        if (text == null) return;

        text.text = $"<color={nameColor}>{name}{(stacks > 1 ? $" x{stacks}" : "")}</color>: {description}";
    }

    /// <summary>
    /// Fills <paramref name="list"/> with one row per bonus of an enemy, cloning <paramref name="prefab"/>
    /// into <paramref name="rows"/> as more are needed and hiding the spares. Returns how many rows are showing.
    /// </summary>
    public static int Fill(RectTransform list, BonusRow prefab, List<BonusRow> rows,
        IReadOnlyList<BonusSO> bonuses)
    {
        var listed = new List<BonusSO>();
        if (bonuses != null)
            foreach (var bonus in bonuses)
                if (!listed.Contains(bonus)) listed.Add(bonus);

        if (list == null || prefab == null) return listed.Count;

        while (rows.Count < listed.Count)
            rows.Add(Instantiate(prefab, list));

        for (int i = 0; i < rows.Count; i++)
        {
            bool used = i < listed.Count;
            rows[i].gameObject.SetActive(used);
            if (!used) continue;

            int stacks = 0;
            foreach (var b in bonuses) if (b == listed[i]) stacks++;
            rows[i].Show(listed[i], stacks, SelectionSide.Opponent);
        }
        return listed.Count;
    }
}
