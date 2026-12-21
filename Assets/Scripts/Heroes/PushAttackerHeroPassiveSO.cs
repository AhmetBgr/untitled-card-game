using System.Collections;
using UnityEngine;

/// <summary>
/// When an enemy minion attacks this hero (melee only by default), push the attacker `distance` tiles
/// forward from this hero's side, i.e. back away from the hero. Same convention as Burst of Air: "forward"
/// is the forward of whoever does the pushing. A blocked push bumps into whatever is in the way, exactly
/// like a blocked PushSelectedMinionForward.
///
/// A C# passive rather than a TriggeredHeroPassiveSO because the verb list has no register holding the
/// attacker, and the existing push verb picks its direction from whose turn it is, which on a hero-attacked
/// trigger is the attacker's side, so it would shove the attacker into the hero.
/// </summary>
[CreateAssetMenu(fileName = "PushAttacker", menuName = "Cards/Hero Passive - Push Attacker")]
public class PushAttackerHeroPassiveSO : HeroPassiveSO
{
    [Tooltip("Only push attackers with range 1.")]
    [SerializeField] private bool meleeOnly = true;

    [Tooltip("Tiles to push. Stops at the first blocked step.")]
    [Min(1)] [SerializeField] private int distance = 1;

    [Tooltip("Lets the attack's lunge and the counter-attack play out before the push moves the attacker.")]
    [SerializeField] private float delay = 0.8f;

    public override HeroPassiveTrigger Trigger => HeroPassiveTrigger.HeroAttacked;

    public override bool Matches(in HeroPassiveContext ctx)
    {
        MinionController attacker = ctx.subject;
        if (attacker == null || attacker.modal == null || attacker.owner == ctx.owner) return false;
        if (meleeOnly && attacker.modal.range >= 2) return false;
        return true;
    }

    public override void Run(in HeroPassiveContext ctx)
    {
        if (GameManager.Instance.isTesting) return;

        Vector3Int dir = ctx.owner == GameManager.Instance.player ? Vector3Int.up : Vector3Int.down;
        ActionHolder.curActionsList.Enqueue(_Push(ctx.subject, dir));
    }

    private IEnumerator _Push(MinionController attacker, Vector3Int dir)
    {
        yield return new WaitForSeconds(delay);

        for (int i = 0; i < distance; i++)
        {
            // The counter-attack may already have killed it.
            if (attacker == null || attacker.modal == null || attacker.modal.health <= 0) yield break;

            Vector3Int pos = Vector3Int.RoundToInt(attacker.gridEntity.WorldPos) + dir;

            // A push is forced movement: lift summoning sickness and a crippled minion's lock for the check,
            // as PushSelectedMinionForward does.
            bool canMove = attacker.modal.canMove;
            int age = attacker.age;
            attacker.age = 1;
            attacker.modal.canMove = true;

            var moveInfo = attacker.CanMove(pos);
            bool moved = moveInfo.CanMove;
            if (moved) attacker.Move(pos);
            else attacker.FailedMove(pos, moveInfo.CollidedEntity);

            attacker.modal.canMove = canMove;
            attacker.age = age;

            yield return new WaitForSeconds(0.3f);
            if (!moved) yield break;
        }
    }
}
