using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Loot Tomb button on the end-of-match panel's Result tab: spends coins on whatever the tomb holds
/// (<see cref="GauntletRun.LootTomb"/>). The find comes up on the pick screen, to take or skip
/// (<see cref="BattleRewardsPanel.OpenTombFind"/>); until then the button leads back to it, and afterwards
/// it reads what came of it: for a moment while there are more tombs to loot, for good after the last. Shown only while the run has a tomb
/// (<see cref="GauntletRun.HasTomb"/>).
///
/// Sits on the piece the tab bar slides about, so it hides by fading its <see cref="group"/> and only
/// ever shakes and punches <see cref="visual"/>, a child: the slide owns this object's own position.
/// </summary>
public class LootTombButton : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup group;
    [Tooltip("What shakes and punches on a click. Not this object: the tab slide moves that one.")]
    [SerializeField] private RectTransform visual;
    [SerializeField] private TextMeshProUGUI label;

    [Header("Price")]
    [Tooltip("The price and its coin; hidden while the button reads what a tomb held.")]
    [SerializeField] private GameObject priceRoot;
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private Color affordableColor = Color.white;
    [SerializeField] private Color unaffordableColor = new Color(0.85f, 0.3f, 0.3f, 1f);

    [Header("Text")]
    [SerializeField] private string lootLabel = "Loot Tomb";
    [SerializeField] private string emptyLabel = "The tomb was empty...";
    [Tooltip("{0} is what the bonus did, or its name.")]
    [SerializeField] private string bonusLabel = "{0}";
    [Tooltip("{0} is the perk's name.")]
    [SerializeField] private string perkLabel = "{0} learned";
    [Tooltip("{0} is the upgraded perk's name.")]
    [SerializeField] private string upgradeLabel = "{0} upgraded";
    [Tooltip("{0} is the card's name.")]
    [SerializeField] private string cardLabel = "{0} added to your deck";
    [Tooltip("While the find is neither taken nor skipped: the click goes back to it.")]
    [SerializeField] private string pendingLabel = "See what you found";
    [SerializeField] private string skippedLabel = "You left it behind";
    [SerializeField] private string cantAffordLabel = "Not enough coins";
    [SerializeField] private string pickOpenLabel = "Finish your pick first";
    [Tooltip("How long a refusal stands in for the label.")]
    [SerializeField] private float refusalDuration = 1.2f;
    [Tooltip("How long what a tomb held is read out before the next tomb can be looted.")]
    [SerializeField] private float resultDuration = 1.6f;

    private float _refusalUntil;
    private float _resultUntil;

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(OnClick);
        Refresh();
    }

    // Polled, like the panel's other buttons: the run, its coins and its picks change from all over.
    private void Update() => Refresh();

    private void Refresh()
    {
        bool shown = GauntletRun.HasTomb;
        group.alpha = shown ? 1f : 0f;
        group.blocksRaycasts = shown;
        if (!shown) return;

        // The read-out starts once the find is dealt with, not while it is still up.
        if (GauntletRun.TombFindPending) _resultUntil = Time.unscaledTime + resultDuration;

        // Reading out the last tomb: until its moment is over, or for good when none is left.
        bool looted = GauntletRun.TombLooted
                      && (!GauntletRun.TombsLeft || GauntletRun.TombFindPending || Time.unscaledTime < _resultUntil);
        // Left live while it can't be afforded, so the click can say why.
        button.interactable = !looted || GauntletRun.TombFindPending;
        if (priceRoot.activeSelf == looted) priceRoot.SetActive(!looted);

        if (looted) label.text = LootedLabel();
        else if (Time.unscaledTime >= _refusalUntil) label.text = lootLabel;

        priceText.SetText("{0}", GauntletRun.TombCost);
        priceText.color = GauntletRun.Coins >= GauntletRun.TombCost ? affordableColor : unaffordableColor;
    }

    private string LootedLabel()
    {
        if (GauntletRun.TombFindPending) return pendingLabel;
        if (GauntletRun.TombSkipped) return skippedLabel;

        string subject = GauntletRun.LastTombSubject;
        switch (GauntletRun.LastTombLoot)
        {
            case TombLoot.Bonus: return string.Format(bonusLabel, subject);
            case TombLoot.Perk: return string.Format(perkLabel, subject);
            case TombLoot.PerkUpgrade: return string.Format(upgradeLabel, subject);
            case TombLoot.Card: return string.Format(cardLabel, subject);
            default: return emptyLabel;
        }
    }

    private void OnClick()
    {
        if (GauntletRun.TombFindPending)
        {
            OpenFind();
            return;
        }
        if (!GauntletRun.TombsLeft) return;

        visual.DOKill(complete: true);
        if (!GauntletRun.LootTomb())
        {
            label.text = GauntletRun.PickOpen ? pickOpenLabel : cantAffordLabel;
            _refusalUntil = Time.unscaledTime + refusalDuration;
            visual.DOShakeAnchorPos(0.25f, new Vector2(8f, 0f), 20, 0f);
            return;
        }

        _refusalUntil = 0f;
        _resultUntil = Time.unscaledTime + resultDuration;
        Refresh();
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
