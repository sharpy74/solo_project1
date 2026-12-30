using UnityEngine;

public class Invincible : StatusInfluence, IHitStatusInfluence
{
    private int damageNullifyCount;

    public override StatusInfluenceType InfluenceType => StatusInfluenceType.Invincible;

    public override RemoveStatusInfluenceType RemoveStatusInfluenceType => RemoveStatusInfluenceType.All;

    public override void OnStart(WorldObject unit, WorldObject caster, AddStatusInfluenceData data)
    {
        base.OnStart(unit, caster, data);

        damageNullifyCount = (int)data.value;
    }

    public override void AddInfluence(WorldObject caster, AddStatusInfluenceData data)
    {
        base.AddInfluence(caster, data);

        damageNullifyCount += (int)data.value;
    }

    public bool RunOnHitAction(ref HitParameter hitParameter)
    {
        if (damageNullifyCount > 0)
        {
            if (--damageNullifyCount == 0)
            {
                RemoveInfluence();
            }
        }

        return true;
    }

    protected override void OnEnd()
    {

    }
}
