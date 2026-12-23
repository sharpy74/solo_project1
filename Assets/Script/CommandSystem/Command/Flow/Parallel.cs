using System;
using UnityEngine;

/// <summary>
/// 출력 포트마다 새 흐름을 만든다. 만들어진 흐름은 같은 fork id 를 가진 형제 흐름이 된다.
/// 짝을 이루는 Join 까지가 병렬 구간이다(SavePoint 배치 불가).
/// </summary>
[Serializable]
public sealed class Parallel : CommandContext
{
    [SerializeField, Min(2)] private int flowCount = 2;

    public override CommandContextType CommandContextType => CommandContextType.Parallel;
    public override int OutputPortCount => flowCount;

    public override string GetOutputPortName(int port)
    {
        return "Flow " + port.ToString();
    }

    public override void OnEnter(CommandExecution execution)
    {
        execution.Fork();
    }
}
