using UnityEngine;

/// <summary>
/// Aura hero passive: a FRIENDLY minion entering play with exactly the `fromAttack`/`fromHealth`
/// statline (default 1/1) enters as `toAttack`/`toHealth` instead (default 2/2). The match is on the
/// statline the minion actually arrives with, hand buffs included, so a 1/1 buffed in hand to 2/1 is
/// not upgraded. Covers every friendly summon: played cards, tokens and passive summons alike.
///
/// Same shape as CollisionDamageAuraHeroPassiveSO: no trigger, stamped through ApplyAuraOnSummon, which
/// GameManager.SummonMinion calls after the minion's modal is final.
/// </summary>
[CreateAssetMenu(fileName = "StatlineUpgradeAura", menuName = "Cards/Hero Passive - Statline Upgrade Aura")]
public class StatlineUpgradeAuraHeroPassiveSO : HeroPassiveSO
{
    [SerializeField] private int fromAttack = 1;
    [SerializeField] private int fromHealth = 1;
    [SerializeField] private int toAttack = 2;
    [SerializeField] private int toHealth = 2;

    public override HeroPassiveTrigger Trigger => HeroPassiveTrigger.Continuous;

    public override void Run(in HeroPassiveContext ctx) { }

    public override void ApplyAuraOnSummon(MinionController minion, Agent heroOwner)
    {
        if (minion == null || minion.modal == null) return;
        if (minion.owner != heroOwner) return; // friendly minions only
        if (minion.owner != null && minion == minion.owner.hero) return;
        if (minion.modal.attack != fromAttack || minion.modal.health != fromHealth) return;

        minion.modal.attack = toAttack;
        minion.modal.health = toHealth;
        minion.modal.defHealth = Mathf.Max(minion.modal.defHealth, toHealth);

        // A visible stat flash on purpose: the player should see the aura upgrade the minion.
        if (minion.view != null) minion.view.UpdateView(minion.modal);
    }

    /// <summary>Dims while there is no friendly minion on the board, like the collision aura.</summary>
    public override HeroPassiveDisplay GetDisplay(HeroRuntime runtime)
    {
        HeroPassiveDisplay display = base.GetDisplay(runtime);
        if (!display.visible) return display;

        Agent owner = runtime != null && runtime.hero != null ? runtime.hero.owner : null;
        bool hasFriendlyMinions = owner != null && owner.minions != null && owner.minions.Count > 0;

        return display.WithActive(hasFriendlyMinions);
    }
}
