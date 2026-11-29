using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그래프 안의 흐름 하나. runner 가 풀링한다.
/// 현재 노드 인덱스, 노드 상태 객체, 방문 이력 스택, fork id 를 보유한다.
/// </summary>
public sealed class CommandExecution
{
    public const int NO_FORK = -1;

    private readonly List<int> history = new List<int>(16);

    private CommandContextState state;
    private bool isActive;
    private bool isStepPending;
    private bool isResumeEntry;

    public CommandGraphRunner Runner { get; }

    /// <summary>현재 노드 인덱스(런타임 데이터 기준).</summary>
    public int CurrentIndex { get; private set; }

    /// <summary>
    /// 노드 진입과 풀 반환 때마다 증가한다. 비동기 콜백은 진입 시점의 값을 보관했다가
    /// <see cref="IsValid"/> 로 확인해, 이미 떠난 노드나 재사용된 흐름에 잘못 통지하지 않게 한다.
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>이 흐름이 속한 Parallel 의 fork id. Parallel 밖이면 <see cref="NO_FORK"/>.</summary>
    public int ForkId { get; internal set; }

    /// <summary>SavePoint 재개로 시작한 첫 노드를 실행 중인지.</summary>
    public bool IsResumeEntry => isResumeEntry;

    public int HistoryCount => history.Count;

    public CommandGraphVariables Variables => Runner.Variables;

    public CommandConditionContext ConditionContext => new CommandConditionContext(Runner.Variables);

    internal CommandContextState State => state;

    internal CommandExecution(CommandGraphRunner runner)
    {
        Runner = runner;
        CurrentIndex = CommandGraphData.NO_TARGET;
        ForkId = NO_FORK;
    }

    public bool IsValid(int generation)
    {
        return isActive && Generation == generation;
    }

    public T GetState<T>() where T : CommandContextState
    {
        Debug.Assert(state is T, $"노드 상태 타입이 다릅니다. 요청: {typeof(T).Name}, 실제: {(state == null ? "null" : state.GetType().Name)}");
        return (T)state;
    }

    /// <summary>현재 노드를 완료하고 지정 출력 포트로 진행한다. 같은 노드에서 중복 호출하면 무시한다.</summary>
    public void Complete(int port)
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.Complete, port);
    }

    /// <summary>
    /// 이력에서 count 만큼 되돌아가 그 노드에 다시 진입한다.
    /// Start 노드, Parallel/Join 경계, SavePoint 재개 지점 이전으로는 되돌릴 수 없다(Assert).
    /// </summary>
    public void Undo(int count)
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.Undo, count);
    }

    /// <summary>Start 노드 전용. 이력에 남기지 않고 출력 0 으로 진행한다.</summary>
    internal void BeginFlow()
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.Begin, 0);
    }

    /// <summary>End 노드 전용. 이 흐름을 종료한다.</summary>
    internal void EndFlow()
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.End, 0);
    }

    /// <summary>Parallel 노드 전용. 출력 포트마다 새 흐름을 만든다.</summary>
    internal void Fork()
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.Fork, 0);
    }

    /// <summary>Join 노드 전용. 도착을 알린다.</summary>
    internal void ArriveJoin(CommandJoinMode mode)
    {
        if (!TryBeginStep())
        {
            return;
        }

        Runner.RequestStep(this, CommandGraphRunner.StepKind.Join, (int)mode);
    }

    private bool TryBeginStep()
    {
        Debug.Assert(isActive, "정지되었거나 풀에 반환된 흐름입니다.");
        if (!isActive || isStepPending)
        {
            return false;
        }

        isStepPending = true;
        return true;
    }

    #region Runner 전용

    internal void Activate(int forkId)
    {
        Debug.Assert(!isActive);

        isActive = true;
        ForkId = forkId;
        Generation++;
    }

    internal void Deactivate()
    {
        Debug.Assert(isActive);
        Debug.Assert(state == null, "상태 객체를 먼저 반환해야 합니다.");

        isActive = false;
        isStepPending = false;
        isResumeEntry = false;
        CurrentIndex = CommandGraphData.NO_TARGET;
        ForkId = NO_FORK;
        history.Clear();
        Generation++;
    }

    internal void BeginNode(int nodeIndex, CommandContextState nodeState)
    {
        Debug.Assert(isActive && state == null);

        CurrentIndex = nodeIndex;
        state = nodeState;
        isStepPending = false;
        Generation++;
    }

    /// <summary>현재 노드의 상태 객체를 떼어 반환한다(풀 반환용).</summary>
    internal CommandContextState DetachState()
    {
        CommandContextState detached = state;
        state = null;
        return detached;
    }

    /// <summary>처리되지 못한 진행 요청을 취소해, 같은 노드에서 다시 요청할 수 있게 한다.</summary>
    internal void CancelStep()
    {
        isStepPending = false;
    }

    internal void MarkResumeEntry()
    {
        isResumeEntry = true;
    }

    internal void ClearResumeEntry()
    {
        isResumeEntry = false;
    }

    internal void PushHistory(int nodeIndex)
    {
        history.Add(nodeIndex);
    }

    /// <summary>이력에서 count 개를 꺼내고, 마지막으로 꺼낸 노드 인덱스를 반환한다.</summary>
    internal int PopHistory(int count)
    {
        Debug.Assert(count > 0 && count <= history.Count);

        int targetPosition = history.Count - count;
        int target = history[targetPosition];
        history.RemoveRange(targetPosition, count);
        return target;
    }

    internal void ClearHistory()
    {
        history.Clear();
    }

    #endregion
}
