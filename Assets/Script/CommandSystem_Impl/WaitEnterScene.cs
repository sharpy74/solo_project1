using System;

/// <summary>
/// 씬 로드 후 기초 로드·생성(SceneInstance.OnStart)이 끝날 때까지 대기한다.
/// 이미 끝난 상태면 즉시 진행한다(의도된 상태).
/// </summary>
[Serializable]
public sealed class WaitEnterScene : CommandContext
{
    public override CommandContextType CommandContextType => CommandContextType.WaitEnterScene;
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        if (CommandSystem.IsSceneStarted)
        {
            execution.Complete(0);
        }
        else
        {
            // 정지 시에는 세대 번호로 무효화되므로 대기 목록에서 따로 빼지 않는다.
            CommandSystem.RegisterSceneStartWaiter(execution);
        }
    }
}
