using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그래프 1개의 실행 인스턴스(순수 C#). 같은 그래프를 한 번에 하나만 실행하는 제한은 <see cref="CommandSystem"/> 이 맡는다.
/// 실행 상태는 모두 runner 와 <see cref="CommandExecution"/> 가 보유하며 데이터 에셋은 읽기만 한다.
///
/// 진행 요청(Complete / End / Fork / Join)은 대기 큐에 넣고 단일 루프에서 처리한다(트램펄린).
/// OnEnter 안에서 즉시 Complete 가 호출되어도 재귀가 생기지 않는다.
/// </summary>
public sealed class CommandGraphRunner
{
    internal enum StepKind
    {
        Enter,
        Complete,
        End,
        Fork,
        Join,
    }

    private readonly struct PendingStep
    {
        public readonly CommandExecution execution;
        public readonly int generation;
        public readonly StepKind kind;
        public readonly int value;

        public PendingStep(CommandExecution execution, StepKind kind, int value)
        {
            this.execution = execution;
            generation = execution.Generation;
            this.kind = kind;
            this.value = value;
        }
    }

    private readonly struct ForkRecord
    {
        public readonly int parentForkId;
        public readonly int parallelIndex;

        /// <summary>짝 Join All 에 도착한 흐름 수. fork 기록이 지워지면 함께 사라진다.</summary>
        public readonly int arrivalCount;

        public ForkRecord(int parentForkId, int parallelIndex, int arrivalCount = 0)
        {
            this.parentForkId = parentForkId;
            this.parallelIndex = parallelIndex;
            this.arrivalCount = arrivalCount;
        }
    }

    /// <summary>한 프레임에 runner 하나가 노드에 진입할 수 있는 최대 횟수. 넘으면 무한 루프로 보고 정지한다.</summary>
    private const int MAX_ENTER_PER_FRAME = 4096;

    private readonly CommandGraphVariables variables = new CommandGraphVariables();
    private readonly List<CommandExecution> activeFlows = new List<CommandExecution>(8);
    private readonly Stack<CommandExecution> executionPool = new Stack<CommandExecution>(8);
    private readonly Queue<PendingStep> pendingSteps = new Queue<PendingStep>(16);
    private readonly Dictionary<int, ForkRecord> forks = new Dictionary<int, ForkRecord>(4);
    private readonly Dictionary<Type, Stack<CommandContextState>> statePools = new Dictionary<Type, Stack<CommandContextState>>(8);

    /// <summary>하위 fork 기록을 지울 때 쓰는 재사용 버퍼.</summary>
    private readonly List<int> removeForkIds = new List<int>(4);

    /// <summary>
    /// 짝 Parallel 이 없는 Join All 용 노드별 도착 카운트. 발동 후 0 으로 초기화한다(루프 재진입 대응).
    /// 짝이 있는 Join All 은 <see cref="ForkRecord.arrivalCount"/> 로 fork 마다 따로 센다.
    /// </summary>
    private int[] joinArrivals = Array.Empty<int>();

    private CommandGraphData data;
    private Action<CommandGraphRunner, bool> onFinished;
    private int nextForkId;
    private bool isProcessing;
    private bool isStopRequested;
    private bool isAbortRequested;

#if UNITY_EDITOR
    private int enterFrame = -1;
    private int enterCountInFrame;
#endif

    public CommandGraphData Data => data;
    public CommandGraphVariables Variables => variables;
    public bool IsRunning { get; private set; }
    public bool IsProcessing => isProcessing;
    public int ActiveFlowCount => activeFlows.Count;

    /// <summary>활성 흐름 하나가 머물러 있는 노드 인덱스(데이터 기준). 디버그 표시용 읽기 전용 조회.</summary>
    public int GetActiveFlowNodeIndex(int flowIndex)
    {
        Debug.Assert(flowIndex >= 0 && flowIndex < activeFlows.Count, $"흐름 인덱스 범위 밖: {flowIndex}");
        return activeFlows[flowIndex].CurrentIndex;
    }

    /// <summary>활성 흐름이 머물러 있는 노드 중 하나라도 뒤로가기 입력을 막는지.</summary>
    internal bool IsBackInputBlocked
    {
        get
        {
            int loopCount = activeFlows.Count;
            for (int i = 0; i < loopCount; i++)
            {
                // 정지 처리 중에는 이미 노드를 떠난 흐름이 목록에 남아 있을 수 있다.
                int nodeIndex = activeFlows[i].CurrentIndex;
                if (nodeIndex != CommandGraphData.NO_TARGET && data.GetContext(nodeIndex).BlockBackInput)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// 실행을 시작한다.
    /// </summary>
    /// <param name="startIndex">시작 노드 인덱스. 처음부터면 entryIndex, 재개면 SavePoint 인덱스.</param>
    /// <param name="resumeRecord">SavePoint 재개 시 변수 값을 복원할 기록. 처음부터 시작하면 null.</param>
    /// <param name="finishedCallback">
    /// 실행이 스스로 끝났을 때 호출된다. 두 번째 인자는 모든 흐름이 정상 완료되었으면 true,
    /// 진입 상한 초과로 중단되었으면 false. 외부에서 <see cref="Stop"/> 으로 정지한 경우에는 호출되지 않는다.
    /// </param>
    internal void Start(CommandGraphData graphData, int startIndex, CommandProgressRecord resumeRecord, Action<CommandGraphRunner, bool> finishedCallback)
    {
        Debug.Assert(!IsRunning && !isProcessing, "이미 실행 중인 runner 입니다.");
        Debug.Assert(graphData != null && finishedCallback != null);
        Debug.Assert(startIndex >= 0 && startIndex < graphData.NodeCount, $"시작 노드 인덱스 범위 초과: {startIndex}");

        data = graphData;
        onFinished = finishedCallback;
        nextForkId = 0;
#if UNITY_EDITOR
        enterFrame = -1;
#endif
        IsRunning = true;

        variables.Initialize(data);
        if (resumeRecord != null)
        {
            variables.Restore(resumeRecord);
        }

        int nodeCount = data.NodeCount;
        if (joinArrivals.Length < nodeCount)
        {
            joinArrivals = new int[nodeCount];
        }
        else
        {
            Array.Clear(joinArrivals, 0, nodeCount);
        }

        CommandExecution execution = RentExecution(CommandExecution.NO_FORK);
        if (resumeRecord != null)
        {
            execution.MarkResumeEntry();
        }

        pendingSteps.Enqueue(new PendingStep(execution, StepKind.Enter, startIndex));
        ProcessPendingSteps();
    }

    /// <summary>활성 흐름 전부에 OnStop 을 호출하고 정리한다. 처리 루프 중에 호출되면 루프가 끝난 뒤 정지한다.</summary>
    internal void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        if (isProcessing)
        {
            isStopRequested = true;
            return;
        }

        StopInternal();
    }

    internal void RequestStep(CommandExecution execution, StepKind kind, int value)
    {
        Debug.Assert(IsRunning && execution.Runner == this);

        pendingSteps.Enqueue(new PendingStep(execution, kind, value));
        ProcessPendingSteps();
    }

    private void ProcessPendingSteps()
    {
        if (isProcessing)
        {
            return;
        }

        isProcessing = true;

        while (pendingSteps.Count > 0 && !isStopRequested)
        {
            PendingStep step = pendingSteps.Dequeue();

            // 이미 떠난 노드나 정지된 흐름에 대한 요청은 버린다.
            if (!step.execution.IsValid(step.generation))
            {
                continue;
            }

            switch (step.kind)
            {
                case StepKind.Enter:
                    EnterNode(step.execution, step.value);
                    break;

                case StepKind.Complete:
                    CompleteNode(step.execution, step.value);
                    break;

                case StepKind.End:
                    ExitNode(step.execution);
                    ReleaseFlow(step.execution);
                    break;

                case StepKind.Fork:
                    ForkNode(step.execution);
                    break;

                case StepKind.Join:
                    JoinNode(step.execution, (CommandJoinMode)step.value);
                    break;
            }
        }

        isProcessing = false;

        if (isStopRequested)
        {
            // 스스로 중단한 경우(진입 상한 초과)에는 소유자가 정리할 수 있도록 통지한다.
            Action<CommandGraphRunner, bool> callback = isAbortRequested ? onFinished : null;
            StopInternal();
            callback?.Invoke(this, false);
            return;
        }

        if (IsRunning && activeFlows.Count == 0)
        {
            Finish();
        }
    }

    #region 노드 처리

    private void EnterNode(CommandExecution execution, int nodeIndex)
    {
#if UNITY_EDITOR
        if (!CountEnter())
        {
            return;
        }
#endif

        CommandContext context = data.GetContext(nodeIndex);
        execution.BeginNode(nodeIndex, RentState(context));
        int generation = execution.Generation;

        Debug.Log($"OnEnter {context.CommandContextType}, {nodeIndex}", data);
        context.OnEnter(execution);

        if (execution.IsValid(generation))
        {
            execution.ClearResumeEntry();
        }
    }

    private void CompleteNode(CommandExecution execution, int port)
    {
        int target = data.GetOutputTarget(execution.CurrentIndex, port);

        ExitNode(execution);

        if (target == CommandGraphData.NO_TARGET)
        {
            // 연결 없는 출력은 흐름 종료로 취급한다.
            ReleaseFlow(execution);
        }
        else
        {
            EnterNode(execution, target);
        }
    }

    private void ForkNode(CommandExecution execution)
    {
        int nodeIndex = execution.CurrentIndex;
        int portCount = data.GetOutputPortCount(nodeIndex);

        int forkId = nextForkId++;
        forks.Add(forkId, new ForkRecord(execution.ForkId, nodeIndex));

        // 도착한 흐름은 여기서 끝나고, 출력 포트마다 새 흐름이 만들어진다.
        ExitNode(execution);
        ReleaseFlow(execution);

        bool hasChild = false;
        for (int port = 0; port < portCount; port++)
        {
            int target = data.GetOutputTarget(nodeIndex, port);
            if (target == CommandGraphData.NO_TARGET)
            {
                continue;
            }

            hasChild = true;
            EnterNode(RentExecution(forkId), target);
        }

        if (!hasChild)
        {
            forks.Remove(forkId);
        }
    }

    private void JoinNode(CommandExecution execution, CommandJoinMode mode)
    {
        int nodeIndex = execution.CurrentIndex;
        int forkOwner = data.GetForkOwner(nodeIndex);

        // 짝이 지정된 Join 에 fork 흐름이 도착한 경우만 병렬 구간의 끝으로 본다.
        // 짝이 없는 Join 은 Branch 경로 합류 등 단순 합류로 취급해 fork 를 건드리지 않는다.
        bool isForkJoin = forkOwner != CommandGraphData.NO_TARGET && execution.ForkId != CommandExecution.NO_FORK;
        if (isForkJoin)
        {
            Debug.Assert(forks[execution.ForkId].parallelIndex == forkOwner,
                $"Join 과 짝이 맞지 않는 Parallel 흐름이 도착했습니다. join: {nodeIndex}, owner: {forkOwner}, fork parallel: {forks[execution.ForkId].parallelIndex}");
        }

        if (mode == CommandJoinMode.All)
        {
            int arrivalCount = isForkJoin ? AddForkArrival(execution.ForkId) : ++joinArrivals[nodeIndex];
            if (arrivalCount < data.GetIncomingCount(nodeIndex))
            {
                // 먼저 도착한 흐름은 여기서 끝나고, 마지막 흐름이 이어서 진행한다.
                ExitNode(execution);
                ReleaseFlow(execution);
                return;
            }
        }
        else if (isForkJoin)
        {
            // 같은 fork 에 속한 형제 흐름(과 그 하위 fork 흐름)만 정지한다.
            StopForkFlows(execution.ForkId, execution);
        }

        if (isForkJoin)
        {
            // fork 기록을 지우면 그 안의 도착 카운트도 함께 사라진다.
            int forkId = execution.ForkId;
            execution.ForkId = forks[forkId].parentForkId;
            forks.Remove(forkId);
        }
        else
        {
            joinArrivals[nodeIndex] = 0;
        }

        CompleteNode(execution, 0);
    }

    /// <summary>fork 의 짝 Join All 도착 수를 1 늘리고, 늘어난 값을 반환한다.</summary>
    private int AddForkArrival(int forkId)
    {
        ForkRecord record = forks[forkId];
        int arrivalCount = record.arrivalCount + 1;
        forks[forkId] = new ForkRecord(record.parentForkId, record.parallelIndex, arrivalCount);
        return arrivalCount;
    }

    private void StopForkFlows(int forkId, CommandExecution except)
    {
        // 뒤에서부터 돌며 swap-remove 하므로 이미 확인한 원소만 앞으로 옮겨진다.
        for (int i = activeFlows.Count - 1; i >= 0; i--)
        {
            CommandExecution flow = activeFlows[i];
            if (flow == except || !IsInFork(flow.ForkId, forkId))
            {
                continue;
            }

            StopNode(flow);
            ReleaseFlow(flow);
        }

        RemoveDescendantForks(forkId);
    }

    /// <summary>
    /// forkId 안에 중첩된 하위 fork 기록을 모두 지운다. 정지된 흐름이 남긴 Join All 도착 카운트도 함께 사라진다.
    /// forkId 자신의 기록은 <see cref="JoinNode"/> 가 parentForkId 를 읽은 뒤에 지운다.
    /// </summary>
    private void RemoveDescendantForks(int forkId)
    {
        // IsInFork 가 부모 기록을 따라가므로, 대상을 모두 모은 뒤에 지운다.
        removeForkIds.Clear();
        foreach (KeyValuePair<int, ForkRecord> pair in forks)
        {
            if (pair.Key != forkId && IsInFork(pair.Key, forkId))
            {
                removeForkIds.Add(pair.Key);
            }
        }

        int removeCount = removeForkIds.Count;
        for (int i = 0; i < removeCount; i++)
        {
            forks.Remove(removeForkIds[i]);
        }
    }

    private bool IsInFork(int flowForkId, int forkId)
    {
        int current = flowForkId;
        while (current != CommandExecution.NO_FORK)
        {
            if (current == forkId)
            {
                return true;
            }

            current = forks.TryGetValue(current, out ForkRecord record) ? record.parentForkId : CommandExecution.NO_FORK;
        }

        return false;
    }

    private void ExitNode(CommandExecution execution)
    {
        CommandContext context = data.GetContext(execution.CurrentIndex);
        Debug.Log($"OnExit {context.CommandContextType}, {execution.CurrentIndex}", data);
        context.OnExit(execution);
        ReturnState(context, execution.DetachState());
    }

    private void StopNode(CommandExecution execution)
    {
        // 진입 상한 초과로 노드에 들어가지 못한 흐름은 현재 노드가 없다.
        if (execution.CurrentIndex == CommandGraphData.NO_TARGET)
        {
            return;
        }

        CommandContext context = data.GetContext(execution.CurrentIndex);
        Debug.Log($"OnStop {context.CommandContextType}, {execution.CurrentIndex}", data);
        context.OnStop(execution);
        ReturnState(context, execution.DetachState());
    }

#if UNITY_EDITOR
    private bool CountEnter()
    {
        int frame = Time.frameCount;
        if (frame != enterFrame)
        {
            enterFrame = frame;
            enterCountInFrame = 0;
        }

        enterCountInFrame++;
        if (enterCountInFrame > MAX_ENTER_PER_FRAME)
        {
            Debug.Assert(false, $"한 프레임에 노드 진입이 {MAX_ENTER_PER_FRAME} 회를 넘었습니다. 무한 루프로 보고 정지합니다. identifier: {data.Identifier}");
            isStopRequested = true;
            isAbortRequested = true;
            return false;
        }

        return true;
    }
#endif

#endregion

    #region 정지 / 완료

    private void StopInternal()
    {
        isStopRequested = false;
        isAbortRequested = false;

        for (int i = activeFlows.Count - 1; i >= 0; i--)
        {
            CommandExecution flow = activeFlows[i];
            StopNode(flow);
            flow.Deactivate();
            executionPool.Push(flow);
        }

        activeFlows.Clear();
        ClearRunState();
    }

    private void Finish()
    {
        Action<CommandGraphRunner, bool> callback = onFinished;
        ClearRunState();
        callback(this, true);
    }

    private void ClearRunState()
    {
        pendingSteps.Clear();
        forks.Clear();
        onFinished = null;
        IsRunning = false;
    }

    #endregion

    #region 풀

    private CommandExecution RentExecution(int forkId)
    {
        CommandExecution execution = executionPool.Count > 0 ? executionPool.Pop() : new CommandExecution(this);
        execution.Activate(forkId);
        activeFlows.Add(execution);
        return execution;
    }

    private void ReleaseFlow(CommandExecution execution)
    {
        int index = activeFlows.IndexOf(execution);
        Debug.Assert(index >= 0, "활성 목록에 없는 흐름입니다.");

        int lastIndex = activeFlows.Count - 1;
        activeFlows[index] = activeFlows[lastIndex];
        activeFlows.RemoveAt(lastIndex);

        execution.Deactivate();
        executionPool.Push(execution);
    }

    private CommandContextState RentState(CommandContext context)
    {
        if (statePools.TryGetValue(context.GetType(), out Stack<CommandContextState> pool) && pool.Count > 0)
        {
            return pool.Pop();
        }

        return context.CreateState();
    }

    private void ReturnState(CommandContext context, CommandContextState state)
    {
        // 상태가 필요 없는 명령은 null 이다(의도된 상태).
        if (state == null)
        {
            return;
        }

        state.Reset();

        Type type = context.GetType();
        if (!statePools.TryGetValue(type, out Stack<CommandContextState> pool))
        {
            pool = new Stack<CommandContextState>(4);
            statePools.Add(type, pool);
        }
        pool.Push(state);
    }

    #endregion
}
