using System;
using UnityEngine;

/// <summary>흐름이 도착한 순간 조건을 한 번 평가해 True(0) / False(1) 출력 중 한쪽으로만 진행한다.</summary>
[Serializable]
public sealed class Branch : CommandContext
{
    public const int TRUE_PORT = 0;
    public const int FALSE_PORT = 1;

    [SerializeReference, ManagedReferenceType] private CommandCondition condition;

    public CommandCondition Condition => condition;

    public override CommandContextType CommandContextType => CommandContextType.Branch;
    public override int OutputPortCount => 2;

    public override string GetOutputPortName(int port)
    {
        return port == TRUE_PORT ? "True" : "False";
    }

    public override void OnEnter(CommandExecution execution)
    {
        Debug.Assert(condition != null, "Branch 조건이 지정되지 않았습니다.");

        execution.Complete(condition.Evaluate(execution.ConditionContext) ? TRUE_PORT : FALSE_PORT);
    }
}
