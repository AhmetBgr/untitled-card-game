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
    [Tooltip("The soul gem behind the icon.")]
    [SerializeField] private BonusGem gem;
    [SerializeField] private UITooltipTrigger tooltip;
    [Tooltip("{0} is the name, {1} what it does.")]
    [SerializeField] private string tooltipFormat = "<color=#FFD36B>{0}</color>\n{1}";
    [Tooltip("The tooltip once the gem has broken. {0} is what it read before.")]
    [SerializeField] private string brokenTooltipFormat = "{0}\n<color=#E05555>Broken: no longer has any effect</color>";
    [Tooltip("The icon's tint in a gem that is already broken (Hero Info).")]
    [SerializeField] private Color brokenIconTint = new Color(0.55f, 0.55f, 0.6f, 0.6f);
    [Tooltip("Optional: how many times the bonus is held, shown only above one.")]
    [SerializeField] private TextMeshProUGUI stackText;
    [SerializeField] private string stackFormat = "x{0}";

    /// <param name="side">Whose bonus it is, for the wording that names something of that side's.</param>
    /// <param name="broken">Its gem broke earlier in the run: shown lying in pieces, and said on the tooltip.</param>
    public void Show(BonusSO bonus, int stacks, SelectionSide side, bool broken = false)
    {
        string name = GauntletRun.BonusName(bonus) + (stacks > 1 ? $" x{stacks}" : "");
        string description = GauntletRun.BonusDescription(bonus, side);

        if (icon != null)
        {
            icon.sprite = bonus != null ? bonus.icon : null;
            icon.color = bonus != null ? bonus.IconTint(Color.white) : Color.white;
            if (broken) icon.color *= brokenIconTint;
            icon.enabled = icon.sprite != null;
        }
        if (gem != null) gem.Show(bonus, broken);
        if (tooltip != null)
        {
            string text = string.IsNullOrEmpty(description) ? name : string.Format(tooltipFormat, name, description);
            tooltip.Message = broken ? string.Format(brokenTooltipFormat, text) : text;
        }
        if (stackText != null)
        {
            stackText.gameObject.SetActive(stacks > 1);
            stackText.text = string.Format(stackFormat, stacks);
        }
    }

    private GemShatter _gemShards;
    private GemShatter _iconShards;

    /// <summary>Cracks the gem, from 0 (whole) to 1, with its icon in it. It is done for: there is no way back.</summary>
    public void Crack(float amount)
    {
        if (_gemShards == null && gem != null) _gemShards = GemShatter.Over(gem.GetComponent<Image>(), 2);
        if (_iconShards == null) _iconShards = GemShatter.Over(icon, 2);
        if (_gemShards != null) _gemShards.Crack(amount);
        if (_iconShards != null) _iconShards.Crack(amount * 0.6f);
    }

    /// <summary>
    /// Breaks the gem where it lies: its pieces and its dimmed icon stay, looking as a broken one does
    /// (<see cref="Show"/>), with the tooltip telling what was lost.
    /// </summary>
    public void Shatter()
    {
        Crack(1f);
        // The cracks were a stand-in; what is left is the gem's own drawn pieces.
        if (_gemShards != null) Destroy(_gemShards.gameObject);
        if (gem != null) gem.BreakApart();
        if (_iconShards != null)
        {
            Destroy(_iconShards.gameObject);
            icon.enabled = true;
            icon.color *= brokenIconTint;
        }
        if (stackText != null) stackText.gameObject.SetActive(false);
        if (tooltip != null) tooltip.Message = string.Format(brokenTooltipFormat, tooltip.Message);
    }

    /// <summary>
    /// Fills <paramref name="list"/> with one icon per bonus in <paramref name="bonuses"/>, a repeated one
    /// once with its count, cloning <paramref name="prefab"/> into <paramref name="icons"/> as more are
    /// needed and hiding the spares, then scatters them over the list's <see cref="ScatterArea"/>. The
    /// same bonuses land in the same places every time. Returns how many icons are showing.
    /// </summary>
    /// <param name="broken">Bonuses lost to their gem breaking, listed after the held ones as broken gems.</param>
    public static int Fill(RectTransform list, BonusIcon prefab, List<BonusIcon> icons,
        IEnumerable<BonusSO> bonuses, SelectionSide side, IEnumerable<BonusSO> broken = null)
    {
        var listed = new List<BonusSO>();
        var stacks = new List<int>();
        Count(bonuses, 0);
        int whole = listed.Count;
        Count(broken, whole);

        // Counted from its own part of the list on: a bonus held and also lost is one of each.
        void Count(IEnumerable<BonusSO> from, int start)
        {
            if (from == null) return;
            foreach (var bonus in from)
            {
                if (bonus == null) continue;
                int at = listed.IndexOf(bonus, start);
                if (at >= 0) stacks[at]++;
                else
                {
                    listed.Add(bonus);
                    stacks.Add(1);
                }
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

            icons[i].Show(listed[i], stacks[i], side, broken: i >= whole);
            seed = seed * 31 + StableHash(listed[i].name) * 7 + stacks[i];
        }

        if (list.TryGetComponent(out ScatterArea area)) area.Arrange(seed);
        return listed.Count;
    }

    /// <summary>A string hash that is the same on every run (string.GetHashCode isn't guaranteed to be).</summary>
    public static int StableHash(string s)
    {
        unchecked
        {
            int hash = 23;
            foreach (char c in s) hash = hash * 31 + c;
            return hash;
        }
    }
}
