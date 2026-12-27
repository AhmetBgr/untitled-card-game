using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The run's battle progress, to look at only: the same row of skulls the Battles tab
/// (<see cref="GameOverNextMatch"/>) has across its top, from the same prefab
/// (Assets/Prefabs/UI/BattleProgress), shown on the battle over panel (<see cref="GauntletVictoryPanel"/>).
///
/// The battle just won is held back as the one being fought -- lit, not crossed out -- so that
/// <see cref="StrikeWon"/> can cross it out in front of the player. A battle lost stays standing, and lit:
/// <see cref="PulseLost"/> swells its skull instead.
/// </summary>
public class BattleTrackView : MonoBehaviour
{
    [System.Serializable]
    private class Node
    {
        public Button button;
        public Graphic skull;
        public GameObject highlight;
        public GameObject defeatedMark;
        public Image weatherIcon;
    }

    [Tooltip("One per encounter, in order.")]
    [SerializeField] private Node[] nodes;
    [Tooltip("Skull tint once its battle is won; the Battles tab uses the same one.")]
    [SerializeField] private Color beatenSkullTint = new Color(0.396f, 0.396f, 0.396f, 1f);

    [Header("Won battle's cross")]
    [Tooltip("The cross comes down from this many times its size.")]
    [SerializeField] private float strikeScale = 3.5f;
    [SerializeField] private float strikeDuration = 0.28f;
    [SerializeField] private Ease strikeEase = Ease.InCubic;
    [Tooltip("How far the whole row shakes when the cross lands.")]
    [SerializeField] private float shakeStrength = 14f;
    [SerializeField] private float shakeDuration = 0.35f;

    [Header("Lost battle's skull")]
    [Tooltip("How much the skull that beat the player swells, as a part of its size.")]
    [SerializeField] private float pulseScale = 0.45f;
    [SerializeField] private float pulseDuration = 0.6f;

    private Sequence _strike;
    private RectTransform _moved;
    private Vector3 _movedScale;
    private Vector2 _home;

    /// <summary>Every battle as the run leaves it, but the one just fought still standing and lit, and the next not lit yet.</summary>
    public void ShowBeforeOutcome(bool won)
    {
        FinishStrike();
        if (nodes == null) return;

        int fought = won ? WonIndex : LostIndex;
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            GauntletBattleTrack.RefreshNode(node.skull, node.highlight, node.defeatedMark, i, beatenSkullTint);
            GauntletBattleTrack.ShowWeather(node.weatherIcon, i);

            // Nothing to pick here: the skulls neither click nor sound under the pointer.
            if (node.button != null) node.button.enabled = false;
            if (node.skull != null) node.skull.raycastTarget = false;

            if (node.highlight != null) node.highlight.SetActive(i == fought);
            if (i != fought) continue;
            if (node.defeatedMark != null) node.defeatedMark.SetActive(false);
            if (node.skull != null) node.skull.color = Color.white;
        }
    }

    /// <summary>
    /// Crosses the battle just won out, <paramref name="delay"/> seconds from now, and lights the one up
    /// next; <paramref name="onDone"/> runs once the row has come to rest.
    /// </summary>
    public void StrikeWon(float delay, System.Action onDone)
    {
        FinishStrike();
        int won = WonIndex;
        if (won < 0 || nodes[won].defeatedMark == null)
        {
            onDone?.Invoke();
            return;
        }

        var node = nodes[won];
        var next = won + 1 < nodes.Length && GauntletBattleTrack.IsUpcoming(won + 1) ? nodes[won + 1].highlight : null;
        var row = (RectTransform)transform;
        _home = row.anchoredPosition;
        _moved = (RectTransform)node.defeatedMark.transform;
        _movedScale = _moved.localScale;
        var mark = node.defeatedMark.GetComponent<Graphic>();

        _strike = DOTween.Sequence().SetLink(gameObject);
        _strike.AppendInterval(delay);
        _strike.AppendCallback(() =>
        {
            _moved.localScale = _movedScale * strikeScale;
            if (mark != null) mark.canvasRenderer.SetAlpha(0f);
            node.defeatedMark.SetActive(true);
            if (mark != null) mark.CrossFadeAlpha(1f, strikeDuration * 0.6f, true);
        });
        _strike.Append(_moved.DOScale(_movedScale, strikeDuration).SetEase(strikeEase));

        // Landed: the skull goes the way of the others, and the row takes the hit.
        _strike.AppendCallback(() =>
        {
            if (node.highlight != null) node.highlight.SetActive(false);
            if (next != null) next.SetActive(true);
        });
        _strike.Append(row.DOShakeAnchorPos(shakeDuration, shakeStrength, 30, 90f, false, true));
        _strike.Join(_moved.DOPunchScale(_movedScale * 0.18f, shakeDuration, 6, 0.5f));
        if (node.skull != null) _strike.Join(node.skull.DOColor(beatenSkullTint, shakeDuration));
        _strike.AppendCallback(() => onDone?.Invoke());
    }

    /// <summary>
    /// Swells the skull of the battle just lost, <paramref name="delay"/> seconds from now;
    /// <paramref name="onDone"/> runs once it is back to its size.
    /// </summary>
    public void PulseLost(float delay, System.Action onDone)
    {
        FinishStrike();
        int lost = LostIndex;
        if (lost < 0 || nodes[lost].skull == null)
        {
            onDone?.Invoke();
            return;
        }

        var row = (RectTransform)transform;
        _home = row.anchoredPosition;
        _moved = nodes[lost].skull.rectTransform;
        _movedScale = _moved.localScale;

        _strike = DOTween.Sequence().SetLink(gameObject);
        _strike.AppendInterval(delay);
        // The glow round it is of its size: out of the way while the skull is bigger.
        var highlight = nodes[lost].highlight;
        _strike.AppendCallback(() => { if (highlight != null) highlight.SetActive(false); });
        _strike.Append(_moved.DOPunchScale(_movedScale * pulseScale, pulseDuration, 3, 0.4f));
        _strike.Join(row.DOShakeAnchorPos(shakeDuration, shakeStrength, 30, 90f, false, true));
        _strike.AppendCallback(() =>
        {
            if (highlight != null) highlight.SetActive(true);
            onDone?.Invoke();
        });
    }

    /// <summary>The battle just won: winning it already moved the run on to the next.</summary>
    private int WonIndex => nodes == null ? -1 : Mathf.Min(GauntletRun.EncounterIndex, nodes.Length) - 1;

    /// <summary>The battle just lost: the run never moved on from it.</summary>
    private int LostIndex => nodes == null || GauntletRun.EncounterIndex >= nodes.Length ? -1 : GauntletRun.EncounterIndex;

    /// <summary>Drops a running strike and puts what it moves back where it is authored.</summary>
    private void FinishStrike()
    {
        if (_strike != null) _strike.Kill();
        _strike = null;

        if (_moved == null) return;
        _moved.localScale = _movedScale;
        ((RectTransform)transform).anchoredPosition = _home;
        _moved = null;
    }

    private void OnDisable() => FinishStrike();
}
