using System;
using UnityEngine;

/// <summary>
/// 그래프 변수 선언(이름, 타입, 초기값). export 시 같은 타입끼리의 선언 순서가 런타임 인덱스가 된다.
/// </summary>
[Serializable]
public sealed class CommandGraphVariable
{
    [SerializeField] private string name;
    [SerializeField] private CommandVariableType type;
    [SerializeField] private bool boolValue;
    [SerializeField] private int intValue;
    [SerializeField] private float floatValue;

    public string Name => name;
    public CommandVariableType Type => type;
    public bool BoolValue => boolValue;
    public int IntValue => intValue;
    public float FloatValue => floatValue;

    public CommandGraphVariable(string name, CommandVariableType type, bool boolValue = false, int intValue = 0, float floatValue = 0.0f)
    {
        this.name = name;
        this.type = type;
        this.boolValue = boolValue;
        this.intValue = intValue;
        this.floatValue = floatValue;
    }
}
