using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// The Hero Info tab of the end-of-match panel: the run's hero as it will start its next battle, the
/// deck it fights with, and the lasting milestone rewards it has claimed -- the player's own "bonuses",
/// worded the way the versus intro words them (<see cref="GauntletPlayerBonuses"/>).
///
/// The hero panel and deck list are the Draft scene's own layouts (Assets/Prefabs/UI/Draft) nested under
/// the panel, filled with the same helpers the run's loadout fills its own with
/// (<see cref="GauntletHeroPanelView.ShowRunHero"/>, <see cref="GauntletDeckList"/>). The bonuses block
/// is one collapsed <see cref="BonusIcon"/> per reward, scattered over the list's area, the ones lost to
/// their gem breaking shown broken after the ones still held; a run with no lasting reward yet hides the block altogether. Anything authored under the deck list or the bonuses
/// list is a preview and is cleared on the first fill.
///
/// Read-only: nothing here is picked. <see cref="GameOverTabs"/> refreshes it as its tab opens.
/// </summary>
public class GameOverHeroInfo : MonoBehaviour
{
    [Header("Hero")]
    [SerializeField] private GauntletHeroPanelView hero;

    [Header("Deck list")]
    [SerializeField] private TextMeshProUGUI deckHeaderText;
    [Tooltip("Entries are cloned from this one; the authored entries next to it are placeholders and get removed.")]
    [SerializeField] private CardButtonHandler deckEntryTemplate;

    [Header("Bonuses")]
    [Tooltip("The whole bonuses block, header included: hidden when the run has no lasting reward yet.")]
    [FormerlySerializedAs("blessingsRoot")]
    [SerializeField] private GameObject bonusesRoot;
    [Tooltip("Where the bonus icons are scattered, one per bonus, over its ScatterArea. Anything authored " +
             "under it is a preview, cleared on the first fill.")]
    [FormerlySerializedAs("blessingList")]
    [SerializeField] private RectTransform bonusList;
    [Tooltip("The collapsed bonus (BonusCollapsed): its icon, with the name and description on hover.")]
    [SerializeField] private BonusIcon bonusIconPrefab;

    private readonly List<CardButtonHandler> _deckEntries = new List<CardButtonHandler>();
    private readonly List<BonusIcon> _icons = new List<BonusIcon>();
    private bool _initialised;

    /// <summary>
    /// The panel is authored disabled and its tab fills it on the way up, before it is switched on, so
    /// none of this can wait for Awake.
    /// </summary>
    private void Init()
    {
        if (_initialised) return;
        _initialised = true;

        GauntletDeckList.ClearPlaceholders(deckEntryTemplate);

        // The authored previews go at once: Destroy only lands at the end of the frame, and the area
        // lays out its active children, so a fill in this same frame would make room for them too.
        if (bonusList != null)
            for (int i = bonusList.childCount - 1; i >= 0; i--)
            {
                var preview = bonusList.GetChild(i).gameObject;
                preview.SetActive(false);
                Destroy(preview);
            }
    }

    /// <summary>Brings the hero, its deck and its rewards up to date with the run as it stands.</summary>
    public void Refresh()
    {
        Init();

        if (!GauntletRun.IsActive)
        {
            if (bonusesRoot != null) bonusesRoot.SetActive(false);
            return;
        }

        hero?.ShowRunHero();
        GauntletDeckList.Refresh(deckHeaderText, deckEntryTemplate, _deckEntries, GauntletRun.Deck);

        int shown = GauntletPlayerBonuses.Fill(bonusList, bonusIconPrefab, _icons, withBroken: true);
        if (bonusesRoot != null) bonusesRoot.SetActive(shown > 0);
    }
}
