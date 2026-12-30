using UnityEngine;

public enum ActionResourceType
{
    None,
    Mana,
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
}
