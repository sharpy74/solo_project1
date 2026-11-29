using System;
using UnityEngine;

public enum CommandCompareOperator
{
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
}

/// <summary>그래프 변수와 상수를 비교하는 조건. Bool 변수는 Equal / NotEqual 만 허용한다.</summary>
[Serializable]
public sealed class VariableCondition : CommandCondition
{
    [SerializeField] private CommandVariableReference variable;
    [SerializeField] private CommandCompareOperator compareOperator;

    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Bool)] private bool boolValue;
    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Int)] private int intValue;
    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Float)] private float floatValue;

    public override bool Evaluate(CommandConditionContext context)
    {
        switch (variable.Type)
        {
            case CommandVariableType.Bool:
                Debug.Assert(compareOperator == CommandCompareOperator.Equal || compareOperator == CommandCompareOperator.NotEqual,
                    $"Bool 변수에는 {compareOperator} 비교를 쓸 수 없습니다.");
                bool boolCurrent = context.GetBool(variable.Index);
                return compareOperator == CommandCompareOperator.Equal ? boolCurrent == boolValue : boolCurrent != boolValue;

            case CommandVariableType.Int:
                return Compare(context.GetInt(variable.Index).CompareTo(intValue));

            case CommandVariableType.Float:
                return Compare(context.GetFloat(variable.Index).CompareTo(floatValue));
        }

        Debug.Assert(false, $"처리되지 않은 변수 타입: {variable.Type}");
        return false;
    }

    private bool Compare(int compareResult)
    {
        switch (compareOperator)
        {
            case CommandCompareOperator.Equal: return compareResult == 0;
            case CommandCompareOperator.NotEqual: return compareResult != 0;
            case CommandCompareOperator.Less: return compareResult < 0;
            case CommandCompareOperator.LessOrEqual: return compareResult <= 0;
            case CommandCompareOperator.Greater: return compareResult > 0;
            case CommandCompareOperator.GreaterOrEqual: return compareResult >= 0;
        }

        Debug.Assert(false, $"처리되지 않은 비교 연산자: {compareOperator}");
        return false;
    }
}
