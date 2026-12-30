using UnityEngine;

public class Knockback : StatusInfluence
{
    private BattleUnit battleUnit;

    public override StatusInfluenceType InfluenceType => StatusInfluenceType.Knockback;

    public override RemoveStatusInfluenceType RemoveStatusInfluenceType => RemoveStatusInfluenceType.OnRelease;

    public override void OnStart(WorldObject unit, WorldObject caster, AddStatusInfluenceData data)
    {
        base.OnStart(unit, caster, data);

        battleUnit = unit as BattleUnit;
        Debug.Assert(battleUnit != null);

        Vector3 direction = owner.transform.position - caster.transform.position;
        direction.y = 0.0f;

        // 실제 이동은 스턴 상태가 한다.
        battleUnit.SetKnockbackVelocity(direction.normalized * data.value);
        owner.Status.SetKnockbackState(true);
    }

    public override void AddInfluence(WorldObject caster, AddStatusInfluenceData data)
    {
        Debug.Assert(false);
    }

    protected override void OnEnd()
    {
        battleUnit.SetKnockbackVelocity(Vector3.zero);

        owner.Status.SetKnockbackState(false);
    }
}
