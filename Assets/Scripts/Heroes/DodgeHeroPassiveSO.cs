using UnityEngine;

/// <summary>
/// Evasion hero passive: each time an enemy minion strikes this hero, there is a `dodgeChance` roll for
/// the blow to miss entirely — no damage, so no took-damage triggers either. Only a minion attack can be
/// dodged (MinionController.Attack asks GameManager.HeroDodgesAttack before applying the strike); spell
/// and effect damage, collisions, and the retaliation the hero takes when IT attacks are untouched. The
/// attacker still takes the hero's counter-attack as usual — the hero slipped the blow, it did not flee.
///
/// Subclasses HeroPassiveSO directly rather than being a TriggeredHeroPassiveSO: dodging has to cancel
/// damage BEFORE it lands, and the trigger + verb model only runs after the fact.
/// </summary>
[CreateAssetMenu(fileName = "Dodge", menuName = "Cards/Hero Passive - Dodge")]
public class DodgeHeroPassiveSO : HeroPassiveSO
{
    [Tooltip("Chance, 0-1, that an enemy minion's attack on this hero misses completely.")]
    [Range(0f, 1f)] [SerializeField] private float dodgeChance = 0.15f;

    public float DodgeChance => dodgeChance;

    // Not trigger-dispatched: it is queried inline by MinionController.Attack, so nothing runs on a trigger.
    public override HeroPassiveTrigger Trigger => HeroPassiveTrigger.Continuous;

    public override void Run(in HeroPassiveContext ctx) { }

    /// <summary>Rolls the dodge. Called once per incoming minion attack, before any damage is applied.</summary>
    public bool RollDodge() => dodgeChance > 0f && Random.value < dodgeChance;
}
