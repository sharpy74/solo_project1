using UnityEngine;

public enum ActionResourceType
{
    None,
    Mana,
    /// <summary>파티 콤보. 필요한 양은 최소 조건이고, 쓰면 모두 소모한다.</summary>
    Combo,
}

public enum ActionDataType
{
    Default,
    Random,
    Length,
}

public enum ActionParameterType
{
    Projectile,
    ApplyStatusInfluence,
    MeleeHit,
    Length,
}

/// <summary>액션이 상태이상을 거는 대상.</summary>
public enum StatusApplyTarget
{
    SearchResult,
    HitTarget,
    /// <summary>액션을 쓴 자신. 탐색이나 명중과 관계없이 구간이 시작될 때 건다.</summary>
    Caster,
}
