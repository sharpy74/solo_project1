using System;

/// <summary>
/// 그래프 시작 노드. 그래프 생성 시 ID 1 로 1개만 만들어지며 추가·삭제할 수 없다.
/// 입력 포트가 없고, 진입하면 바로 출력으로 진행한다. 실행 이력에 남지 않으므로 Undo 로 이 노드까지 되돌아오지 않는다.
/// </summary>
[Serializable]
public sealed class Start : CommandContext
{
    public override CommandContextType CommandContextType => CommandContextType.Start;
    public override int OutputPortCount => 1;
    public override bool HasInputPort => false;

    public override void OnEnter(CommandExecution execution)
    {
        execution.BeginFlow();
    }
}
