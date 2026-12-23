using System;

/// <summary>해당 흐름을 종료한다. 연결 없는 출력도 흐름 종료로 취급되므로 명시적 표기용이다.</summary>
[Serializable]
public sealed class End : CommandContext
{
    public override CommandContextType CommandContextType => CommandContextType.End;
    public override int OutputPortCount => 0;

    public override void OnEnter(CommandExecution execution)
    {
        execution.EndFlow();
    }
}
