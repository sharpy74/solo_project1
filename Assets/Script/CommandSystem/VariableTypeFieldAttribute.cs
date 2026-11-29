using System;
using UnityEngine;

/// <summary>
/// 같은 객체 안의 <see cref="CommandVariableReference"/> 필드가 가리키는 변수 타입이 <see cref="Type"/> 일 때만
/// 에디터에서 이 값 필드를 보이게 하는 표식(VariableTypeFieldDrawer). 런타임 동작에는 영향이 없다.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class VariableTypeFieldAttribute : PropertyAttribute
{
    /// <summary>기준이 되는 CommandVariableReference 필드 이름(같은 객체 안).</summary>
    public string VariableField { get; }
    public CommandVariableType Type { get; }

    public VariableTypeFieldAttribute(string variableField, CommandVariableType type)
    {
        VariableField = variableField;
        Type = type;
    }
}
