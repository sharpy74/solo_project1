using System;
using UnityEngine;

public enum CommandVariableOperation
{
    /// <summary>값을 대입한다.</summary>
    Assign,
    /// <summary>값을 더한다(음수로 감소). Bool 변수에는 쓸 수 없다.</summary>
    Add,
}

/// <summary>그래프 변수에 값을 대입하거나 증감하고 즉시 진행한다.</summary>
[Serializable]
public sealed class SetVariable : CommandContext
{
    [SerializeField] private CommandVariableReference variable;
    [SerializeField] private CommandVariableOperation operation;

    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Bool)] private bool boolValue;
    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Int)] private int intValue;
    [SerializeField, VariableTypeField(nameof(variable), CommandVariableType.Float)] private float floatValue;

    public override CommandContextType CommandContextType => CommandContextType.SetVariable;
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        CommandGraphVariables variables = execution.Variables;
        int index = variable.Index;
        bool isAdd = operation == CommandVariableOperation.Add;

        switch (variable.Type)
        {
            case CommandVariableType.Bool:
                Debug.Assert(!isAdd, "Bool 변수에는 Add 를 쓸 수 없습니다.");
                variables.SetBool(index, boolValue);
                break;

            case CommandVariableType.Int:
                variables.SetInt(index, isAdd ? variables.GetInt(index) + intValue : intValue);
                break;

            case CommandVariableType.Float:
                variables.SetFloat(index, isAdd ? variables.GetFloat(index) + floatValue : floatValue);
                break;
        }

        execution.Complete(0);
    }
}
