using UnityEngine;

public class Stun : StatusInfluence
{
    public override StatusInfluenceType InfluenceType => StatusInfluenceType.Stun;

    public override RemoveStatusInfluenceType RemoveStatusInfluenceType => RemoveStatusInfluenceType.All;

    public override void OnStart(WorldObject unit, WorldObject caster, AddStatusInfluenceData data)
    {
        base.OnStart(unit, caster, data);
        unit.Status.IncreaseStunCount();
    }

    /// <summary>짧은 스턴이 긴 스턴을 풀어 주지 않도록 더 오래 남는 쪽을 따른다. 되돌렸다가 다시 걸면 중간에 대기 상태가 되므로 시간만 바꾼다.</summary>
    public override void Replace(WorldObject caster, AddStatusInfluenceData data)
    {
        Duration = Mathf.Max(Duration, data.duration);
    }

    protected override void OnEnd()
    {
        owner.Status.DecreaseStunCount();
    }
}
