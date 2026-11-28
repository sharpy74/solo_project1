using System;
using UnityEngine;

public enum CommandJoinMode
{
    /// <summary>들어오는 연결 수만큼 도착하면 1개 흐름으로 합쳐 진행한다.</summary>
    All,
    /// <summary>첫 도착 시 진행하고, 같은 fork 의 나머지 흐름은 정지한다.</summary>
    Any,
}

/// <summary>
/// 흐름 합류. 발동 후 도착 카운트는 0 으로 초기화된다(루프 재진입 대응).
/// 짝 Parallel 이 지정되지 않은 Join 은 단순 합류로 동작한다.
/// </summary>
[Serializable]
public sealed class Join : CommandContext
{
    [SerializeField] private CommandJoinMode mode;

    public CommandJoinMode Mode => mode;

    public override CommandContextType CommandContextType => CommandContextType.Join;
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        execution.ArriveJoin(mode);
    }
}
