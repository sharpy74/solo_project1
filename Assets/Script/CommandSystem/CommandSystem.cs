using System;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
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
    private static bool isSceneStarted;
    private static DataLoadState dataLoadState;

    private static readonly Dictionary<int, CommandGraphData> GRAPH_DATAS = new Dictionary<int, CommandGraphData>(32);
    private static readonly List<int> PENDING_REQUESTS = new List<int>(8);
    private static readonly List<CommandGraphRunner> ACTIVE_RUNNERS = new List<CommandGraphRunner>(8);
    private static readonly Stack<CommandGraphRunner> RUNNER_POOL = new Stack<CommandGraphRunner>(4);
    private static readonly List<SceneStartWaiter> SCENE_START_WAITERS = new List<SceneStartWaiter>(8);

    private static readonly Action<CommandGraphData> ON_DATA_LOADED = RegisterGraphData;
    private static readonly Action<CommandGraphRunner, bool> ON_RUNNER_FINISHED = OnRunnerFinished;

    private static readonly ICommandProgressStore progressStore = new JsonFileCommandProgressStore();

#if ENABLE_UNITASK
    private static readonly HashSet<int> EXECUTED_PAUSE_IDENTIFIERS = new HashSet<int>(4);
#else
    private static readonly Queue<WaitForSecondsRealtime> WAIT_FOR_SECONDS_REALTIME = new Queue<WaitForSecondsRealtime>(8);
    private static readonly Dictionary<int, Coroutine> EXECUTED_PAUSE_COROUTINES = new Dictionary<int, Coroutine>(4);
