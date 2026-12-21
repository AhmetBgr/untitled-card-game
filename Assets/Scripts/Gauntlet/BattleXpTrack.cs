using DG.Tweening;
using UnityEngine;

/// <summary>
/// The run's milestone track under the end-of-match panel: it fills as the panel tallies the score,
/// because that score is exactly the XP the won battle is about to add (<see cref="GauntletRun.Xp"/> is
/// only credited on the way out, in <see cref="GauntletRun.CollectScore"/>).
///
/// It rides on <see cref="MatchStatsView.ShownScoreChanged"/> rather than running a tween of its own, so
/// the bar, the nodes it passes and the number on the panel can never drift apart -- a skipped reveal
/// jumps all three at once. <see cref="PopupManager.OpenPopup"/> hands it the panel's stats view.
///
/// Only a won gauntlet battle has anything to show: outside a run, and on a defeat, the track stays
/// hidden and the panel is the plain end-of-match panel it has always been.
/// </summary>
public class BattleXpTrack : MonoBehaviour
{
    [Tooltip("The track to fill. Lives under this object, which is the panel strip that holds it.")]
    [SerializeField] private MilestoneTrack track;

    [Tooltip("Set on the level strip instead of Track: the level bar to fill. A panel can hold both strips; " +
             "the one matching the run's progression (GauntletConfigSO.progression) is used and the other " +
             "kept hidden (Resolve).")]
    [SerializeField] private LevelTrack levelTrack;

    [Tooltip("Moved out of the track's way while it is up (the end-game buttons), and put back after. " +
             "Optional: leave empty to keep the panel's own layout.")]
    [SerializeField] private RectTransform buttonsArea;

    [Tooltip("Where the buttons sit while the track is up.")]
    [SerializeField] private Vector2 buttonsPositionWithTrack = new Vector2(295f, -456f);

    private Vector2 _buttonsHome;
    private bool _buttonsHomeKnown;

    /// <summary>The run's XP before this battle: the score counts up on top of it.</summary>
    private int _baseXp;

    private MatchStatsView _stats;

    /// <summary>
    /// True while the track is up for a won run battle and following a score tally, i.e. while
    /// <see cref="XpShown"/> will keep climbing to the battle's full XP.
    /// </summary>
    public bool IsShowing { get; private set; }

    /// <summary>The highest XP the bar has filled to so far; it never goes back down while penalties land.</summary>
    public int ShownXp { get; private set; }

    /// <summary>
    /// Raised whenever <see cref="ShownXp"/> climbs, so <see cref="BattleRewardsPanel"/> can list a
    /// milestone the moment the bar reaches it.
    /// </summary>
    public event System.Action<int> XpShown;

    /// <summary>This strip shows the level bar rather than the milestone track.</summary>
    public bool IsLevelStrip => levelTrack != null;

    /// <summary>The run's progression unlocks this strip right now.</summary>
    private bool Unlocked => IsLevelStrip
        ? GauntletRun.LevelsUnlocked
        : !GauntletRun.UsesLevels && GauntletRun.MilestonesUnlocked;

    /// <summary>
    /// The strip under <paramref name="root"/> that the run's progression uses -- the level bar's while it
    /// levels up, the milestone track's otherwise -- with any other hidden. Null when there is none.
    /// </summary>
    public static BattleXpTrack Resolve(Component root)
    {
        if (root == null) return null;

        var all = root.GetComponentsInChildren<BattleXpTrack>(true);
        bool levels = GauntletRun.UsesLevels;
        BattleXpTrack used = null;
        foreach (var strip in all)
            if (strip.IsLevelStrip == levels) { used = strip; break; }
        // A panel authored with one strip only keeps using it, whichever it is.
        if (used == null && all.Length > 0) used = all[0];

        foreach (var strip in all)
            if (strip != used) strip.Hide();
        return used;
    }

    /// <summary>
    /// Shows the track for a won battle of a run, following <paramref name="stats"/> as it counts up.
    /// Anything else (no run, a defeat) leaves it hidden. Call before the stats view starts revealing,
    /// so the bar is on screen at zero score rather than catching up halfway.
    /// </summary>
    public void Show(bool won, MatchStatsView stats)
    {
        Unsubscribe();

        if (!won || !GauntletRun.IsActive || !Unlocked)
        {
            Hide();
            return;
        }

        _baseXp = GauntletRun.Xp;
        ShownXp = _baseXp;
        IsShowing = stats != null;
        _stats = stats;

        gameObject.SetActive(true);
        MoveButtonsAside(true);

        if (track != null)
        {
            // The first win is also when the track unlocks, so this panel is where the lock slides off;
            // the Draft scene then shows it already open.
            bool reveal = !GauntletRun.MilestonesRevealed;
            track.ShowDriven(GauntletRun.Milestones, _baseXp, reveal);
            GauntletRun.MilestonesRevealed = true;
        }
        if (levelTrack != null) levelTrack.ShowDriven(_baseXp);

        if (_stats != null) _stats.ShownScoreChanged += OnScoreShown;
        else OnScoreShown(0);
    }

    /// <summary>
    /// Shows the track already filled from <paramref name="baseXp"/> to <paramref name="xp"/>, following no
    /// tally: a resumed run's end-of-match screen, whose score was counted up in an earlier session.
    /// <see cref="IsShowing"/> stays false, so the rewards panel lists every milestone reached at once.
    /// </summary>
    public void ShowStatic(bool won, int baseXp, int xp)
    {
        Unsubscribe();

        if (!won || !GauntletRun.IsActive || !Unlocked)
        {
            Hide();
            return;
        }

        _baseXp = baseXp;
        ShownXp = xp;

        gameObject.SetActive(true);
        MoveButtonsAside(true);

        if (track != null)
        {
            // Straight at the final XP: nothing was gained in this session, so nothing fills or punches.
            track.ShowDriven(GauntletRun.Milestones, xp, revealLock: false);
            GauntletRun.MilestonesRevealed = true;
        }
        if (levelTrack != null) levelTrack.ShowDriven(xp);
    }

    /// <summary>
    /// Re-reads the milestones' claimed state on the track, without moving the bar: the rewards panel
    /// calls it as a reward is taken, so the node's claimed mark lands with it.
    /// </summary>
    public void RefreshMilestoneStates()
    {
        if (track != null) track.RefreshStates();
    }

    public void Hide()
    {
        Unsubscribe();
        MoveButtonsAside(false);
        gameObject.SetActive(false);
    }

    /// <param name="score">The score on the panel right now; it dips below zero while penalties land.</param>
    private void OnScoreShown(int score)
    {
        int xp = _baseXp + Mathf.Max(0, score);
        if (track != null) track.SetXp(xp);
        if (levelTrack != null) levelTrack.SetXp(Mathf.Max(xp, ShownXp));

        if (xp <= ShownXp) return;
        ShownXp = xp;
        XpShown?.Invoke(xp);
    }

    private void Unsubscribe()
    {
        if (_stats != null) _stats.ShownScoreChanged -= OnScoreShown;
        _stats = null;
        IsShowing = false;
    }

    private void MoveButtonsAside(bool aside)
    {
        if (buttonsArea == null) return;

        if (!_buttonsHomeKnown)
        {
            _buttonsHome = buttonsArea.anchoredPosition;
            _buttonsHomeKnown = true;
        }
        buttonsArea.anchoredPosition = aside ? buttonsPositionWithTrack : _buttonsHome;
    }

    void OnDisable() => Unsubscribe();

    void OnDestroy()
    {
        Unsubscribe();
        transform.DOKill();
    }
}
