using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The soul well at the bottom of the rewards panel, which is how a tomb is looted: a click spends coins on whatever the tomb holds
/// (<see cref="GauntletRun.LootTomb"/>). The find comes up on the pick screen, to be taken
/// (<see cref="BattleRewardsPanel.OpenTombFind"/>); until then the button leads back to it.
/// What it held is never read out here: the caption is the well's name and its price. Shown only while the run has a tomb
/// (<see cref="GauntletRun.HasTomb"/>).
///
/// Sits in the rewards panel, behind its rows and masked to its frame. Hides by fading its
/// <see cref="group"/>, which keeps this polling.
/// </summary>
public class LootTombButton : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup group;
    [Tooltip("What shakes on a click.")]
    [SerializeField] private RectTransform visual;
    [SerializeField] private TextMeshProUGUI label;
    [Tooltip("Its souls stop once there is nothing left to loot. Optional.")]
    [SerializeField] private SoulWell well;
    [Tooltip("Plays the coins going in and the find coming out. Empty = the find is just shown.")]
    [SerializeField] private SoulWellStage stage;
    [Tooltip("Says what the well does. Off once there is nothing left to loot, and while the find is coming out. Optional.")]
    [SerializeField] private UITooltipTrigger tooltip;

    [Header("Price")]
    [Tooltip("The price and its coin; hidden while a find waits to be taken, and once there is nothing left to loot.")]
    [SerializeField] private GameObject priceRoot;
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private Color affordableColor = Color.white;
    [SerializeField] private Color unaffordableColor = new Color(0.85f, 0.3f, 0.3f, 1f);

    [Header("Text")]
    [SerializeField] private string lootLabel = "Soul Well";

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(OnClick);
        label.text = lootLabel;
        Refresh();
    }

    // Polled, like the panel's other buttons: the run, its coins and its picks change from all over.
    private void Update()
    {
        Refresh();
        if (tooltip != null) tooltip.enabled = GauntletRun.TombsLeft && !GauntletRun.TombFindPending && !(stage != null && stage.Playing);
        if (stage == null) return;
        var rewards = BattleRewardsPanel.Resolve();
        stage.Follow(GauntletRun.TombFindPending && rewards != null && rewards.PickShowing);
    }

    private void Refresh()
    {
        // The price fades with the panel as it was, rather than giving the find away.
        if (stage != null && stage.Playing) return;

        bool shown = GauntletRun.HasTomb;
        group.alpha = shown ? 1f : 0f;
        group.blocksRaycasts = shown;
        if (!shown) return;

        if (well != null) well.Flowing = GauntletRun.TombsLeft || GauntletRun.TombFindPending;

        // Left live while it can't be afforded: the click is answered with a shake.
        button.interactable = GauntletRun.TombsLeft || GauntletRun.TombFindPending;
        bool forSale = GauntletRun.TombsLeft && !GauntletRun.TombFindPending;
        if (priceRoot.activeSelf != forSale) priceRoot.SetActive(forSale);

        priceText.SetText("{0}", GauntletRun.TombCost);
        priceText.color = GauntletRun.Coins >= GauntletRun.TombCost ? affordableColor : unaffordableColor;
    }

    private void OnClick()
    {
        if (stage != null && stage.Playing) return;
        if (GauntletRun.TombFindPending)
        {
            OpenFind();
            return;
        }
        if (!GauntletRun.TombsLeft) return;

        visual.DOKill(complete: true);
        if (!GauntletRun.LootTomb())
        {
            visual.DOShakeAnchorPos(0.25f, new Vector2(8f, 0f), 20, 0f);
            return;
        }

        if (stage != null)
        {
            stage.Play(GauntletRun.LastTombLoot == TombLoot.Empty, Refresh);
            return;
        }

        if (GauntletRun.LastTombLoot == TombLoot.Empty) visual.DOShakeAnchorPos(0.35f, new Vector2(5f, 0f), 14, 0f);
        else OpenFind();
    }

    private static void OpenFind()
    {
        var rewards = BattleRewardsPanel.Resolve();
        if (rewards != null) rewards.OpenTombFind();
    }

    private void OnDestroy()
    {
        if (visual != null) visual.DOKill();
    }
}
