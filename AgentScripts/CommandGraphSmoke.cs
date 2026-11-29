// CommandGraph 런타임 스모크 테스트 (설계 문서 12장).
// Play Mode 에서 Battle 씬이 시작된 뒤 실행한다:
//   unity command script run --file AgentScripts/CommandGraphSmoke.cs --entry CommandGraphSmoke.Run --timeout 120
// 의도적으로 Assert / 에러 / 경고 로그를 발생시키는 항목이 있다(Undo 경계, JSON 파손, exportVersion 불일치).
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

    public sealed class SmokeUndo : CommandContext
    {
        public static int remaining;
        public int count = 1;

        public override CommandContextType CommandContextType => CommandContextType.End;
        public override int OutputPortCount => 1;

        public override void OnEnter(CommandExecution execution)
        {
            LOG.Add("undo");
            if (remaining > 0)
            {
                remaining--;
                execution.Undo(count);
            }
            else
            {
                execution.Complete(0);
            }
        }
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
    private static WaitForSeconds Wait(float second) => Set(new WaitForSeconds(), "second", second);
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

    /// <summary>씬 이동을 흉내 낸다: 실행 중 runner 정지 → 씬 시작 통지.</summary>
    private static void SimulateSceneRestart(bool notifyStarted = true)
    {
        CommandSystem.OnExitScene();
        if (notifyStarted) CommandSystem.NotifySceneStarted();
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

        // 1. Parallel → WaitForSeconds ×2 → Join All → SetVariable → Branch(VariableCondition) → End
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

            // 2. 동시 2회 실행 독립성
            Reset();
            CommandSystem.CreateNewCommandBehaviour(90001);
            CommandSystem.CreateNewCommandBehaviour(90001);
            int running = CommandSystem.ActiveRunnerCount - baseRunners;
            await WaitUntil(() => CommandSystem.ActiveRunnerCount == baseRunners, 3.0f);
            // 두 runner 의 프레임 내 처리 순서는 보장하지 않으므로 항목별 개수와 각 runner 내부 순서만 확인한다.
            bool isCountMatched = LOG.Count(x => x == "start") == 2 && LOG.Count(x => x == "a") == 2 && LOG.Count(x => x == "b") == 2 && LOG.Count(x => x == "true") == 2;
            bool isOrdered = LOG.IndexOf("a") < LOG.IndexOf("b") && LOG.LastIndexOf("true") == LOG.Count - 1;
            Check("2. 같은 데이터 동시 2회 실행", running == 2 && isCountMatched && isOrdered, $"running: {running}, log: {Logs()}");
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

        // 5. Undo
        {
            G g = new G();
            g.Chain(g.Add(Log("u1")), g.Add(Log("u2")), g.Add(new SmokeUndo { count = 1 }), g.Add(Log("u-end")));
            Register(g.Build(90004, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            SmokeUndo.remaining = 1;
            CommandSystem.CreateNewCommandBehaviour(90004);
            Check("5. Undo(1) 로 이전 노드 재진입", Logs() == "u1,u2,undo,u2,undo,u-end", Logs());
        }

        // 5-1. Undo 경계: Parallel 로 만들어진 흐름은 이력이 비어 있어 Undo 불가(Assert)
        {
            G g = new G();
            int par = g.Add(Par(2));
            int undo = g.Add(new SmokeUndo { count = 1 });
            int log = g.Add(Log("other"));
            g.Link(par, 0, undo);
            g.Link(par, 1, log);
            Register(g.Build(90005, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            SmokeUndo.remaining = 1;
            CommandSystem.CreateNewCommandBehaviour(90005);
            bool asserted = CAPTURED.Any(m => m.StartsWith("Assert") && m.Contains("Undo 범위"));
            bool stillRunning = CommandSystem.ActiveRunnerCount == baseRunners + 1;
            SimulateSceneRestart();
            Check("5-1. Parallel 경계 Undo 는 Assert, 흐름은 현재 노드 유지", asserted && stillRunning, string.Join(" / ", CAPTURED));
        }

        // 5-2. Start 노드(7단계): 바로 다음 노드로 진행, 이력에 남지 않아 첫 노드의 Undo 는 Assert. 미연결 Start 는 즉시 완료.
        {
            G g = new G();
            int start = g.Add(new Start());
            int log = g.Add(Log("s1"));
            g.Chain(start, log, g.Add(new End()));
            Register(g.Build(90006, CommandProgressPolicy.AlwaysFromStart, entry: start));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90006);
            Check("5-2. Start → 다음 노드 진행, 동기 완료", Logs() == "s1" && CommandSystem.ActiveRunnerCount == baseRunners, Logs());

            G u = new G();
            int uStart = u.Add(new Start());
            u.Chain(uStart, u.Add(new SmokeUndo { count = 1 }), u.Add(Log("s-end")));
            Register(u.Build(90007, CommandProgressPolicy.AlwaysFromStart, entry: uStart));

            Reset();
            SmokeUndo.remaining = 1;
            CommandSystem.CreateNewCommandBehaviour(90007);
            bool asserted = CAPTURED.Any(m => m.StartsWith("Assert") && m.Contains("Undo 범위"));
            bool stillRunning = CommandSystem.ActiveRunnerCount == baseRunners + 1;
            SimulateSceneRestart();
            Check("5-3. Start 다음 첫 노드의 Undo(1) 는 Assert(Start 로 돌아가지 않음)", asserted && stillRunning && !Logs().Contains("s-end"), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

            G e = new G();
            e.Add(new Start());
            Register(e.Build(90008, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            bool begun = CommandSystem.CreateNewCommandBehaviour(90008);
            Check("5-4. 미연결 Start 는 즉시 완료", begun && CommandSystem.ActiveRunnerCount == baseRunners);
        }

        // 6. SavePoint / ResumeFromSavePoint / ResetProgress / exportVersion / JSON 파손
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
            Set(data, "exportVersion", 2);
            CommandSystem.CreateNewCommandBehaviour(ID);
            Check("6d. exportVersion 불일치 → 경고 후 처음부터", Logs() == "begin,after:1" && CAPTURED.Any(m => m.StartsWith("Warning") && m.Contains("export")), $"{Logs()} / {string.Join(" / ", CAPTURED)}");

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

        // 9. WaitEnterScene
        {
            G g = new G();
            g.Chain(g.Add(new WaitEnterScene()), g.Add(Log("entered")));
            Register(g.Build(90013, CommandProgressPolicy.AlwaysFromStart));

            Reset();
            CommandSystem.CreateNewCommandBehaviour(90013);
            string started = Logs();

            Reset();
            SimulateSceneRestart(false);
            CommandSystem.CreateNewCommandBehaviour(90013);
            string waiting = Logs();
            CommandSystem.NotifySceneStarted();
            Check("9. WaitEnterScene: 씬 시작 전 대기, 통지 후 진행, 시작 후면 즉시", started == "entered" && waiting == "" && Logs() == "entered", $"'{started}' '{waiting}' '{Logs()}'");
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

        // 11. 일시정지: TimeManager, 중복 카운트, 직전 속도 복원
        {
            TimeManager.Instance.SetGameSpeed(0.5f);
            CommandSystem.SetPauseInternal();
            CommandSystem.SetPauseInternal();
            float paused = TimeManager.Instance.GameSpeed;
            CommandSystem.SetResumeInternal();
            float stillPaused = TimeManager.Instance.GameSpeed;
            CommandSystem.SetResumeInternal();
            float resumed = TimeManager.Instance.GameSpeed;
            TimeManager.Instance.SetGameSpeed(1.0f);
            Check("11. 일시정지 카운트·직전 속도 복원", paused == 0.0f && stillPaused == 0.0f && resumed == 0.5f, $"{paused}/{stillPaused}/{resumed}");
        }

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

        Application.logMessageReceived -= OnLog;
        REPORT.Insert(0, $"FAIL: {failCount}\n");
        return REPORT.ToString();
    }
}