#endif

    /// <summary>현재 씬의 기초 로드·생성(SceneInstance.OnStart)이 끝났는지.</summary>
    public static bool IsSceneStarted => isSceneStarted;

    /// <summary>Addressables 라벨 데이터 로드가 끝났는지.</summary>
    public static bool IsDataLoaded => dataLoadState == DataLoadState.Loaded;

    public static int ActiveRunnerCount => ACTIVE_RUNNERS.Count;

    /// <summary>실행 중인 runner(읽기 전용). 에디터 디버그 표시(그래프 창의 실행 중 노드 하이라이트)가 조회한다.</summary>
    public static IReadOnlyList<CommandGraphRunner> ActiveRunners => ACTIVE_RUNNERS;

    public static ICommandProgressStore ProgressStore => progressStore;

    #region 씬 연결

    /// <summary>SceneInstance.PreLoad 에서 호출한다. 코루틴 호스트를 지정하고, 첫 호출 시 데이터 로드를 시작한다.</summary>
    public static void OnEnterScene(MonoBehaviour behaviour)
    {
        monoBehaviour = behaviour;
        isSceneStarted = false;

        if (dataLoadState == DataLoadState.NotLoaded)
        {
            LoadGraphDatasAsync().Forget();
        }
    }

    /// <summary>SceneInstance.OnStart 가 끝난 뒤 호출한다. 대기 중인 WaitEnterScene / SavePoint 흐름을 일괄 진행한다.</summary>
    public static void NotifySceneStarted()
    {
        // 대기 목록 순회 중 새로 진입한 대기 명령이 즉시 진행되도록 먼저 상태를 바꾼다.
        isSceneStarted = true;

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
        // CommandResetFlag 에 값이 추가되면 여기서 runner.Data.ResetFlag 에 따라 분기한다.
        int loopCount = ACTIVE_RUNNERS.Count;
        for (int i = 0; i < loopCount; i++)
        {
            CommandGraphRunner runner = ACTIVE_RUNNERS[i];
            runner.Stop();
            RUNNER_POOL.Push(runner);
        }
        ACTIVE_RUNNERS.Clear();

        SCENE_START_WAITERS.Clear();
        isSceneStarted = false;
    }

    internal static void RegisterSceneStartWaiter(CommandExecution execution)
    {
        Debug.Assert(!isSceneStarted, "씬이 이미 시작된 상태에서는 대기 등록 없이 진행해야 합니다.");
        SCENE_START_WAITERS.Add(new SceneStartWaiter(execution));
    }

    #endregion

    #region 데이터 로드

    private static async UniTaskVoid LoadGraphDatasAsync()
    {
        dataLoadState = DataLoadState.Loading;

        await AddressableBundleLoader.Instance.LoadAssetsAsync(COMMAND_DATA_LABEL, ON_DATA_LOADED);

        dataLoadState = DataLoadState.Loaded;

        // 로드 완료 전에 들어온 시작 요청을 처리한다.
        int loopCount = PENDING_REQUESTS.Count;
        for (int i = 0; i < loopCount; i++)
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
    /// 데이터 로드 중이면 요청을 보관했다가 로드 완료 후 처리하고 true 를 반환한다.
    /// </summary>
    /// <returns>시작(또는 대기열 등록)했으면 true. 데이터가 없거나 시작 조건을 만족하지 않으면 false.</returns>
    public static bool CreateNewCommandBehaviour(int identifier)
    {
        switch (dataLoadState)
        {
            case DataLoadState.NotLoaded:
                Debug.LogError($"[CommandSystem] 데이터 로드 전(OnEnterScene 호출 전)에 시작 요청이 들어왔습니다. identifier: {identifier}");
                return false;

            case DataLoadState.Loading:
                PENDING_REQUESTS.Add(identifier);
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
            exportVersion = data.ExportVersion,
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

        if (record.exportVersion != data.ExportVersion)
        {
            Debug.LogWarning($"[CommandSystem] 데이터가 다시 export 되어 저장 위치가 무효일 수 있습니다. 처음부터 시작합니다. identifier: {data.Identifier}, 저장: {record.exportVersion}, 현재: {data.ExportVersion}");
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
                    exportVersion = data.ExportVersion,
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
    public static Coroutine WaitForSeconds(float seconds, Action<CommandExecution> callback, CommandExecution execution)
    {
        return monoBehaviour.StartCoroutine(DelayedInvoke(seconds, callback, execution, execution.Generation));
    }

    public static void StopWaitForSeconds(Coroutine coroutine)
    {
        monoBehaviour.StopCoroutine(coroutine);
    }

    private static IEnumerator DelayedInvoke(float seconds, Action<CommandExecution> callback, CommandExecution execution, int generation)
    {
        WaitForSecondsRealtime waitForSecondsRealtime = RentWaitForSecondsRealtime(seconds);

        yield return waitForSecondsRealtime;
        WAIT_FOR_SECONDS_REALTIME.Enqueue(waitForSecondsRealtime);

        if (execution.IsValid(generation))
        {
            callback(execution);
        }
    }

    private static WaitForSecondsRealtime RentWaitForSecondsRealtime(float seconds)
    {
        if (WAIT_FOR_SECONDS_REALTIME.Count > 0)
        {
            WaitForSecondsRealtime waitForSecondsRealtime = WAIT_FOR_SECONDS_REALTIME.Dequeue();
            waitForSecondsRealtime.waitTime = seconds;
            waitForSecondsRealtime.Reset();
            return waitForSecondsRealtime;
        }

        return new WaitForSecondsRealtime(seconds);
    }
#endif

    #endregion

    #region DelayedPause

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
    public static void RegisterDelayedPause(int identifier, float delay)
    {
        Coroutine coroutine = monoBehaviour.StartCoroutine(DelayedPause(identifier, delay));

        EXECUTED_PAUSE_COROUTINES.Add(identifier, coroutine);
    }

    public static void ReleasePause(int identifier)
    {
        if (EXECUTED_PAUSE_COROUTINES.TryGetValue(identifier, out Coroutine coroutine))
        {
            if (coroutine == null)
            {
                SetResumeInternal();
            }
            else
            {
                monoBehaviour.StopCoroutine(coroutine);
            }

            EXECUTED_PAUSE_COROUTINES.Remove(identifier);
        }
    }

    private static IEnumerator DelayedPause(int identifier, float delay)
    {
        WaitForSecondsRealtime waitForSecondsRealtime = RentWaitForSecondsRealtime(delay);

        yield return waitForSecondsRealtime;
        WAIT_FOR_SECONDS_REALTIME.Enqueue(waitForSecondsRealtime);

        EXECUTED_PAUSE_COROUTINES[identifier] = null;
        SetPauseInternal();
    }
#endif

    #endregion
}
