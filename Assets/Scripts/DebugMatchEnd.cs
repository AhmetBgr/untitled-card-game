#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only: wins or loses a match from the Debug Tools window (Tools > Debug Tools), by dropping a
/// hero to 0 HP for GameManager's own win check to pick up. Nothing here ships.
///
/// The end is held until the match is playable: past the versus intro and the opening deal. Ended
/// earlier, the intro stays stuck over the end-of-match panel (a Dismiss sent while it is still coming in
/// is dropped) and the deal carries on behind it.
/// </summary>
public static class DebugMatchEnd
{
    private static bool? _playerWins;          // null: nothing queued
    private static GameManager _match;         // the match it is for

    public static bool IsQueued => _playerWins != null;

    /// <summary>
    /// A match is being fought: set up, not over, and not the draft or results screen that share the Game
    /// scene (the heroes are off the board there).
    /// </summary>
    public static bool TryGetLiveMatch(out GameManager gm, out MinionController playerHero, out MinionController enemyHero)
    {
        gm = Application.isPlaying ? GameManager.Instance : null;
        playerHero = gm != null && gm.player != null ? gm.player.hero : null;
        enemyHero = gm != null && gm.opponent != null ? gm.opponent.hero : null;
        return gm != null && gm.currentState != GameState.EndGame && playerHero != null && enemyHero != null
               && playerHero.gameObject.activeInHierarchy;
    }

    /// <summary>Ends the match being fought now, once it is playable.</summary>
    public static void Queue(bool playerWins)
    {
        if (!TryGetLiveMatch(out var gm, out _, out _)) return;
        Cancel();
        _playerWins = playerWins;
        _match = gm;
        EditorApplication.update += Tick;
        Tick();
    }

    public static void Cancel()
    {
        _playerWins = null;
        _match = null;
        EditorApplication.update -= Tick;
    }

    private static void Tick()
    {
        if (_playerWins == null || !Application.isPlaying)
        {
            Cancel();
            return;
        }

        bool live = TryGetLiveMatch(out var gm, out var playerHero, out var enemyHero);

        // Its match is gone: ended some other way, the scene reloaded, or Play Mode stopped.
        if (!live || gm != _match)
        {
            Cancel();
            return;
        }

        // Re-sent every tick: the intro only takes it once its entrance has finished.
        if (VersusIntro.IsUp)
        {
            VersusIntro.Instance.Dismiss();
            return;
        }
        if (gm.currentState != GameState.PlayerTurn && gm.currentState != GameState.OpponentTurn) return;

        var loser = _playerWins.Value ? enemyHero : playerHero;
        if (loser.modal != null)
        {
            loser.modal.health = 0;
            loser.view.UpdateView(loser.modal);
        }
        Cancel();
    }
}
#endif
