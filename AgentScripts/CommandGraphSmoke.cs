// CommandGraph 런타임 스모크 테스트 (설계 문서 12장).
// Play Mode 에서 Battle 씬이 시작된 뒤 실행한다:
//   unity command script run --file AgentScripts/CommandGraphSmoke.cs --entry CommandGraphSmoke.Run --timeout 120
// 의도적으로 Assert / 에러 / 경고 로그를 발생시키는 항목이 있다(JSON 파손, 내용 해시 불일치).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CommandGraphSmoke
{
    // ---------- 테스트 전용 명령 ----------

    public sealed class SmokeLog : CommandContext
    {
        public string label;
        public bool appendInt0;

        public override CommandContextType CommandContextType => CommandContextType.End; // 테스트 전용(값 무관)
        public override int OutputPortCount => 1;

        public override void OnEnter(CommandExecution execution)
        {
            LOG.Add(appendInt0 ? label + ":" + execution.Variables.GetInt(0) : label);
            execution.Complete(0);
        }
    }

    /// <summary>시험 전용 대기 명령(실시간). 대기 명령은 프로젝트가 만들므로 모듈에는 없다.</summary>
    public sealed class SmokeWait : CommandContext
    {
        private sealed class State : CommandContextState
        {
            public WaitForSecondsHandle handle;
            public override void Reset() => handle = null;
        }

        private static readonly Action<CommandExecution> ON_WAIT_END = execution => execution.Complete(0);

        public float second;

        public override CommandContextType CommandContextType => CommandContextType.End; // 테스트 전용(값 무관)
        public override int OutputPortCount => 1;
        public override CommandContextState CreateState() => new State();
        public override void OnEnter(CommandExecution execution) => execution.GetState<State>().handle = CommandSystem.WaitForSeconds(second, ON_WAIT_END, execution);
        public override void OnStop(CommandExecution execution) => execution.GetState<State>().handle.StopOperation();
    }

    /// <summary>시험 전용 씬 시작 대기 명령. 프로젝트가 공개 API 만으로 만들 수 있는지도 함께 확인한다.</summary>
    public sealed class SmokeWaitScene : CommandContext
    {
        public override CommandContextType CommandContextType => CommandContextType.End; // 테스트 전용(값 무관)
        public override int OutputPortCount => 1;

        public override void OnEnter(CommandExecution execution)
        {
            if (CommandSystem.IsSceneStarted) execution.Complete(0);
            else CommandSystem.RegisterSceneStartWaiter(execution);
        }
    }

    /// <summary>시험용 host. 호출을 기록하고, 프로젝트 구현체처럼 GameTime 으로 멈춘다.</summary>
    private sealed class SmokeHost : ICommandSystemHost
    {
        public readonly List<string> calls = new List<string>();
        private float speedBeforePause;

        public void Pause()
        {
            calls.Add("pause");
            speedBeforePause = GameTime.GameSpeed;
            GameTime.SetGameSpeed(0.0f);
        }

        public void Resume()
        {
            calls.Add("resume");
            GameTime.SetGameSpeed(speedBeforePause);
        }

        public void OnGraphInterrupted(CommandGraphData data)
        {
            calls.Add(data.Identifier.ToString());
            CommandSystem.ResetProgress(data.Identifier);
        }
    }

    /// <summary>시험 전용 저장소. 파일 대신 메모리에 저장한다.</summary>
    private sealed class SmokeMemoryStore : ICommandProgressStore
    {
        public readonly Dictionary<int, CommandProgressRecord> records = new Dictionary<int, CommandProgressRecord>();

        public bool TryLoad(int identifier, out CommandProgressRecord record) => records.TryGetValue(identifier, out record);
        public void Save(CommandProgressRecord record) => records[record.identifier] = record;
        public void Delete(int identifier) => records.Remove(identifier);
    }

    /// <summary>시험 전용. isBroken 이 켜져 있으면 진입할 때 예외를 던진다.</summary>
    public sealed class SmokeThrow : CommandContext
    {
        public static bool isBroken;

        public override CommandContextType CommandContextType => CommandContextType.End; // 테스트 전용(값 무관)
        public override int OutputPortCount => 1;

        public override void OnEnter(CommandExecution execution)
        {
            if (isBroken) throw new InvalidOperationException("SmokeThrow");
            execution.Complete(0);
        }
    }

    /// <summary>시험 전용. 명령 안에서 씬을 나가는 경우를 흉내 낸다.</summary>
    public sealed class SmokeExitScene : CommandContext
    {
        public override CommandContextType CommandContextType => CommandContextType.End; // 테스트 전용(값 무관)
        public override int OutputPortCount => 1;

        public override void OnEnter(CommandExecution execution)
        {
            CommandSystem.OnExitScene();
            execution.Complete(0);
        }

        public override void OnStop(CommandExecution execution) => LOG.Add("stop");
    }

    // ---------- 그래프 빌더 ----------

    private sealed class G
    {
        public readonly List<CommandContext> nodes = new List<CommandContext>();
        public readonly List<int[]> outs = new List<int[]>();
        public readonly Dictionary<int, int> forkOwners = new Dictionary<int, int>();

        public int Add(CommandContext context)
        {
            nodes.Add(context);
            outs.Add(Enumerable.Repeat(CommandGraphData.NO_TARGET, context.OutputPortCount).ToArray());
            return nodes.Count - 1;
        }

        public void Link(int from, int port, int to) => outs[from][port] = to;

        /// <summary>from 의 0번 포트 → to 순서로 연결한다.</summary>
        public void Chain(params int[] indices)
        {
            for (int i = 0; i + 1 < indices.Length; i++) Link(indices[i], 0, indices[i + 1]);
        }

        public CommandGraphData Build(int identifier, CommandProgressPolicy policy, BeginCommandCondition begin = null, int intCount = 0, int exportVersion = 1, int entry = 0)
        {
            int n = nodes.Count;
            int[] offsets = new int[n + 1];
            for (int i = 0; i < n; i++) offsets[i + 1] = offsets[i] + outs[i].Length;
            int[] targets = outs.SelectMany(o => o).ToArray();
            int[] incoming = new int[n];
            foreach (int t in targets) if (t >= 0) incoming[t]++;
            int[] owners = Enumerable.Repeat(CommandGraphData.NO_TARGET, n).ToArray();
            foreach (var pair in forkOwners) owners[pair.Key] = pair.Value;

            CommandGraphData data = ScriptableObject.CreateInstance<CommandGraphData>();
            data.name = "Smoke_" + identifier;
            data.EditorSetContent(new CommandGraphData.EditorContent
            {
                identifier = identifier,
                progressPolicy = policy,
                entryIndex = entry,
                beginCondition = begin,
                intVariables = new int[intCount],
                contexts = nodes.ToArray(),
                outputOffsets = offsets,
                outputTargets = targets,
                incomingCounts = incoming,
                forkOwners = owners,
                sourceGraphGuid = "smoke",
                sourceHash = "smoke",
                exportVersion = exportVersion,
            });
            return data;
        }
    }

    // ---------- 도우미 ----------

    private static readonly List<string> LOG = new List<string>();
    private static readonly List<string> CAPTURED = new List<string>();
    private static readonly StringBuilder REPORT = new StringBuilder();
    private static int failCount;

    private static T Set<T>(T target, string field, object value)
    {
        FieldInfo info = null;
        for (Type type = target.GetType(); type != null && info == null; type = type.BaseType)
        {
            info = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        if (info == null) throw new Exception($"필드 없음: {target.GetType().Name}.{field}");
        info.SetValue(target, value);
        return target;
    }

    private static SmokeLog Log(string label, bool appendInt0 = false) => new SmokeLog { label = label, appendInt0 = appendInt0 };
    private static SmokeWait Wait(float second) => new SmokeWait { second = second };
    private static Parallel Par(int count) => Set(new Parallel(), "flowCount", count);
    private static Join JoinOf(CommandJoinMode mode) => Set(new Join(), "mode", mode);
    private static Branch BranchOf(CommandCondition condition) => Set(new Branch(), "condition", condition);
    private static ConstantCondition Const(bool value) => Set(new ConstantCondition(), "value", value);
    private static CommandVariableReference Int0 => new CommandVariableReference("v", CommandVariableType.Int, 0);

    private static SetVariable SetInt0(CommandVariableOperation operation, int value)
    {
        SetVariable command = new SetVariable();
        Set(command, "variable", Int0);
        Set(command, "operation", operation);
        Set(command, "intValue", value);
        return command;
    }

    private static VariableCondition Int0Equals(int value)
    {
        VariableCondition condition = new VariableCondition();
        Set(condition, "variable", Int0);
        Set(condition, "compareOperator", CommandCompareOperator.Equal);
        Set(condition, "intValue", value);
        return condition;
    }

    private static void Register(CommandGraphData data)
    {
        var field = typeof(CommandSystem).GetField("GRAPH_DATAS", BindingFlags.Static | BindingFlags.NonPublic);
        var dictionary = (Dictionary<int, CommandGraphData>)field.GetValue(null);
        dictionary.Remove(data.Identifier);
        CommandSystem.RegisterGraphData(data);
    }

    private static void Check(string name, bool condition, string detail = "")
    {
        if (!condition) failCount++;
        REPORT.AppendLine($"[{(condition ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? "  | " + detail : "")}");
    }

    private static string Logs() => string.Join(",", LOG);

    private static void Reset()
    {
        LOG.Clear();
        CAPTURED.Clear();
    }

    /// <summary>씬 이동을 흉내 낸다: 실행 중 runner 정지 → 새 씬 진입 → 씬 시작 통지.</summary>
    private static void SimulateSceneRestart(bool notifyStarted = true)
    {
        CommandSystem.OnExitScene();
        SimulateEnterScene(notifyStarted);
    }

    private static void SimulateEnterScene(bool notifyStarted = true)
    {
        CommandSystem.OnEnterScene(GameManager.Instance.SceneInstance());
        if (notifyStarted) CommandSystem.NotifySceneStarted();
    }

    /// <summary>데이터 로드 중인 상태로 되돌린다. <see cref="FinishDataLoad"/> 를 부를 때까지 IsDataLoaded 가 false 다.</summary>
    private static void SimulateDataLoading()
    {
        FieldInfo field = typeof(CommandSystem).GetField("dataLoadState", BindingFlags.Static | BindingFlags.NonPublic);
        field.SetValue(null, Enum.Parse(field.FieldType, "Loading"));
    }

    /// <summary>실제 로드 함수를 실행해 로드를 끝낸다. 보관된 요청도 여기서 처리된다.</summary>
    private static async Task FinishDataLoad()
    {
        FieldInfo field = typeof(CommandSystem).GetField("dataLoadState", BindingFlags.Static | BindingFlags.NonPublic);
        field.SetValue(null, Enum.Parse(field.FieldType, "NotLoaded"));
        await CommandSystem.LoadGraphDatasAsync();
        await Task.Delay(50);
    }

    private static void OnLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Log) return;
        CAPTURED.Add(type + ": " + message.Split('\n')[0]);
    }

    private static async Task WaitUntil(Func<bool> condition, float timeoutSeconds)
    {
        float end = Time.realtimeSinceStartup + timeoutSeconds;
        while (!condition() && Time.realtimeSinceStartup < end) await Task.Delay(20);
    }

    // ---------- 진입점 ----------

    public static async Task<string> Run()
    {
        REPORT.Clear();
        failCount = 0;
        Application.logMessageReceived += OnLog;

        if (!Application.isPlaying) return "Play Mode 에서 실행해야 합니다.";

        await WaitUntil(() => CommandSystem.IsSceneStarted && CommandSystem.IsDataLoaded, 30.0f);
        SceneInstance scene = GameManager.Instance.SceneInstance();
        Check("실제 씬 흐름: OnStart 후 IsStarted / IsSceneStarted / 데이터 로드 완료",
            scene != null && scene.IsStarted && CommandSystem.IsSceneStarted && CommandSystem.IsDataLoaded,
            $"scene: {(scene == null ? "null" : scene.GetType().Name)}, active runners: {CommandSystem.ActiveRunnerCount}");

        int baseRunners = CommandSystem.ActiveRunnerCount;

        // 1. Parallel → SmokeWait ×2 → Join All → SetVariable → Branch(VariableCondition) → End
        {
            G g = new G();
            int start = g.Add(Log("start"));
            int par = g.Add(Par(2));
            int w1 = g.Add(Wait(0.3f));
            int a = g.Add(Log("a"));
            int w2 = g.Add(Wait(0.6f));
            int b = g.Add(Log("b"));
            int join = g.Add(JoinOf(CommandJoinMode.All));
            int set = g.Add(SetInt0(CommandVariableOperation.Assign, 5));
            int branch = g.Add(BranchOf(Int0Equals(5)));
            int t = g.Add(Log("true"));
            int f = g.Add(Log("false"));
            int end1 = g.Add(new End());
            int end2 = g.Add(new End());
            g.Chain(start, par);
            g.Link(par, 0, w1); g.Chain(w1, a, join);
            g.Link(par, 1, w2); g.Chain(w2, b, join);
            g.Chain(join, set, branch);
            g.Link(branch, Branch.TRUE_PORT, t); g.Chain(t, end1);
            g.Link(branch, Branch.FALSE_PORT, f); g.Chain(f, end2);
            g.forkOwners[join] = par;
            Register(g.Build(90001, CommandProgressPolicy.AlwaysFromStart, intCount: 1));

            Reset();
            bool started = CommandSystem.CreateNewCommandBehaviour(90001);
            int runningAfterStart = CommandSystem.ActiveRunnerCount - baseRunners;
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 3.0f);
            Check("1. Parallel/Wait×2/Join All/SetVariable/Branch(Variable) 순서", started && runningAfterStart == 1 && Logs() == "start,a,b,true", Logs());
            Check("1. 완료 후 runner 정리", CommandSystem.ActiveRunnerCount == baseRunners);

            // 2. 실행 중인 그래프의 재시작은 막고, 명령 인스턴스를 공유하는 다른 그래프는 동시에 독립적으로 실행한다
            Register(g.Build(90025, CommandProgressPolicy.AlwaysFromStart, intCount: 1));
            Reset();
            CommandSystem.CreateNewCommandBehaviour(90001);
            bool restarted = CommandSystem.CreateNewCommandBehaviour(90001);
            bool isWarned = CAPTURED.Any(m => m.StartsWith("Warning") && m.Contains("90001"));
            CommandSystem.CreateNewCommandBehaviour(90025);
            int running = CommandSystem.ActiveRunnerCount - baseRunners;
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 3.0f);
            // 두 runner 의 프레임 내 처리 순서는 보장하지 않으므로 항목별 개수와 각 runner 내부 순서만 확인한다.
            bool isCountMatched = LOG.Count(x => x == "start") == 2 && LOG.Count(x => x == "a") == 2 && LOG.Count(x => x == "b") == 2 && LOG.Count(x => x == "true") == 2;
            bool isOrdered = LOG.IndexOf("a") < LOG.IndexOf("b") && LOG.LastIndexOf("true") == LOG.Count - 1;
            Check("2. 실행 중 재시작은 경고 후 false, 다른 그래프는 동시 실행", !restarted && isWarned && running == 2 && isCountMatched && isOrdered, $"재시작 {restarted}, 경고 {isWarned}, running: {running}, log: {Logs()}");
        }

        // 2-1. Once 도 끝나기 전에는 다시 시작하지 않는다 (BUG-11)
        {
            const int ID = 90023;
            CommandSystem.ResetProgress(ID);
            G g = new G();
            g.Chain(g.Add(Log("reward")), g.Add(Wait(0.2f)), g.Add(new End()));
            Register(g.Build(ID, CommandProgressPolicy.AlwaysFromStart, new OnceBeginCondition()));

            Reset();
            bool first = CommandSystem.CreateNewCommandBehaviour(ID);
            bool second = CommandSystem.CreateNewCommandBehaviour(ID);
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 5.0f);
            CommandSystem.ResetProgress(ID);
            Check("2-1. 실행 중인 Once 그래프는 다시 시작하지 않음", first && !second && Logs() == "reward", $"{first}/{second} {Logs()}");
        }

        // 2-2. 데이터 로드 중에 같은 그래프를 여러 번 요청해도 한 번만 실행한다. 바로 끝나는 그래프도 같다.
        {
            const int ID = 90024;
            G g = new G();
            g.Add(Log("queued"));
            Register(g.Build(ID, CommandProgressPolicy.AlwaysFromStart));

            FieldInfo stateField = typeof(CommandSystem).GetField("dataLoadState", BindingFlags.Static | BindingFlags.NonPublic);
            object loaded = stateField.GetValue(null);
            stateField.SetValue(null, Enum.Parse(stateField.FieldType, "Loading"));
            bool first = CommandSystem.CreateNewCommandBehaviour(ID);
            bool second = CommandSystem.CreateNewCommandBehaviour(ID);
            stateField.SetValue(null, loaded);

            var pending = (List<int>)typeof(CommandSystem).GetField("PENDING_REQUESTS", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            int queuedCount = pending.Count(identifier => identifier == ID);
            pending.RemoveAll(identifier => identifier == ID);
            Check("2-2. 로드 중 같은 요청은 한 번만 대기", first && second && queuedCount == 1, $"{first}/{second} 대기 {queuedCount}");
        }

        // 3. Join Any: 먼저 도착한 흐름만 진행, 형제 흐름 정지
        {
            G g = new G();
            int par = g.Add(Par(2));
            int w1 = g.Add(Wait(0.2f));
            int fast = g.Add(Log("fast"));
            int w2 = g.Add(Wait(0.8f));
            int slow = g.Add(Log("slow"));
            int join = g.Add(JoinOf(CommandJoinMode.Any));
            int after = g.Add(Log("after"));
            g.Link(par, 0, w1); g.Chain(w1, fast, join);
            g.Link(par, 1, w2); g.Chain(w2, slow, join);
            g.Chain(join, after);
            g.forkOwners[join] = par;
            Register(g.Build(90002, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90002);
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 2.0f);
            bool finishedEarly = CommandSystem.ActiveRunnerCount == baseRunners;
            await Task.Delay(900);
            Check("3. Join Any 형제 흐름 정지", finishedEarly && Logs() == "fast,after", Logs());
        }

        // 4. Branch ConstantCondition true / false (동기 명령만 → Start 안에서 완료)
        {
            G g = new G();
            int b1 = g.Add(BranchOf(Const(true)));
            int ct = g.Add(Log("ct"));
            int cf = g.Add(Log("cf"));
            int b2 = g.Add(BranchOf(Const(false)));
            int ct2 = g.Add(Log("ct2"));
            int cf2 = g.Add(Log("cf2"));
            g.Link(b1, 0, ct); g.Link(b1, 1, cf);
            g.Chain(ct, b2); g.Chain(cf, b2);
            g.Link(b2, 0, ct2); g.Link(b2, 1, cf2);
            Register(g.Build(90003, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90003);
            Check("4. ConstantCondition true/false, 동기 완료", Logs() == "ct,cf2" && CommandSystem.ActiveRunnerCount == baseRunners, Logs());
        }

        // 5-2. Start 노드(7단계): 바로 다음 노드로 진행. 미연결 Start 는 즉시 완료.
        {
            G g = new G();
            int start = g.Add(new Start());
            int log = g.Add(Log("s1"));
            g.Chain(start, log, g.Add(new End()));
            Register(g.Build(90006, CommandProgressPolicy.AlwaysFromStart, entry: start));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90006);
            Check("5-2. Start → 다음 노드 진행, 동기 완료", Logs() == "s1" && CommandSystem.ActiveRunnerCount == baseRunners, Logs());

            G e = new G();
            e.Add(new Start());
            Register(e.Build(90008, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            bool begun = CommandSystem.CreateNewCommandBehaviour(90008);
            Check("5-4. 미연결 Start 는 즉시 완료", begun && CommandSystem.ActiveRunnerCount == baseRunners);
        }

        // 6. SavePoint / ResumeFromSavePoint / ResetProgress / 내용 해시 / JSON 파손
        {
            const int ID = 90010;
            G g = new G();
            g.Chain(g.Add(Log("begin")), g.Add(SetInt0(CommandVariableOperation.Add, 1)), g.Add(new SavePoint()), g.Add(Log("after", true)), g.Add(Wait(10.0f)), g.Add(new End()));
            CommandGraphData data = g.Build(ID, CommandProgressPolicy.ResumeFromSavePoint, intCount: 1);
            Register(data);

            var store = (JsonFileCommandProgressStore)CommandSystem.ProgressStore;
            string path = store.GetFilePath(ID);
            CommandSystem.ResetProgress(ID);

            Reset();
            CommandSystem.CreateNewCommandBehaviour(ID);
            bool saved = store.TryLoad(ID, out CommandProgressRecord record);
            Check("6a. 첫 실행: 처음부터, SavePoint 저장(위치·변수)", Logs() == "begin,after:1" && saved && record.savePointIndex == 2 && record.intValues.Length == 1 && record.intValues[0] == 1,
                $"{Logs()} / saved: {saved} / {(saved ? JsonUtility.ToJson(record) : "")}");

            // 씬 종료 → 다음 씬 로딩 중 재개 요청 → waitSceneOnResume 으로 대기 → 씬 시작 통지 후 진행
            Reset();
            SimulateSceneRestart(false);
            CommandSystem.CreateNewCommandBehaviour(ID);
            string beforeNotify = Logs();
            CommandSystem.NotifySceneStarted();
            Check("6b. 재개: SavePoint 부터, 변수 복원, 씬 시작까지 대기", beforeNotify == "" && Logs() == "after:1", $"before: '{beforeNotify}', after: '{Logs()}'");

            Reset();
            SimulateSceneRestart();
            CommandSystem.ResetProgress(ID);
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6c. ResetProgress 후 처음부터", Logs() == "begin,after:1", Logs());

            Reset();
            SimulateSceneRestart();
            Set(data, "sourceHash", "changed");
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6d. 버전이 같아도 내용 해시가 다르면 경고 후 처음부터 (BUG-13)", Logs() == "begin,after:1" && CAPTURED.Any(m => m.StartsWith("Warning") && m.Contains("export")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

            Reset();
            SimulateSceneRestart();
            Set(data, "exportVersion", 2);
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6d-1. 버전이 달라도 내용 해시가 같으면 이어서", Logs() == "after:1" && !CAPTURED.Any(m => m.Contains("export")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

            Reset();
            SimulateSceneRestart();
            string oldJson = File.ReadAllText(path);
            File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(oldJson, "\"sourceHash\"\\s*:\\s*\"changed\"", "\"exportVersion\":2"));
            bool isReplaced = File.ReadAllText(path) != oldJson;
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6d-2. 해시가 없는 옛 저장 기록 → 경고 후 처음부터", isReplaced && Logs() == "begin,after:1" && CAPTURED.Any(m => m.StartsWith("Warning") && m.Contains("export")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

            Reset();
            SimulateSceneRestart();
            File.WriteAllText(path, "{ broken json");
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6e. JSON 파손 → 에러 로그 후 처음부터", Logs() == "begin,after:1" && CAPTURED.Any(m => m.StartsWith("Error") && m.Contains("CommandProgress")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

            SimulateSceneRestart();
            CommandSystem.ResetProgress(ID);
            Check("6f. 임시 파일 잔존 없음", !File.Exists(path + ".tmp"));
        }

        // 7. AlwaysFromStart: SavePoint 가 있어도 파일을 만들지 않음
        {
            const int ID = 90011;
            G g = new G();
            g.Chain(g.Add(new SavePoint()), g.Add(Log("x")));
            Register(g.Build(ID, CommandProgressPolicy.AlwaysFromStart));
            var store = (JsonFileCommandProgressStore)CommandSystem.ProgressStore;
            CommandSystem.ResetProgress(ID);

            Reset();
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("7. AlwaysFromStart 는 저장 파일 없음", Logs() == "x" && !File.Exists(store.GetFilePath(ID)), Logs());
        }

        // 8. 시작 조건 Once (AlwaysFromStart 와 함께: 완료 기록만 저장)
        {
            const int ID = 90012;
            G g = new G();
            g.Chain(g.Add(Log("once")), g.Add(new End()));
            Register(g.Build(ID, CommandProgressPolicy.AlwaysFromStart, new OnceBeginCondition()));
            CommandSystem.ResetProgress(ID);

            Reset();
            bool first = CommandSystem.CreateNewCommandBehaviour(ID);
            bool completed = CommandSystem.IsCompleted(ID);
            bool second = CommandSystem.CreateNewCommandBehaviour(ID);
            CommandSystem.ResetProgress(ID);
            bool third = CommandSystem.CreateNewCommandBehaviour(ID);
            CommandSystem.ResetProgress(ID);
            Check("8. Once: 완료 후 재시작 불가, ResetProgress 후 가능", first && completed && !second && third && Logs() == "once,once", $"{first}/{completed}/{second}/{third} {Logs()}");
        }

        // 8-1 ~ 8-3. 저장소 교체: 저장·재개·완료 기록이 모두 등록한 저장소로만 간다. 끝나면 되돌린다.
        {
            const int RESUME_ID = 90021;
            const int ONCE_ID = 90022;
            ICommandProgressStore originalStore = CommandSystem.ProgressStore;
            string resumePath = ((JsonFileCommandProgressStore)originalStore).GetFilePath(RESUME_ID);
            string oncePath = ((JsonFileCommandProgressStore)originalStore).GetFilePath(ONCE_ID);
            CommandSystem.ResetProgress(RESUME_ID);
            CommandSystem.ResetProgress(ONCE_ID);
            SimulateSceneRestart();

            SmokeMemoryStore memory = new SmokeMemoryStore();
            Reset();
            CommandSystem.SetProgressStore(memory);
            bool cleanSwap = CAPTURED.Count == 0 && ReferenceEquals(CommandSystem.ProgressStore, memory);

            G resume = new G();
            resume.Chain(resume.Add(Log("begin")), resume.Add(SetInt0(CommandVariableOperation.Add, 1)), resume.Add(new SavePoint()), resume.Add(SetInt0(CommandVariableOperation.Add, 1)), resume.Add(Log("after", true)), resume.Add(Wait(10.0f)));
            Register(resume.Build(RESUME_ID, CommandProgressPolicy.ResumeFromSavePoint, intCount: 1));
            CommandSystem.CreateNewCommandBehaviour(RESUME_ID);
            SimulateSceneRestart();
            CommandSystem.CreateNewCommandBehaviour(RESUME_ID);
            SimulateSceneRestart();
            CommandSystem.CreateNewCommandBehaviour(RESUME_ID);
            Check("8-1. 저장소 교체: 등록한 저장소에 저장하고 거기서 재개, JSON 파일 없음",
                cleanSwap && Logs() == "begin,after:2,after:2,after:2" && memory.records.ContainsKey(RESUME_ID) && !File.Exists(resumePath), Logs());

            G once = new G();
            once.Chain(once.Add(Log("once")), once.Add(new End()));
            Register(once.Build(ONCE_ID, CommandProgressPolicy.AlwaysFromStart, new OnceBeginCondition()));
            bool first = CommandSystem.CreateNewCommandBehaviour(ONCE_ID);
            bool second = CommandSystem.CreateNewCommandBehaviour(ONCE_ID);
            bool completed = CommandSystem.IsCompleted(ONCE_ID) && !File.Exists(oncePath);
            CommandSystem.ResetProgress(ONCE_ID);
            Check("8-2. 저장소 교체: Once 완료 기록과 ResetProgress", first && !second && completed && !memory.records.ContainsKey(ONCE_ID), $"{first}/{second}/{completed}");

            Reset();
            CommandSystem.SetProgressStore(memory);
            Check("8-3. 그래프 실행 중 교체는 Assert", CAPTURED.Any(m => m.StartsWith("Assert") && m.Contains("진행 저장소")), string.Join(" / ", CAPTURED));

            SimulateSceneRestart();
            CommandSystem.SetProgressStore(originalStore);
        }

        // 9. 씬 시작 대기(프로젝트가 만드는 WaitEnterScene 과 같은 방식)
        {
            G g = new G();
            g.Chain(g.Add(new SmokeWaitScene()), g.Add(Log("entered")));
            Register(g.Build(90013, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90013);
            string started = Logs();

            Reset();
            SimulateSceneRestart(false);
            CommandSystem.CreateNewCommandBehaviour(90013);
            string waiting = Logs();
            CommandSystem.NotifySceneStarted();
            Check("9. 씬 시작 대기: 씬 시작 전 대기, 통지 후 진행, 시작 후면 즉시", started == "entered" && waiting == "" && Logs() == "entered", $"'{started}' '{waiting}' '{Logs()}'");
        }

        // 10. 무한 루프 진입 상한 → Assert 후 중단, 레지스트리 정리
        {
            G g = new G();
            int l1 = g.Add(Log("l1"));
            int l2 = g.Add(Log("l2"));
            g.Link(l1, 0, l2);
            g.Link(l2, 0, l1);
            Register(g.Build(90014, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90014);
            bool asserted = CAPTURED.Any(m => m.StartsWith("Assert") && m.Contains("무한 루프"));
            Check("10. 진입 상한 초과 시 Assert 후 중단·정리", asserted && CommandSystem.ActiveRunnerCount == baseRunners, $"entries: {LOG.Count}, runners: {CommandSystem.ActiveRunnerCount}");
        }

        // 10-1. 뒤로가기 차단: 머물러 있는 노드의 값만 반영한다
        {
            G g = new G();
            SmokeWait block = Set(Wait(0.3f), "blockBackInput", true);
            g.Chain(g.Add(block), g.Add(Wait(0.3f)));
            Register(g.Build(90016, CommandProgressPolicy.AlwaysFromStart));

            bool before = CommandSystem.IsBackInputBlocked;
            CommandSystem.CreateNewCommandBehaviour(90016);
            bool onBlockNode = CommandSystem.IsBackInputBlocked;
            CommandGraphRunner runner = CommandSystem.ActiveRunners[CommandSystem.ActiveRunnerCount - 1];
            await WaitUntil(() => runner.ActiveFlowCount > 0 && runner.GetActiveFlowNodeIndex(0) == 1, 2.0f);
            bool onNextNode = CommandSystem.IsBackInputBlocked;
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 2.0f);
            Check("10-1. 뒤로가기 차단: 켠 노드에서만 true, 다음 노드·완료 후 false",
                !before && onBlockNode && !onNextNode && !CommandSystem.IsBackInputBlocked, $"{before}/{onBlockNode}/{onNextNode}/{CommandSystem.IsBackInputBlocked}");
        }

        // 10-2. 뒤로가기 차단: 병렬 흐름 중 하나만 켜도 true, 씬을 나가면 false
        {
            G g = new G();
            int par = g.Add(Par(2));
            g.Link(par, 0, g.Add(Wait(30.0f)));
            g.Link(par, 1, g.Add(Set(Wait(30.0f), "blockBackInput", true)));
            Register(g.Build(90017, CommandProgressPolicy.AlwaysFromStart));

            CommandSystem.CreateNewCommandBehaviour(90017);
            bool inParallel = CommandSystem.IsBackInputBlocked;
            SimulateSceneRestart();
            Check("10-2. 뒤로가기 차단: 병렬 중 하나만 켜도 true, 씬을 나가면 false", inParallel && !CommandSystem.IsBackInputBlocked, $"{inParallel}/{CommandSystem.IsBackInputBlocked}");
        }

        // 11 ~ 11-2 는 host 가 필요하다. 프로젝트에 등록된 host 가 없을 수 있으므로 시험용으로 바꾸고 끝나면 되돌린다.
        FieldInfo hostField = typeof(CommandSystem).GetField("host", BindingFlags.Static | BindingFlags.NonPublic);
        object originalHost = hostField.GetValue(null);
        SmokeHost host = new SmokeHost();
        CommandSystem.SetHost(host);

        // 11. 일시정지: GameTime, 중복 카운트, 직전 속도 복원
        {
            GameTime.SetGameSpeed(0.5f);
            CommandSystem.SetPauseInternal();
            CommandSystem.SetPauseInternal();
            float paused = GameTime.GameSpeed;
            CommandSystem.SetResumeInternal();
            float stillPaused = GameTime.GameSpeed;
            CommandSystem.SetResumeInternal();
            float resumed = GameTime.GameSpeed;
            GameTime.SetGameSpeed(1.0f);
            Check("11. 일시정지 카운트·직전 속도 복원", paused == 0.0f && stillPaused == 0.0f && resumed == 0.5f, $"{paused}/{stillPaused}/{resumed}");
        }

        // 11-1. host 호출: 겹친 일시정지는 한 번씩만, 씬을 나갈 때 실행 중이던 그래프마다 통지
        {
            host.calls.Clear();

            CommandSystem.SetPauseInternal();
            CommandSystem.SetPauseInternal();
            CommandSystem.SetResumeInternal();
            CommandSystem.SetResumeInternal();

            G finished = new G();
            finished.Add(Log("done"));
            Register(finished.Build(90018, CommandProgressPolicy.AlwaysFromStart));
            G waiting = new G();
            waiting.Chain(waiting.Add(new SavePoint()), waiting.Add(Wait(30.0f)));
            Register(waiting.Build(90019, CommandProgressPolicy.ResumeFromSavePoint));

            CommandSystem.CreateNewCommandBehaviour(90018);
            CommandSystem.CreateNewCommandBehaviour(90019);
            bool saved = CommandSystem.ProgressStore.TryLoad(90019, out _);
            SimulateSceneRestart();
            bool reset = !CommandSystem.ProgressStore.TryLoad(90019, out _);

            Check("11-1. host: 일시정지·재개 1회씩, 중단된 그래프만 통지, 진행 초기화 가능",
                string.Join(",", host.calls) == "pause,resume,90019" && saved && reset,
                $"{string.Join(",", host.calls)} / saved {saved}, reset {reset}");
        }

        // 11-2. RegisterDelayedPause 로 실제 게임 속도를 멈췄다가 되돌린다
        {
            GameTime.SetGameSpeed(1.0f);
            DelayedPauseHandle handle = CommandSystem.RegisterDelayedPause(90020, 0.1f);
            float beforeDelay = GameTime.GameSpeed;
            await WaitUntil(() => handle.Status == DelayedPauseHandle.OperationStatus.Invoked, 2.0f);
            float paused = GameTime.GameSpeed;
            handle.StopOperation();
            Check("11-2. 지연 일시정지와 해제", beforeDelay == 1.0f && paused == 0.0f && GameTime.GameSpeed == 1.0f, $"{beforeDelay}/{paused}/{GameTime.GameSpeed}");
        }

        hostField.SetValue(null, originalHost);

        // 12. 실제 씬 전환: Release → OnExitScene 으로 runner 정리, 새 씬 OnStart 후 IsSceneStarted
        {
            G g = new G();
            g.Chain(g.Add(Wait(30.0f)), g.Add(Log("never")));
            Register(g.Build(90015, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90015);
            int before = CommandSystem.ActiveRunnerCount;
            SceneInstance oldScene = GameManager.Instance.SceneInstance();
            GameManager.Instance.LoadScene("Battle");
            await WaitUntil(() => GameManager.Instance.SceneInstance() != oldScene && CommandSystem.IsSceneStarted, 20.0f);
            SceneInstance newScene = GameManager.Instance.SceneInstance();
            Check("12. 씬 전환 시 runner 정지·정리, 새 씬 시작 통지",
                before == baseRunners + 1 && CommandSystem.ActiveRunnerCount == 0 && newScene != oldScene && newScene.IsStarted && CommandSystem.IsSceneStarted,
                $"before: {before}, after: {CommandSystem.ActiveRunnerCount}, sceneStarted: {CommandSystem.IsSceneStarted}");
        }

        // 13. 명령이 예외를 던져도 씬을 나간 뒤 다른 그래프로 번지지 않는다 (BUG-06)
        {
            G broken = new G();
            broken.Chain(broken.Add(Log("enter")), broken.Add(new SmokeThrow()), broken.Add(Log("passed")));
            Register(broken.Build(90026, CommandProgressPolicy.AlwaysFromStart));
            G normal = new G();
            normal.Chain(normal.Add(Log("normal")), normal.Add(new End()));
            Register(normal.Build(90027, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            SmokeThrow.isBroken = true;
            bool isThrown = false;
            try { CommandSystem.CreateNewCommandBehaviour(90026); }
            catch (InvalidOperationException) { isThrown = true; }
            SmokeThrow.isBroken = false;

            SimulateSceneRestart();
            CommandSystem.CreateNewCommandBehaviour(90027);
            Check("13-1. 예외 후 씬을 나가면 첫 그래프도 정상 실행", isThrown && Logs() == "enter,normal" && CommandSystem.ActiveRunnerCount == 0, $"{isThrown} {Logs()} / {string.Join(" / ", CAPTURED)}");

            SimulateSceneRestart();
            Reset();
            bool restarted = CommandSystem.CreateNewCommandBehaviour(90026);
            Check("13-2. 예외가 났던 그래프도 다시 시작", restarted && Logs() == "enter,passed" && CommandSystem.ActiveRunnerCount == 0, $"{restarted} {Logs()}");
            SimulateSceneRestart();
        }

        // 14. 명령 안에서 씬을 나가면 다음 노드로 가지 않고 정리되며, 이후 그래프는 정상 실행된다
        {
            G g = new G();
            g.Chain(g.Add(new SmokeExitScene()), g.Add(Log("never")));
            Register(g.Build(90028, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90028);
            int activeCount = CommandSystem.ActiveRunnerCount;
            SimulateEnterScene();
            CommandSystem.CreateNewCommandBehaviour(90027);
            Check("14. 명령 안에서 씬 나가기", activeCount == 0 && Logs() == "stop,normal" && CAPTURED.Count == 0, $"{activeCount} {Logs()} / {string.Join(" / ", CAPTURED)}");
        }

        // 16. 로드 중에 받은 시작 요청은 그 씬 안에서만 유효하다 (BUG-12)
        {
            Reset();
            SimulateDataLoading();
            bool isQueued = CommandSystem.CreateNewCommandBehaviour(90027) && !CommandSystem.IsDataLoaded && Logs() == "";
            await FinishDataLoad();
            Check("16-1. 로드 중 요청은 로드가 끝나면 시작", isQueued && Logs() == "normal", $"{isQueued} {Logs()}");

            Reset();
            SimulateDataLoading();
            isQueued = CommandSystem.CreateNewCommandBehaviour(90027);
            SimulateSceneRestart();
            await FinishDataLoad();
            Check("16-2. 로드가 끝나기 전에 씬을 옮기면 이전 씬의 요청은 버림", isQueued && CommandSystem.IsDataLoaded && Logs() == "", $"{isQueued} '{Logs()}'");

            Reset();
            SimulateDataLoading();
            CommandSystem.CreateNewCommandBehaviour(90028);
            CommandSystem.CreateNewCommandBehaviour(90027);
            await FinishDataLoad();
            SimulateEnterScene();
            Check("16-3. 보관된 첫 그래프가 씬을 나가면 나머지 요청은 버림", Logs() == "stop" && !CAPTURED.Any(m => m.StartsWith("Exception")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");
        }

        // 17. 씬 밖에서는 시작하지 않는다 (BUG-05)
        {
            Reset();
            CommandSystem.OnExitScene();
            bool started = CommandSystem.CreateNewCommandBehaviour(90027);
            bool isLogged = CAPTURED.Any(m => m.StartsWith("Error") && m.Contains("씬을 나온 뒤"));
            Check("17-1. 씬을 나온 뒤에는 시작을 거절", !started && isLogged && Logs() == "", $"{started} {isLogged} '{Logs()}' / {string.Join(" / ", CAPTURED)}");

            Reset();
            CommandSystem.NotifySceneStarted();
            Check("17-1b. 씬을 나온 뒤의 시작 통지는 Assert 로 알림", CAPTURED.Count == 1 && CAPTURED[0].StartsWith("Assert") && CAPTURED[0].Contains("Exited"), string.Join(" / ", CAPTURED));

            Reset();
            SimulateEnterScene(false);
            bool startedWhilePreparing = CommandSystem.CreateNewCommandBehaviour(90027);
            CommandSystem.NotifySceneStarted();
            Check("17-2. 새 씬에 들어가면 준비 중이어도 시작", startedWhilePreparing && Logs() == "normal", $"{startedWhilePreparing} {Logs()}");

            FieldInfo stateField = typeof(CommandSystem).GetField("sceneState", BindingFlags.Static | BindingFlags.NonPublic);
            Reset();
            if (stateField != null) stateField.SetValue(null, Enum.ToObject(stateField.FieldType, 0));
            started = CommandSystem.CreateNewCommandBehaviour(90027);
            Check("17-3. 첫 씬에 들어가기 전에는 시작을 거절", !started && Logs() == "" && CAPTURED.Any(m => m.StartsWith("Error") && m.Contains("OnEnterScene")), $"{started} '{Logs()}' / {string.Join(" / ", CAPTURED)}");
            SimulateEnterScene();

            // 실제 씬 이동: 이동을 부른 프레임에 대기 그래프를 시작해도, 이후 씬 이동이 막히지 않는다.
            G g = new G();
            g.Chain(g.Add(Wait(0.3f)), g.Add(Log("never")));
            Register(g.Build(90031, CommandProgressPolicy.AlwaysFromStart));
            Reset();
            SceneInstance firstScene = GameManager.Instance.SceneInstance();
            GameManager.Instance.LoadScene("Battle");
            started = CommandSystem.CreateNewCommandBehaviour(90031);
            await WaitUntil(() => GameManager.Instance.SceneInstance() != firstScene && CommandSystem.IsSceneStarted, 20.0f);
            SceneInstance secondScene = GameManager.Instance.SceneInstance();
            string moveError = "";
            try { GameManager.Instance.LoadScene("Battle"); }
            catch (Exception exception) { moveError = exception.GetType().Name; }
            await WaitUntil(() => GameManager.Instance.SceneInstance() != secondScene && CommandSystem.IsSceneStarted, 5.0f);
            Check("17-4. 실제 씬 이동 직후 시작 요청이 이후 씬 이동을 막지 않음", !started && moveError == "" && secondScene != firstScene && GameManager.Instance.SceneInstance() != secondScene && CommandSystem.ActiveRunnerCount == 0,
                $"{started} '{moveError}' active: {CommandSystem.ActiveRunnerCount}");
        }

        // 15. 실제 씬 왕복(Battle → Title → Battle): 돌아와서 시작하면 마지막 SavePoint 부터, 저장이 없으면 처음부터
        {
            const int SAVED_ID = 90029;
            const int UNSAVED_ID = 90030;
            CommandSystem.ResetProgress(SAVED_ID);
            CommandSystem.ResetProgress(UNSAVED_ID);
            G saved = new G();
            saved.Chain(saved.Add(Log("begin")), saved.Add(SetInt0(CommandVariableOperation.Add, 1)), saved.Add(new SavePoint()), saved.Add(SetInt0(CommandVariableOperation.Add, 10)), saved.Add(Log("after", true)), saved.Add(Wait(60.0f)));
            Register(saved.Build(SAVED_ID, CommandProgressPolicy.ResumeFromSavePoint, intCount: 1));
            G unsaved = new G();
            unsaved.Chain(unsaved.Add(Log("first")), unsaved.Add(Wait(60.0f)), unsaved.Add(new SavePoint()));
            Register(unsaved.Build(UNSAVED_ID, CommandProgressPolicy.ResumeFromSavePoint));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(SAVED_ID);
            CommandSystem.CreateNewCommandBehaviour(UNSAVED_ID);
            string beforeMove = Logs();

            // Title 은 들어가자마자 스스로 Battle 로 넘어가므로, 거쳐 간 씬을 기록해 확인한다.
            // Title 은 원래 게임 시작 때 한 번만 쓰는 씬이라, 다시 들어가면 GameManager 가 하나 더 생겨 Battle 이 두 번 로드된다. 그래서 순서만 보고, 이 시험은 맨 끝에 둔다.
            List<string> visitedScenes = new List<string>();
            UnityEngine.Events.UnityAction<Scene, Scene> onSceneChanged = (current, next) => visitedScenes.Add(next.name);
            SceneInstance oldScene = GameManager.Instance.SceneInstance();
            SceneManager.activeSceneChanged += onSceneChanged;
            GameManager.Instance.LoadScene("Title");
            await WaitUntil(() => GameManager.Instance.SceneInstance() is Battle battle && battle != oldScene && CommandSystem.IsSceneStarted, 20.0f);
            SceneManager.activeSceneChanged -= onSceneChanged;
            string visited = string.Join(">", visitedScenes);
            bool isStopped = CommandSystem.ActiveRunnerCount == 0;
            LOG.Clear();
            CommandSystem.CreateNewCommandBehaviour(SAVED_ID);
            CommandSystem.CreateNewCommandBehaviour(UNSAVED_ID);
            Check("15. 실제 씬 왕복 후 SavePoint 부터 재개, 저장이 없으면 처음부터", beforeMove == "begin,after:11,first" && visited.StartsWith("Title>Battle") && isStopped && Logs() == "after:11,first", $"이동 전 {beforeMove} / 씬 {visited} / 정지 {isStopped} / 복귀 후 {Logs()}");

            SimulateSceneRestart();
            CommandSystem.ResetProgress(SAVED_ID);
            CommandSystem.ResetProgress(UNSAVED_ID);
        }

        Application.logMessageReceived -= OnLog;
        REPORT.Insert(0, $"FAIL: {failCount}\n");
        return REPORT.ToString();
    }
}
