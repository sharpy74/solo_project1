using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_UNITASK
using System.Threading;
#endif

public static partial class CommandSystem
{
    private enum DataLoadState
    {
        NotLoaded,
        Loading,
        Loaded,
    }

    /// <summary>씬 연결 상태. 시작 요청은 씬 안(Preparing, Started)에서만 받는다.</summary>
    private enum SceneState
    {
        /// <summary>아직 첫 씬에 들어가지 않았다.</summary>
        None,

        /// <summary>씬에 들어왔지만 아직 준비 중이다(OnEnterScene 후).</summary>
        Preparing,

        /// <summary>씬 준비가 끝났다(NotifySceneStarted 후).</summary>
        Started,

        /// <summary>씬을 나와 다음 씬을 기다린다(OnExitScene 후). 이전 씬의 오브젝트는 곧 파괴된다.</summary>
        Exited,
    }

    /// <summary>씬 시작 대기 중인 흐름. 등록 시점의 세대 번호로 유효성을 판단한다.</summary>
    private readonly struct SceneStartWaiter
    {
        public readonly CommandExecution execution;
        public readonly int generation;

        public SceneStartWaiter(CommandExecution execution)
        {
            this.execution = execution;
            generation = execution.Generation;
        }
    }

    /// <summary>export 된 CommandGraphData 에 지정되는 Addressables 라벨.</summary>
    public const string COMMAND_DATA_LABEL = "CommandData";

    private static MonoBehaviour monoBehaviour;
    private static SceneState sceneState;
    private static DataLoadState dataLoadState;

    private static readonly Dictionary<int, CommandGraphData> GRAPH_DATAS = new Dictionary<int, CommandGraphData>(32);
    private static readonly List<int> PENDING_REQUESTS = new List<int>(8);
    private static readonly List<CommandGraphRunner> ACTIVE_RUNNERS = new List<CommandGraphRunner>(8);
    private static readonly Stack<CommandGraphRunner> RUNNER_POOL = new Stack<CommandGraphRunner>(4);
    private static readonly List<SceneStartWaiter> SCENE_START_WAITERS = new List<SceneStartWaiter>(8);

    private static readonly Action<CommandGraphData> ON_DATA_LOADED = RegisterGraphData;
    private static readonly Action<CommandGraphRunner, bool> ON_RUNNER_FINISHED = OnRunnerFinished;
    
    private static readonly Action<WaitForSecondsHandle> ON_RELEASE_WAIT_FOR_SECONDS_HANDLE = OnReleaseWaitForSecondsHandle;
    private static readonly Action<DelayedPauseHandle> ON_RELEASE_DELAYED_PAUSE_HANDLE = OnReleaseDelayedPauseHandle;

    /// <summary>진행 저장소. 프로젝트가 <see cref="SetProgressStore"/> 로 바꾸지 않으면 JSON 파일에 저장한다.</summary>
    private static ICommandProgressStore progressStore = new JsonFileCommandProgressStore();

    /// <summary>프로젝트가 등록한 구현체. 등록하지 않으면 null 이며, 그래프 실행에는 필요 없고 일시정지에만 필요하다.</summary>
    private static ICommandSystemHost host;

    /// <summary>중복 일시정지 횟수. 첫 일시정지와 마지막 해제 때만 host 를 호출한다.</summary>
    private static int pauseCount;

    /// <summary>그래프 데이터의 묶음. 데이터는 씬이 바뀌어도 쓰므로 해제하지 않는다.</summary>
    private static AssetScope graphDataScope;

    private static readonly HashSet<int> EXECUTED_PAUSE_IDENTIFIERS = new HashSet<int>(4);
#if !ENABLE_UNITASK
    private static readonly Queue<WaitForSecondsHandle> WAIT_FOR_SECONDS_HANDLES = new Queue<WaitForSecondsHandle>(8);

    private static readonly Queue<DelayedPauseHandle> DELAYED_PAUSE_HANDLES = new Queue<DelayedPauseHandle>(8);
#endif

