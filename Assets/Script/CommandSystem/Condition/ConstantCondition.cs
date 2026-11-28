using System;
using UnityEngine;

/// <summary>항상 지정한 고정값을 반환하는 조건. 검증과 임시 분기용.</summary>
[Serializable]
public sealed class ConstantCondition : CommandCondition
{
    [SerializeField] private bool value = true;

    public override bool Evaluate(CommandConditionContext context)
    {
        return value;
    }
}
