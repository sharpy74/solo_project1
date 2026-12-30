using UnityEngine;

public class Knockback : StatusInfluence
{
    private BattleUnit battleUnit;

    public override StatusInfluenceType InfluenceType => StatusInfluenceType.Knockback;

    public override RemoveStatusInfluenceType RemoveStatusInfluenceType => RemoveStatusInfluenceType.OnRelease;

    public override void OnStart(WorldObject unit, WorldObject caster, AddStatusInfluenceData data)
    {
        Debug.Assert(data.addStatusInfluenceType == AddStatusInfluenceType.Unique, "넉백 속도는 유닛에 하나뿐이므로 Unique 로만 걸어야 합니다.");

        base.OnStart(unit, caster, data);

        battleUnit = unit as BattleUnit;
        Debug.Assert(battleUnit != null);

        ApplyVelocity(caster, data.value);
        owner.Status.IncreaseStunCount();
    }

    /// <summary>되돌렸다가 다시 걸면 중간에 대기 상태가 되므로 시간, 방향, 속도만 새것으로 바꾼다.</summary>
    public override void Replace(WorldObject caster, AddStatusInfluenceData data)
    {
        Duration = data.duration;
        ApplyVelocity(caster, data.value);
    }

    public override void AddInfluence(WorldObject caster, AddStatusInfluenceData data)
    {
        Debug.Assert(false);
    }

    protected override void OnEnd()
    {
        battleUnit.SetKnockbackVelocity(Vector3.zero);

        owner.Status.DecreaseStunCount();
    }

    /// <summary>caster 에서 멀어지는 쪽으로 민다. 실제 이동은 스턴 상태가 한다.</summary>
    private void ApplyVelocity(WorldObject caster, float speed)
    {
        Vector3 direction = owner.transform.position - caster.transform.position;
        direction.y = 0.0f;

        battleUnit.SetKnockbackVelocity(direction.normalized * speed);
    }
}
