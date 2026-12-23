using System;
using UnityEngine;

/// <summary>
/// 진입 시 "이 위치"와 그래프 변수 값을 진행 저장소에 기록하고 진행한다.
/// 진행 정책이 ResumeFromSavePoint 인 그래프에서만 저장된다. 병렬 구간(Parallel ~ Join)에는 둘 수 없다.
/// </summary>
[Serializable]
public sealed class SavePoint : CommandContext
{
    /// <summary>재개로 이 노드부터 시작할 때, 씬 준비(SceneInstance.OnStart)가 끝날 때까지 기다린 뒤 진행한다.</summary>
    [SerializeField] private bool waitSceneOnResume = true;

    public override CommandContextType CommandContextType => CommandContextType.SavePoint;
    public override int OutputPortCount => 1;

    public override void OnEnter(CommandExecution execution)
    {
        if (!execution.IsResumeEntry)
        {
            CommandSystem.SaveProgress(execution.Runner, execution.CurrentIndex);
            execution.Complete(0);
            return;
        }

        // 재개 시에는 같은 위치를 다시 저장할 필요가 없다.
        if (waitSceneOnResume && !CommandSystem.IsSceneStarted)
        {
            CommandSystem.RegisterSceneStartWaiter(execution);
        }
        else
        {
            execution.Complete(0);
        }
    }
}