    /// <summary>현재 씬의 기초 로드·생성(SceneInstance.OnStart)이 끝났는지.</summary>
    public static bool IsSceneStarted => sceneState == SceneState.Started;

    /// <summary>Addressables 라벨 데이터 로드가 끝났는지.</summary>
    public static bool IsDataLoaded => dataLoadState == DataLoadState.Loaded;

    public static int ActiveRunnerCount => ACTIVE_RUNNERS.Count;

    /// <summary>실행 중인 runner(읽기 전용). 에디터 디버그 표시(그래프 창의 실행 중 노드 하이라이트)가 조회한다.</summary>
    public static IReadOnlyList<CommandGraphRunner> ActiveRunners => ACTIVE_RUNNERS;

    /// <summary>
    /// 실행 중인 노드 중 하나라도 뒤로가기 입력(안드로이드 뒤로가기 버튼, Esc)을 막고 있는지.
    /// 이 시스템은 입력을 읽지 않는다. 뒤로가기를 처리하는 쪽(씬 등)이 처리하기 전에 확인한다.
    /// 부를 때마다 실행 중인 노드를 순회하므로 매 프레임이 아니라 입력이 들어왔을 때 확인한다.
    /// </summary>
    public static bool IsBackInputBlocked
    {
        get
        {
            int loopCount = ACTIVE_RUNNERS.Count;
            for (int i = 0; i < loopCount; i++)
            {
                if (ACTIVE_RUNNERS[i].IsBackInputBlocked)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public static ICommandProgressStore ProgressStore => progressStore;

    /// <summary>프로젝트별 동작을 등록한다. 첫 씬에 들어가기 전에 한 번 호출한다.</summary>
    public static void SetHost(ICommandSystemHost commandSystemHost)
    {
        Debug.Assert(commandSystemHost != null);
        Debug.Assert(pauseCount == 0, "일시정지 중에는 host 를 바꿀 수 없습니다.");

        host = commandSystemHost;
    }

    /// <summary>
    /// 진행 저장소를 바꾼다. 프로젝트의 세이브 시스템에 저장할 때 첫 씬에 들어가기 전에 한 번 호출한다.
    /// 이전 저장소에 있던 기록은 옮기지 않는다.
    /// </summary>
    public static void SetProgressStore(ICommandProgressStore store)
    {
        Debug.Assert(store != null);
        Debug.Assert(ACTIVE_RUNNERS.Count == 0, "그래프 실행 중에는 진행 저장소를 바꿀 수 없습니다.");

        progressStore = store;
    }

    #region 씬 연결

    /// <summary>SceneInstance.PreLoad 에서 호출한다. 코루틴 호스트를 지정하고, 첫 호출 시 데이터 로드를 시작한다.</summary>
    public static void OnEnterScene(MonoBehaviour behaviour)
    {
        monoBehaviour = behaviour;
        sceneState = SceneState.Preparing;

        if (dataLoadState == DataLoadState.NotLoaded)
        {
            LoadGraphDatasAsync().Forget();
        }
    }

    /// <summary>SceneInstance.OnStart 가 끝난 뒤 호출한다. RegisterSceneStartWaiter 로 대기 중인 흐름을 일괄 진행한다.</summary>
    public static void NotifySceneStarted()
    {
        Debug.Assert(sceneState == SceneState.Preparing, $"OnEnterScene 을 부른 뒤 한 번만 호출해야 하며, 씬을 나온 뒤에는 호출하면 안 됩니다. 현재 상태: {sceneState}");

        // 대기 목록 순회 중 새로 진입한 대기 명령이 즉시 진행되도록 먼저 상태를 바꾼다.
        sceneState = SceneState.Started;

        int loopCount = SCENE_START_WAITERS.Count;
        for (int i = 0; i < loopCount; i++)
        {
            SceneStartWaiter waiter = SCENE_START_WAITERS[i];
            if (waiter.execution.IsValid(waiter.generation))
            {
                waiter.execution.Complete(0);
            }
        }

        Debug.Assert(SCENE_START_WAITERS.Count == loopCount, "씬 시작 통지 중 대기 목록이 변경되었습니다.");
        SCENE_START_WAITERS.Clear();
    }

    /// <summary>SceneInstance.Release 에서 호출한다. 실행 중인 runner 를 정지·정리한다. 저장된 진행은 정책에 따라 유지된다.</summary>
    public static void OnExitScene()
    {
        // 시작 요청은 그 씬 안에서만 유효하다. 정지 처리 중에 들어오는 요청도 막도록 먼저 바꾼다.
        sceneState = SceneState.Exited;
        PENDING_REQUESTS.Clear();

        int loopCount = ACTIVE_RUNNERS.Count;
        for (int i = 0; i < loopCount; i++)
        {
            CommandGraphRunner runner = ACTIVE_RUNNERS[i];
            runner.Stop();

            // CommandResetFlag 에 따른 처리는 프로젝트가 정한다. host 가 없으면 진행을 그대로 둔다.
            if (host != null)
            {
                host.OnGraphInterrupted(runner.Data);
            }

            // 스스로 끝난 runner 만 재사용한다(OnRunnerFinished). 여기서 중단된 runner 는 정지가 끝나지 않았을 수 있어 버린다.
            // 명령이 예외를 던졌거나, 명령 안에서 씬을 나가는 경우다.
        }

        Debug.Assert(ACTIVE_RUNNERS.Count == loopCount, "OnGraphInterrupted 안에서 그래프를 시작하면 안 됩니다.");
        ACTIVE_RUNNERS.Clear();

        SCENE_START_WAITERS.Clear();
    }

    /// <summary>
    /// 씬 시작(NotifySceneStarted)까지 흐름을 대기시킨다. 시작되면 출력 0 번으로 진행한다.
    /// 이미 시작된 상태면 등록하지 말고 바로 Complete 를 호출한다(<see cref="IsSceneStarted"/> 로 확인).
    /// 흐름이 정지되면 자동으로 무효가 되므로 따로 해제하지 않는다.
    /// </summary>
    public static void RegisterSceneStartWaiter(CommandExecution execution)
    {
        Debug.Assert(sceneState == SceneState.Preparing, "씬 준비 중에만 대기를 등록할 수 있습니다. 이미 시작된 상태에서는 대기 등록 없이 진행해야 합니다.");
        SCENE_START_WAITERS.Add(new SceneStartWaiter(execution));
    }

    #endregion

    #region 데이터 로드

    private static async UniTaskVoid LoadGraphDatasAsync()
    {
        dataLoadState = DataLoadState.Loading;

        graphDataScope = AddressableBundleLoader.Instance.CreateScope();
        AssetLoadStatus status = await graphDataScope.LoadLabelAsync(COMMAND_DATA_LABEL, ON_DATA_LOADED);
        if (status == AssetLoadStatus.Failed)
        {
            Debug.LogError($"[CommandSystem] '{COMMAND_DATA_LABEL}' 라벨에 로드하지 못한 데이터가 있습니다. 성공한 데이터만 사용합니다.");
        }

        dataLoadState = DataLoadState.Loaded;

        // 로드 완료 전에 들어온 시작 요청을 처리한다.
        // 시작한 그래프가 바로 씬을 나가면 OnExitScene 이 목록을 비우므로 개수를 매번 확인한다.
        for (int i = 0; i < PENDING_REQUESTS.Count; i++)
        {
            StartRunner(PENDING_REQUESTS[i]);
        }
        PENDING_REQUESTS.Clear();
    }

    /// <summary>데이터를 레지스트리에 등록한다. Addressables 로드 콜백에서 호출되며, identifier 중복은 에러로 처리한다.</summary>
    public static void RegisterGraphData(CommandGraphData data)
    {
        // Addressables 로드 결과는 런타임에 실패할 수 있으므로 명시적으로 처리한다.
        if (data == null)
        {
            Debug.LogError($"[CommandSystem] '{COMMAND_DATA_LABEL}' 라벨 데이터 로드에 실패했습니다.");
            return;
        }

        if (GRAPH_DATAS.TryGetValue(data.Identifier, out CommandGraphData registered))
        {
            Debug.LogError($"[CommandSystem] identifier 가 중복됩니다. identifier: {data.Identifier}, 등록됨: {registered.name}, 무시됨: {data.name}");
            return;
        }

        GRAPH_DATAS.Add(data.Identifier, data);
    }

    #endregion

    #region 실행

    /// <summary>
    /// identifier 의 그래프를 시작한다. 시작 위치는 진행 정책과 진행 저장소로 결정한다.
    /// 같은 그래프는 한 번에 하나만 실행한다. 실행 중이면 경고를 남기고 시작하지 않는다.
    /// 데이터 로드 중이면 요청을 보관했다가 로드 완료 후 처리하고 true 를 반환한다. 같은 요청은 하나만 보관한다.
    /// 요청은 그 씬 안에서만 유효하다. 로드가 끝나기 전에 씬을 나가면 보관한 요청을 버린다.
    /// </summary>
    /// <returns>시작(또는 대기열 등록)했으면 true. 씬 밖이거나, 데이터가 없거나, 이미 실행 중이거나, 시작 조건을 만족하지 않으면 false.</returns>
    public static bool CreateNewCommandBehaviour(int identifier)
    {
        switch (sceneState)
        {
            case SceneState.None:
                Debug.LogError($"[CommandSystem] OnEnterScene 을 부르기 전에 시작 요청이 들어왔습니다. identifier: {identifier}");
                return false;

            case SceneState.Exited:
                Debug.LogError($"[CommandSystem] 씬을 나온 뒤에 시작 요청이 들어왔습니다. 새 씬에 들어간 다음 시작하세요. identifier: {identifier}");
                return false;
        }

        if (dataLoadState == DataLoadState.Loading)
        {
            if (!PENDING_REQUESTS.Contains(identifier))
            {
                PENDING_REQUESTS.Add(identifier);
            }
            return true;
        }

        return StartRunner(identifier);
    }

    /// <summary>저장된 진행(SavePoint 위치, 완료 기록)을 지운다. 다음 시작은 처음부터다.</summary>
    public static void ResetProgress(int identifier)
    {
        progressStore.Delete(identifier);
    }

    /// <summary>완료 기록이 있는지. 시작 조건 Once 에서 쓴다.</summary>
    public static bool IsCompleted(int identifier)
    {
        return progressStore.TryLoad(identifier, out CommandProgressRecord record) && record.isCompleted;
    }

    /// <summary>SavePoint 명령에서 호출한다. ResumeFromSavePoint 정책일 때만 위치와 변수 값을 저장한다.</summary>
    internal static void SaveProgress(CommandGraphRunner runner, int savePointIndex)
    {
        CommandGraphData data = runner.Data;
        if (data.ProgressPolicy != CommandProgressPolicy.ResumeFromSavePoint)
        {
            return;
        }

        CommandProgressRecord record = new CommandProgressRecord
        {
            identifier = data.Identifier,
            sourceHash = data.SourceHash,
            savePointIndex = savePointIndex,
            isCompleted = false,
        };
        runner.Variables.WriteTo(record);

        progressStore.Save(record);
    }

    private static bool StartRunner(int identifier)
    {
        if (!GRAPH_DATAS.TryGetValue(identifier, out CommandGraphData data))
        {
            Debug.LogError($"[CommandSystem] 등록된 데이터가 없습니다. identifier: {identifier}");
            return false;
        }

        if (IsGraphRunning(identifier))
        {
            Debug.LogWarning($"[CommandSystem] 이미 실행 중인 그래프라 시작하지 않습니다. identifier: {identifier}");
            return false;
        }

        // beginCondition 이 없으면(null) 항상 시작할 수 있다.
        if (data.BeginCondition != null && !data.BeginCondition.IsBeginAble(data))
        {
            return false;
        }

        CommandProgressRecord resumeRecord = FindResumeRecord(data);
        int startIndex = resumeRecord != null ? resumeRecord.savePointIndex : data.EntryIndex;

        CommandGraphRunner runner = RUNNER_POOL.Count > 0 ? RUNNER_POOL.Pop() : new CommandGraphRunner();
        Debug.Assert(!runner.IsRunning && !runner.IsProcessing, "풀의 runner 가 아직 실행 중입니다.");

        // 동기 명령만으로 이루어진 그래프는 Start 안에서 완료 콜백까지 호출되므로 먼저 등록한다.
        ACTIVE_RUNNERS.Add(runner);
        runner.Start(data, startIndex, resumeRecord, ON_RUNNER_FINISHED);

        return true;
    }

    private static bool IsGraphRunning(int identifier)
    {
        int loopCount = ACTIVE_RUNNERS.Count;
        for (int i = 0; i < loopCount; i++)
        {
            if (ACTIVE_RUNNERS[i].Data.Identifier == identifier)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 재개에 쓸 기록을 찾는다. 기록은 런타임 실패 가능 데이터이므로 불일치는 경고 후 처음부터 시작한다.
    /// </summary>
    private static CommandProgressRecord FindResumeRecord(CommandGraphData data)
    {
        if (data.ProgressPolicy != CommandProgressPolicy.ResumeFromSavePoint)
        {
            return null;
        }

        if (!progressStore.TryLoad(data.Identifier, out CommandProgressRecord record))
        {
            return null;
        }

        if (record.savePointIndex == CommandProgressRecord.NO_SAVE_POINT)
        {
            return null;
        }

        // exportVersion 은 데이터를 지우고 다시 만들면 1 부터 다시 세므로 내용 해시로 비교한다.
        if (record.sourceHash != data.SourceHash)
        {
            Debug.LogWarning($"[CommandSystem] 저장한 뒤 다시 export 되어 데이터 내용이 달라졌습니다. 저장 위치를 쓸 수 없어 처음부터 시작합니다. identifier: {data.Identifier}");
            return null;
        }

        if (record.savePointIndex < 0 || record.savePointIndex >= data.NodeCount || !(data.GetContext(record.savePointIndex) is SavePoint))
        {
            Debug.LogWarning($"[CommandSystem] 저장된 위치가 SavePoint 가 아닙니다. 처음부터 시작합니다. identifier: {data.Identifier}, index: {record.savePointIndex}");
            return null;
        }

        bool isVariableMatched = record.boolValues != null && record.boolValues.Length == data.InitialBoolValues.Length
            && record.intValues != null && record.intValues.Length == data.InitialIntValues.Length
            && record.floatValues != null && record.floatValues.Length == data.InitialFloatValues.Length;
        if (!isVariableMatched)
        {
            Debug.LogWarning($"[CommandSystem] 저장된 그래프 변수 개수가 데이터와 다릅니다. 처음부터 시작합니다. identifier: {data.Identifier}");
            return null;
        }

        return record;
    }

    /// <param name="isCompleted">모든 흐름이 정상 완료되었으면 true. 진입 상한 초과로 중단되었으면 false(진행 기록은 건드리지 않는다).</param>
    private static void OnRunnerFinished(CommandGraphRunner runner, bool isCompleted)
    {
        CommandGraphData data = runner.Data;

        if (isCompleted)
        {
            if (data.BeginCondition != null && data.BeginCondition.RequiresCompletionRecord)
            {
                // 완료 기록만 남긴다. SavePoint 위치는 지워 다음 시작은 처음부터다.
                progressStore.Save(new CommandProgressRecord
                {
                    identifier = data.Identifier,
                    sourceHash = data.SourceHash,
                    savePointIndex = CommandProgressRecord.NO_SAVE_POINT,
                    isCompleted = true,
                });
            }
            else if (data.ProgressPolicy == CommandProgressPolicy.ResumeFromSavePoint)
            {
                // 끝까지 완료했으므로 다음 시작은 처음부터다.
                progressStore.Delete(data.Identifier);
            }
        }

        bool isRemoved = ACTIVE_RUNNERS.Remove(runner);
        Debug.Assert(isRemoved, "활성 목록에 없는 runner 가 완료되었습니다.");
        RUNNER_POOL.Push(runner);
    }

    #endregion

    #region WaitForSeconds

#if ENABLE_UNITASK
    public static async UniTask WaitForSeconds(float seconds, Action<CommandExecution> callback, CommandExecution execution, CancellationTokenSource token)
    {
        int generation = execution.Generation;
        var isCanceled = await UniTask.WaitForSeconds(seconds, false, cancellationToken: token.Token).SuppressCancellationThrow();

        if (!isCanceled && execution.IsValid(generation))
        {
            callback(execution);
        }
    }
#else
    /// <summary>
    /// seconds(실시간) 후 callback 을 호출한다. 그 사이 흐름이 노드를 떠났거나 정지되었으면 호출하지 않는다.
    /// </summary>
    public static WaitForSecondsHandle WaitForSeconds(float seconds, Action<CommandExecution> callback, CommandExecution execution)
    {
        WaitForSecondsHandle handle = RentWaitForSecondsRealtime();
        handle.StartOperation(monoBehaviour, seconds, callback, execution);

        return handle;
    }

    private static WaitForSecondsHandle RentWaitForSecondsRealtime()
    {
        if (WAIT_FOR_SECONDS_HANDLES.Count > 0)
        {
            WaitForSecondsHandle handle = WAIT_FOR_SECONDS_HANDLES.Dequeue();
            return handle;
        }

        return new WaitForSecondsHandle(ON_RELEASE_WAIT_FOR_SECONDS_HANDLE);
    }

    private static void OnReleaseWaitForSecondsHandle(WaitForSecondsHandle handle)
    {
        WAIT_FOR_SECONDS_HANDLES.Enqueue(handle);
    }
#endif

    #endregion

    #region DelayedPause

    public static void SetPauseInternal()
    {
        Debug.Assert(host != null, "일시정지를 쓰려면 SetHost 로 ICommandSystemHost 를 등록해야 합니다.");

        if (pauseCount == 0)
        {
            host.Pause();
        }

        pauseCount++;
    }

    public static void SetResumeInternal()
    {
        Debug.Assert(pauseCount > 0, "일시정지 상태가 아닌데 재개가 호출되었습니다.");

        pauseCount--;
        if (pauseCount == 0)
        {
            host.Resume();
        }
    }

#if ENABLE_UNITASK
        public static async UniTask RegisterDelayedPause(int identifier, float delay, CancellationTokenSource token)
        {
            var isCanceled = await UniTask.WaitForSeconds(delay, false, cancellationToken: token.Token).SuppressCancellationThrow();

            if (!isCanceled)
            {
                EXECUTED_PAUSE_IDENTIFIERS.Add(identifier);
                SetPauseInternal();
            }
        }

        public static void ReleasePause(int identifier)
        {
            if (EXECUTED_PAUSE_IDENTIFIERS.Remove(identifier))
            {
                SetResumeInternal();
            }
        }
#else
    public static DelayedPauseHandle RegisterDelayedPause(int identifier, float delay)
    {
        DelayedPauseHandle handle = RentDelayedPause();
        handle.StartOperation(monoBehaviour, identifier, delay, SetPauseInternal);

        Debug.Assert(!EXECUTED_PAUSE_IDENTIFIERS.Contains(identifier));
        EXECUTED_PAUSE_IDENTIFIERS.Add(identifier);

        return handle;
    }

    private static DelayedPauseHandle RentDelayedPause()
    {
        if (DELAYED_PAUSE_HANDLES.Count > 0)
        {
            DelayedPauseHandle handle = DELAYED_PAUSE_HANDLES.Dequeue();
            return handle;
        }

        return new DelayedPauseHandle(ON_RELEASE_DELAYED_PAUSE_HANDLE);
    }

    private static void OnReleaseDelayedPauseHandle(DelayedPauseHandle handle)
    {
        if (handle.Status == DelayedPauseHandle.OperationStatus.Invoked)
        {
            SetResumeInternal();
        }

        DELAYED_PAUSE_HANDLES.Enqueue(handle);
        EXECUTED_PAUSE_IDENTIFIERS.Remove(handle.Identifier);
    }
#endif

    #endregion
}
