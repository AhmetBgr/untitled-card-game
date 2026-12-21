using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One bonus (<see cref="BonusSO"/>) on a hero, collapsed to its icon (Assets/Prefabs/UI/BonusCollapsed):
/// the name and what it does are on the hover tooltip. A bonus held more than once (an enemy's Extra
/// Passive, a player's Bonus Health taken twice) is one icon with a count.
///
/// Used wherever a hero's bonuses are shown: the versus intro, and the Hero Info and Battles tabs of the
/// end-of-match panel. <see cref="Fill"/> scatters them over the list's <see cref="ScatterArea"/>.
/// </summary>
public class BonusIcon : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private UITooltipTrigger tooltip;
    [Tooltip("{0} is the name, {1} what it does.")]
    [SerializeField] private string tooltipFormat = "<color=#FFD36B>{0}</color>\n{1}";
    [Tooltip("Optional: how many times the bonus is held, shown only above one.")]
    [SerializeField] private TextMeshProUGUI stackText;
    [SerializeField] private string stackFormat = "x{0}";

    /// <param name="side">Whose bonus it is, for the wording that names something of that side's.</param>
    public void Show(BonusSO bonus, int stacks, SelectionSide side)
    {
        string name = GauntletRun.BonusName(bonus) + (stacks > 1 ? $" x{stacks}" : "");
        string description = GauntletRun.BonusDescription(bonus, side);

        if (icon != null)
        {
            icon.sprite = bonus != null ? bonus.icon : null;
            icon.color = bonus != null ? bonus.IconTint(Color.white) : Color.white;
            icon.enabled = icon.sprite != null;
        }
        if (tooltip != null)
            tooltip.Message = string.IsNullOrEmpty(description) ? name : string.Format(tooltipFormat, name, description);
        if (stackText != null)
        {
            stackText.gameObject.SetActive(stacks > 1);
            stackText.text = string.Format(stackFormat, stacks);
        }
    }

    /// <summary>
    /// Fills <paramref name="list"/> with one icon per bonus in <paramref name="bonuses"/>, a repeated one
    /// once with its count, cloning <paramref name="prefab"/> into <paramref name="icons"/> as more are
    /// needed and hiding the spares, then scatters them over the list's <see cref="ScatterArea"/>. The
    /// same bonuses land in the same places every time. Returns how many icons are showing.
    /// </summary>
    public static int Fill(RectTransform list, BonusIcon prefab, List<BonusIcon> icons,
        IEnumerable<BonusSO> bonuses, SelectionSide side)
    {
        var listed = new List<BonusSO>();
        var stacks = new List<int>();
        if (bonuses != null)
            foreach (var bonus in bonuses)
            {
                if (bonus == null) continue;
                int at = listed.IndexOf(bonus);
                if (at >= 0) stacks[at]++;
                else
                {
                    listed.Add(bonus);
                    stacks.Add(1);
                }
            }

        if (list == null || prefab == null) return listed.Count;

        while (icons.Count < listed.Count)
            icons.Add(Instantiate(prefab, list));

        int seed = 17;
        for (int i = 0; i < icons.Count; i++)
        {
            bool used = i < listed.Count;
            icons[i].gameObject.SetActive(used);
            if (!used) continue;

            icons[i].Show(listed[i], stacks[i], side);
            seed = seed * 31 + StableHash(listed[i].name) * 7 + stacks[i];
        }

        if (list.TryGetComponent(out ScatterArea area)) area.Arrange(seed);
        return listed.Count;
    }

    /// <summary>A string hash that is the same on every run (string.GetHashCode isn't guaranteed to be).</summary>
    private static int StableHash(string s)
    {
        unchecked
        {
            int hash = 23;
            foreach (char c in s) hash = hash * 31 + c;
            return hash;
        }
    }
}
