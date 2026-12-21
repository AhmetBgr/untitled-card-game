using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Death Mark: at the start of its owner's turn, this passive first Assassinates every enemy minion that
/// already carries `marksToKill` marks (deals `assassinateDamage`, 99 by default), then Marks
/// `marksPerTurn` random enemy minions. So a minion that takes its second mark is killed at the start of
/// the owner's NEXT turn, giving the opponent one turn to use it.
///
/// Marks live on the owner's HeroRuntime, so two heroes with this passive keep separate tallies. A mark
/// is shown as a "Marked" popup and a line on the minion's description.
/// </summary>
[CreateAssetMenu(fileName = "DeathMark", menuName = "Cards/Hero Passive - Death Mark")]
public class DeathMarkHeroPassiveSO : HeroPassiveSO
{
    [Min(1)] [SerializeField] private int marksPerTurn = 1;
    [Min(1)] [SerializeField] private int marksToKill = 2;
    [SerializeField] private int assassinateDamage = 99;

    private const string MarkedPopupText = "Marked";
    private const string AssassinatedPopupText = "Assassinated!";
    private const string PopupStyle = "debuff";
    private const string MarkLinePrefix = "Marked (";

    public override HeroPassiveTrigger Trigger => HeroPassiveTrigger.OwnerTurnStart;

    public override void Run(in HeroPassiveContext ctx)
    {
        if (GameManager.Instance.isTesting) return;

        HeroRuntime runtime = HeroRuntime.For(ctx.hero);
        if (runtime == null || ctx.owner == null) return;

        ActionHolder.curActionsList.Enqueue(_Resolve(runtime, ctx.owner));
    }

    private IEnumerator _Resolve(HeroRuntime runtime, Agent owner)
    {
        Agent enemy = owner == GameManager.Instance.player
            ? (Agent)GameManager.Instance.opponent
            : GameManager.Instance.player;
        if (enemy == null) yield break;

        Dictionary<MinionController, int> marks = runtime.minionMarks;
        PruneMarks(marks, enemy);

        // 1. Assassinate the minions that were marked enough times on an earlier turn.
        var doomed = new List<MinionController>();
        foreach (var pair in marks)
            if (pair.Value >= marksToKill) doomed.Add(pair.Key);

        foreach (MinionController target in doomed)
        {
            marks.Remove(target);
            if (target == null || target.modal == null || target.modal.health <= 0) continue;

            target.ShowFloatingText(AssassinatedPopupText, PopupStyle);
            target.TakeDamage(assassinateDamage);
            yield return new WaitForSeconds(0.6f);
        }

        // 2. Mark new targets. Distinct minions per turn; already-marked ones are fair game.
        var candidates = new List<MinionController>();
        foreach (MinionController m in enemy.minions)
            if (IsAlive(m) && m != enemy.hero) candidates.Add(m);

        for (int i = 0; i < marksPerTurn && candidates.Count > 0; i++)
        {
            int index = Random.Range(0, candidates.Count);
            MinionController target = candidates[index];
            candidates.RemoveAt(index);

            marks.TryGetValue(target, out int count);
            count++;
            marks[target] = count;

            WriteMarkLine(target, count);
            target.ShowFloatingText(MarkedPopupText, PopupStyle);
            yield return new WaitForSeconds(0.4f);
        }
    }

    private void WriteMarkLine(MinionController minion, int count)
    {
        string desc = minion.modal.desc ?? "";
        string line = $"{MarkLinePrefix}{Mathf.Min(count, marksToKill)}/{marksToKill}).";

        int start = desc.IndexOf(MarkLinePrefix, System.StringComparison.Ordinal);
        if (start >= 0)
        {
            int end = desc.IndexOf(").", start, System.StringComparison.Ordinal);
            end = end < 0 ? desc.Length : end + 2;
            desc = desc.Remove(start, end - start).Insert(start, line);
        }
        else
        {
            desc += (string.IsNullOrEmpty(desc) ? "" : "\n") + line;
        }

        minion.modal.desc = desc;
    }

    private static bool IsAlive(MinionController m) => m != null && m.modal != null && m.modal.health > 0;

    /// <summary>Drops marks on minions that died, or that no longer belong to the enemy (switched sides).</summary>
    private static void PruneMarks(Dictionary<MinionController, int> marks, Agent enemy)
    {
        var stale = new List<MinionController>();
        foreach (var pair in marks)
            if (!IsAlive(pair.Key) || !enemy.minions.Contains(pair.Key)) stale.Add(pair.Key);

        foreach (MinionController m in stale) marks.Remove(m);
    }
}
