using System.Collections.Generic;

/// <summary>
/// Registry + matcher for hero passives. It does NOT subscribe to any events.
///
/// An earlier version subscribed to the same static events GameManager does (OnTookDamage, OnDied, …)
/// and dispatched passives as their own triggered actions. That races GameManager: GameManager's
/// handler runs first, opens a triggered-action scope, and yields without closing it; the passive
/// dispatch then sees _executingTriggeredActions == true, gets deferred into the pending queue, and is
/// later started from inside GameManager's still-open PushScope — whose Restore() then wipes the
/// ActionHolder registers the passive is mid-selection on. The passive silently selects nothing.
///
/// The robust model is the opposite: GameManager owns the trigger scope, and calls into this registry
/// INLINE from within its existing per-event coroutines (see GameManager.InvokeOnMinionTookDamageActions).
/// Passive verbs enqueue onto GameManager's own action queue and drain in the same single pass — no
/// second triggered action, no race, no clobber. New triggers are added the same way: dispatch inline
/// from the matching GameManager coroutine, never via a parallel event subscription.
/// </summary>
public class HeroPassiveSystem
{
    private readonly List<HeroRuntime> _heroes = new List<HeroRuntime>();

    public IReadOnlyList<HeroRuntime> Heroes => _heroes;

    /// <summary>
    /// Attaches runtime state to a hero whose card is a HeroSO with passives. Heroes without passives
    /// are skipped, so a plain CardSO hero keeps behaving exactly as before.
    /// </summary>
    /// <param name="ownPassives">Plays in place of the HeroSO's own list when given (a Forged in Battle
    /// enemy whose passive was forged by a bonus).</param>
    public void Register(MinionController hero, IReadOnlyList<HeroPassiveSO> extraPassives = null,
        IReadOnlyList<HeroPassiveSO> ownPassives = null)
    {
        if (hero == null) return;
        if (!(hero.card is HeroSO heroSO)) return;

        // The hero's own passives first (order is the order they resolve in), then the extras, with
        // anything already present skipped so a picked copy of the hero's own passive is not doubled.
        var passives = new List<HeroPassiveSO>();
        IReadOnlyList<HeroPassiveSO> own = ownPassives ?? heroSO.passives;
        if (own != null)
            for (int i = 0; i < own.Count; i++)
                if (own[i] != null && !passives.Contains(own[i])) passives.Add(own[i]);

        // MaxExtraPassives is enforced HERE rather than on the saved list, because only here is it
        // decidable what an extra actually is: an entry the hero already owns adds nothing, so it must
        // not eat a slot. That makes this count the same one the picker caps (see
        // PassiveSelectionController) even for a save that holds more names than the cap allows.
        int added = 0;
        if (extraPassives != null)
            for (int i = 0; i < extraPassives.Count && added < MatchModifiers.MaxExtraPassives; i++)
            {
                if (extraPassives[i] == null || passives.Contains(extraPassives[i])) continue;

                passives.Add(extraPassives[i]);
                added++;
            }

        if (passives.Count == 0) return;

        HeroRuntime runtime = hero.GetComponent<HeroRuntime>();
        if (runtime == null) runtime = hero.gameObject.AddComponent<HeroRuntime>();

        runtime.hero = hero;
        runtime.heroSO = heroSO;
        runtime.passives = passives;

        if (!_heroes.Contains(runtime)) _heroes.Add(runtime);

        // Stamp the passives that modify this hero's OWN statline (the Summoner's -2 Attack). Guarded
        // per passive by the runtime, so a second Register on the same hero doesn't apply them twice.
        for (int i = 0; i < passives.Count; i++)
            if (runtime.ClaimSelfStatApply(passives[i]))
                passives[i].ApplyToOwnHero(runtime);

        // Stamp this hero's auras onto any minions already on the board. Usually none at setup (heroes
        // register before any minion is summoned), but keeps auras correct if a hero is registered later.
        if (hero.owner != null && hero.owner.minions != null)
        {
            foreach (MinionController m in hero.owner.minions)
                for (int i = 0; i < passives.Count; i++)
                    passives[i].ApplyAuraOnSummon(m, hero.owner);
        }

        // Build the indicator row now that runtime state exists. An inline call from the registration
        // path, NOT an event subscription — same contract as the aura sweep above.
        HeroPassiveIndicatorView.For(hero)?.Bind(runtime);
    }

    public void Clear() => _heroes.Clear();

    /// <summary>
    /// Re-pushes every registered hero's indicator row. Pure view refresh: it reads passive state via
    /// HeroPassiveSO.GetDisplay and mutates nothing, so it is safe to call from anywhere — including
    /// from inside an open ActionHolder scope.
    ///
    /// Call it AFTER the verbs have drained, not at dispatch time: passive.Run only enqueues, so state
    /// like HeroRuntime.appliedAttackBonus is not written until GameManager's ExecuteActions pass runs.
    /// </summary>
    public void RefreshIndicators()
    {
        for (int i = 0; i < _heroes.Count; i++)
            if (_heroes[i] != null)
                HeroPassiveIndicatorView.For(_heroes[i].hero)?.Refresh();
    }

    /// <summary>
    /// Lets every registered hero's aura passives stamp stats onto a just-summoned minion. Pure side
    /// effect (no triggered actions / ActionHolder state), so it is safe to call inline from the middle
    /// of GameManager.SummonMinion.
    /// </summary>
    public void ApplyAurasOnSummon(MinionController minion)
    {
        if (minion == null) return;

        for (int i = 0; i < _heroes.Count; i++)
        {
            HeroRuntime runtime = _heroes[i];
            if (runtime == null || runtime.heroSO == null || runtime.hero == null) continue;

            List<HeroPassiveSO> passives = runtime.passives;
            for (int j = 0; j < passives.Count; j++)
                if (passives[j] != null) passives[j].ApplyAuraOnSummon(minion, runtime.hero.owner);
        }
    }

    /// <summary>Sum of ExtraStartingCards over the passives `hero` plays with; 0 for an unregistered hero.</summary>
    public int ExtraStartingCardsFor(MinionController hero)
    {
        HeroRuntime runtime = GetRuntime(hero);
        if (runtime == null) return 0;

        int total = 0;
        for (int i = 0; i < runtime.passives.Count; i++)
            if (runtime.passives[i] != null) total += runtime.passives[i].ExtraStartingCards;
        return total;
    }

    /// <summary>The runtime for a minion if it is a registered hero, else null.</summary>
    public HeroRuntime GetRuntime(MinionController minion)
    {
        if (minion == null) return null;
        for (int i = 0; i < _heroes.Count; i++)
            if (_heroes[i] != null && _heroes[i].hero == minion) return _heroes[i];
        return null;
    }

    /// <summary>
    /// Appends the passives on this hero that fire for the given trigger and pass their filter.
    /// Caller supplies the list to avoid allocating when nothing matches.
    /// </summary>
    public void CollectMatching(HeroRuntime runtime, HeroPassiveTrigger trigger, in HeroPassiveContext ctx,
        List<HeroPassiveSO> into)
    {
        if (runtime == null || runtime.heroSO == null) return;

        List<HeroPassiveSO> passives = runtime.passives;
        for (int i = 0; i < passives.Count; i++)
        {
            HeroPassiveSO passive = passives[i];
            if (passive == null || passive.Trigger != trigger) continue;
            if (!passive.Matches(ctx)) continue;
            into.Add(passive);
        }
    }
}
