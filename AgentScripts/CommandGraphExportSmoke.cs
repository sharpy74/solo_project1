// CommandGraph 2단계(편집용 데이터와 Export) 스모크 테스트 (설계 문서 12장).
// 1) Edit Mode: unity command script run --file AgentScripts/CommandGraphExportSmoke.cs --entry CommandGraphExportSmoke.RunEdit --timeout 120
// 2) Title 씬 Play Mode 진입 후: --entry CommandGraphExportSmoke.RunPlay --timeout 60
// 3) Play Mode 종료 후: --entry CommandGraphExportSmoke.Cleanup
// 테스트 에셋은 Assets/ScriptableObects/CommandSystem/_Smoke/ 에 만들고 Cleanup 에서 지운다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

public static class CommandGraphExportSmoke
{
    private const string FOLDER = "Assets/ScriptableObects/CommandSystem/_Smoke";
    private const string GRAPH_PATH = FOLDER + "/SmokeGraph.asset";
    private const string DATA_PATH = FOLDER + "/SmokeGraph_Data.asset";
    private const int ID = 91001;

    private static readonly StringBuilder REPORT = new StringBuilder();
    private static int failCount;

    // ---------- 도우미 ----------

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

    /// <summary>
    /// 로드된 데이터의 명령을 시험용으로 바꾼다. 시험 전용 명령은 에셋에 저장할 수 없어 Play Mode 에서만 끼워 넣는다.
    /// 원래 명령을 반환하므로 시험이 끝나면 되돌린다.
    /// </summary>
    private static CommandContext SwapContext(int identifier, int nodeIndex, CommandContext context)
    {
        var datas = (Dictionary<int, CommandGraphData>)typeof(CommandSystem).GetField("GRAPH_DATAS", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var contexts = (CommandContext[])typeof(CommandGraphData).GetField("contexts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(datas[identifier]);
        CommandContext original = contexts[nodeIndex];
        contexts[nodeIndex] = context;
        return original;
    }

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

    private static object Get(object target, string field)
    {
        FieldInfo info = null;
        for (Type type = target.GetType(); type != null && info == null; type = type.BaseType)
        {
            info = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        return info.GetValue(target);
    }

    /// <summary>대기 명령 자리. 저장되는 그래프에는 모듈 명령만 쓸 수 있어 값이 바뀌지 않는 SetVariable 을 넣고, Play Mode 에서 SmokeWait 로 바꾼다.</summary>
    private static SetVariable WaitSlot() => SetInt("count", CommandVariableOperation.Add, 0);
    private static Parallel Par(int count) => Set(new Parallel(), "flowCount", count);
    private static Join JoinOf(CommandJoinMode mode) => Set(new Join(), "mode", mode);
    private static Branch BranchOf(CommandCondition condition) => Set(new Branch(), "condition", condition);
    private static CommandVariableReference Ref(string name, CommandVariableType type) => new CommandVariableReference(name, type, -1);

    private static SetVariable SetInt(string name, CommandVariableOperation operation, int value)
    {
        SetVariable command = new SetVariable();
        Set(command, "variable", Ref(name, CommandVariableType.Int));
        Set(command, "operation", operation);
        Set(command, "intValue", value);
        return command;
    }

    private static VariableCondition IntEquals(string name, int value)
    {
        VariableCondition condition = new VariableCondition();
        Set(condition, "variable", Ref(name, CommandVariableType.Int));
        Set(condition, "compareOperator", CommandCompareOperator.Equal);
        Set(condition, "intValue", value);
        return condition;
    }

    private static void Check(string name, bool condition, string detail = "")
    {
        if (!condition) failCount++;
        REPORT.AppendLine($"[{(condition ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? "  | " + detail : "")}");
    }

    private static string Begin()
    {
        REPORT.Clear();
        failCount = 0;
        return null;
    }

    private static string End()
    {
        REPORT.Insert(0, $"FAIL: {failCount}\n");
        return REPORT.ToString();
    }

    private static bool HasIssue(CommandGraphValidationResult result, CommandGraphIssueSeverity severity, string keyword)
    {
        return result.issues.Any(issue => issue.severity == severity && issue.message.Contains(keyword));
    }

    /// <summary>오류가 하나뿐이고, 그 오류가 지정한 노드에 지정한 내용으로 표시되는지.</summary>
    private static bool HasOnlyError(CommandGraphValidationResult result, int nodeId, string keyword)
    {
        var errors = result.issues.Where(issue => issue.severity == CommandGraphIssueSeverity.Error).ToList();
        return errors.Count == 1 && errors[0].nodeId == nodeId && errors[0].message.Contains(keyword);
    }

    /// <summary>
    /// 검증 대상 그래프: Start → SetVariable(count=7) → SavePoint → Parallel(2) → [대기 자리 → Join] [SetVariable(count+=1) → Join]
    /// → Join All → Branch(count == 8) → True: End / False: 대기 자리(구분용)
    /// </summary>
    private static CommandGraph CreateMainGraph(out Dictionary<string, int> ids)
    {
        CommandGraph graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = ID;
        graph.ProgressPolicy = CommandProgressPolicy.ResumeFromSavePoint;
        graph.AutoExportOnSave = false;
        graph.AddVariable(new CommandGraphVariable("flag", CommandVariableType.Bool, boolValue: true));
        graph.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int, intValue: 3));

        ids = new Dictionary<string, int>
        {
            ["set"] = graph.AddNode(SetInt("count", CommandVariableOperation.Assign, 7), new Vector2(0, 0)),
            ["save"] = graph.AddNode(new SavePoint(), new Vector2(200, 0)),
            ["par"] = graph.AddNode(Par(2), new Vector2(400, 0)),
            ["wait"] = graph.AddNode(WaitSlot(), new Vector2(600, -100)),
            ["add"] = graph.AddNode(SetInt("count", CommandVariableOperation.Add, 1), new Vector2(600, 100)),
            ["join"] = graph.AddNode(JoinOf(CommandJoinMode.All), new Vector2(800, 0)),
            ["branch"] = graph.AddNode(BranchOf(IntEquals("count", 8)), new Vector2(1000, 0)),
            ["end"] = graph.AddNode(new End(), new Vector2(1200, -100)),
            ["longWait"] = graph.AddNode(WaitSlot(), new Vector2(1200, 100)),
        };

        // 릴리즈 형태: 진입 = Start(기본값), Start → set.
        graph.Connect(CommandGraph.START_NODE_ID, 0, ids["set"]);
        graph.Connect(ids["set"], 0, ids["save"]);
        graph.Connect(ids["save"], 0, ids["par"]);
        graph.Connect(ids["par"], 0, ids["wait"]);
        graph.Connect(ids["par"], 1, ids["add"]);
        graph.Connect(ids["wait"], 0, ids["join"]);
        graph.Connect(ids["add"], 0, ids["join"]);
        graph.Connect(ids["join"], 0, ids["branch"]);
        graph.Connect(ids["branch"], Branch.TRUE_PORT, ids["end"]);
        graph.Connect(ids["branch"], Branch.FALSE_PORT, ids["longWait"]);
        return graph;
    }

    private static CommandGraph NewGraph(int identifier)
    {
        CommandGraph graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = identifier;
        return graph;
    }

    // ---------- Edit Mode ----------

    public static string RunEdit()
    {
        Begin();
        if (Application.isPlaying) return "Edit Mode 에서 실행해야 합니다.";

        if (!AssetDatabase.IsValidFolder(FOLDER))
        {
            AssetDatabase.CreateFolder("Assets/ScriptableObects/CommandSystem", "_Smoke");
        }
        AssetDatabase.DeleteAsset(GRAPH_PATH);
        AssetDatabase.DeleteAsset(DATA_PATH);

        CommandGraph graph = CreateMainGraph(out Dictionary<string, int> ids);
        AssetDatabase.CreateAsset(graph, GRAPH_PATH);
        AssetDatabase.SaveAssets();

        // E1. 검증
        CommandGraphValidationResult validation = CommandGraphValidator.Validate(graph);
        Check("E1. 정상 그래프 검증: 오류·경고 0", validation.issues.Count == 0, validation.ToReport());

        // E2. 최초 export
        CommandGraphExportStatus status = CommandGraphExporter.Export(graph, true, out _);
        CommandGraphData data = AssetDatabase.LoadAssetAtPath<CommandGraphData>(DATA_PATH);
        Check("E2. 최초 export: 데이터 생성, exportTarget 연결, exportVersion 1",
            status == CommandGraphExportStatus.Exported && data != null && graph.ExportTarget == data && data.ExportVersion == 1,
            $"{status}, data: {(data == null ? "null" : data.name)}");
        if (data == null) return End();

        string guid = AssetDatabase.AssetPathToGUID(DATA_PATH);

        // E3. 변환 결과 배열
        int idx(string key) => graph.FindNodeIndex(ids[key]);
        int parIndex = idx("par");
        int joinIndex = idx("join");
        bool arraysOk = data.NodeCount == 10
            && data.Identifier == ID
            && data.ProgressPolicy == CommandProgressPolicy.ResumeFromSavePoint
            && data.EntryIndex == graph.FindNodeIndex(CommandGraph.START_NODE_ID)
            && data.GetContext(data.EntryIndex) is Start
            && data.GetOutputTarget(data.EntryIndex, 0) == idx("set")
            && data.GetOutputTarget(idx("set"), 0) == idx("save")
            && data.GetOutputTarget(parIndex, 0) == idx("wait")
            && data.GetOutputTarget(parIndex, 1) == idx("add")
            && data.GetOutputTarget(idx("branch"), Branch.FALSE_PORT) == idx("longWait")
            && data.GetOutputPortCount(idx("end")) == 0
            && data.GetOutputTarget(idx("longWait"), 0) == CommandGraphData.NO_TARGET
            && data.GetForkOwner(joinIndex) == parIndex
            && data.GetForkOwner(idx("branch")) == CommandGraphData.NO_TARGET
            && data.GetIncomingCount(joinIndex) == 2;
        Check("E3. 인접 배열·진입 인덱스·forkOwners·Join 도착 수", arraysOk,
            $"nodes {data.NodeCount}, entry {data.EntryIndex}, forkOwner(join) {data.GetForkOwner(joinIndex)}, incoming(join) {data.GetIncomingCount(joinIndex)}");

        // E4. 변수: 타입별 인덱스, 초기값, 참조 인덱스 채우기
        CommandVariableReference setRef = (CommandVariableReference)Get(data.GetContext(idx("set")), "variable");
        Branch dataBranch = (Branch)data.GetContext(idx("branch"));
        CommandVariableReference condRef = (CommandVariableReference)Get(dataBranch.Condition, "variable");
        CommandVariableReference graphRef = (CommandVariableReference)Get(graph.FindNodeOrNull(ids["set"]).Context, "variable");
        bool variablesOk = data.InitialBoolValues.Length == 1 && data.InitialBoolValues[0]
            && data.InitialIntValues.Length == 1 && data.InitialIntValues[0] == 3
            && data.InitialFloatValues.Length == 0
            && setRef.Index == 0 && condRef.Index == 0
            && graphRef.Index == -1;
        Check("E4. 변수 초기값·타입별 인덱스 해석(그래프 원본은 그대로)", variablesOk,
            $"set.index {setRef.Index}, cond.index {condRef.Index}, graph.index {graphRef.Index}");

        // E5. 깊은 복사: 그래프와 데이터가 명령 인스턴스를 공유하지 않음(중첩 조건 포함)
        Branch graphBranch = (Branch)graph.FindNodeOrNull(ids["branch"]).Context;
        bool deepCopied = !ReferenceEquals(data.GetContext(idx("set")), graph.FindNodeOrNull(ids["set"]).Context)
            && !ReferenceEquals(dataBranch, graphBranch)
            && !ReferenceEquals(dataBranch.Condition, graphBranch.Condition);
        Check("E5. 깊은 복사(중첩 SerializeReference 포함)", deepCopied);

        // E6. Addressables 등록
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var entry = settings.FindAssetEntry(guid);
        Check("E6. Addressables 그룹 CommandData + 라벨 CommandData",
            entry != null && entry.parentGroup.Name == CommandGraphExporter.GROUP_NAME && entry.labels.Contains(CommandSystem.COMMAND_DATA_LABEL),
            entry == null ? "entry 없음" : $"group {entry.parentGroup.Name}, labels {string.Join(",", entry.labels)}");

        // E7. 내용 변화 없는 재 export → UpToDate, 버전 유지
        string hash1 = data.SourceHash;
        status = CommandGraphExporter.Export(graph, true, out _);
        Check("E7. 변화 없는 재 export: UpToDate, 해시·버전 유지", status == CommandGraphExportStatus.UpToDate && data.ExportVersion == 1 && data.SourceHash == hash1, $"{status}");

        // E8. 노드 위치 이동은 해시에 영향 없음
        graph.FindNodeOrNull(ids["wait"]).Position += new Vector2(37, 11);
        UnityEditor.EditorUtility.SetDirty(graph);
        Check("E8. 노드 위치 이동 후에도 최신", CommandGraphExporter.IsUpToDate(graph));

        // E9. 값 변경 → export 필요 → export 시 버전 증가, GUID 유지
        Set(graph.FindNodeOrNull(ids["wait"]).Context, "intValue", 5);
        UnityEditor.EditorUtility.SetDirty(graph);
        bool staleDetected = !CommandGraphExporter.IsUpToDate(graph);
        bool buildCheckDetects = CommandGraphBuildCheck.CollectProblems().Any(p => p.Contains(GRAPH_PATH) && p.Contains("export 필요"));
        status = CommandGraphExporter.Export(graph, true, out _);
        data = AssetDatabase.LoadAssetAtPath<CommandGraphData>(DATA_PATH);
        Check("E9. 값 변경: 해시 변화 감지, 빌드 전 검사 검출, 재 export 시 version 2·GUID 유지",
            staleDetected && buildCheckDetects && status == CommandGraphExportStatus.Exported && data.ExportVersion == 2 && data.SourceHash != hash1 && AssetDatabase.AssetPathToGUID(DATA_PATH) == guid,
            $"stale {staleDetected}, buildCheck {buildCheckDetects}, {status}, version {data.ExportVersion}");

        // E10. 저장 훅: 자동 export 켜고 값 변경 후 저장 → version 3
        graph.AutoExportOnSave = true;
        Set(graph.FindNodeOrNull(ids["wait"]).Context, "intValue", 0);
        UnityEditor.EditorUtility.SetDirty(graph);
        AssetDatabase.SaveAssets();
        data = AssetDatabase.LoadAssetAtPath<CommandGraphData>(DATA_PATH);
        Check("E10. 저장 시 자동 export", data.ExportVersion == 3 && CommandGraphExporter.IsUpToDate(graph) && !UnityEditor.EditorUtility.IsDirty(data),
            $"version {data.ExportVersion}, dirty {UnityEditor.EditorUtility.IsDirty(data)}");

        // E11. 빌드 전 검사: 현재 상태 문제 없음
        List<string> problems = CommandGraphBuildCheck.CollectProblems();
        Check("E11. 빌드 전 검사 통과", problems.Count == 0, string.Join(" / ", problems));

        // ---------- 검증기 오류 케이스 (메모리 그래프) ----------
        {
            CommandGraph g = NewGraph(91101);
            g.AddNode(new End(), Vector2.zero);
            g.EntryNodeId = CommandGraph.NO_NODE;
            var r = CommandGraphValidator.Validate(g);
            Check("V1. 진입 노드 없음 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "진입 노드"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91102);
            int par = g.AddNode(Par(2), Vector2.zero);
            int save = g.AddNode(new SavePoint(), Vector2.zero);
            g.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
            int other = g.AddNode(WaitSlot(), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, save); g.Connect(par, 1, other);
            g.Connect(save, 0, join); g.Connect(other, 0, join);
            var r = CommandGraphValidator.Validate(g);
            Check("V2. 병렬 구간 안 SavePoint → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "SavePoint"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91103);
            g.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
            int set = g.AddNode(SetInt("removed", CommandVariableOperation.Assign, 1), Vector2.zero);
            g.EntryNodeId = set;
            var r = CommandGraphValidator.Validate(g);
            Check("V3. 깨진 그래프 변수 참조 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "'removed'"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91104);
            int par = g.AddNode(Par(2), Vector2.zero);
            int j1 = g.AddNode(JoinOf(CommandJoinMode.Any), Vector2.zero);
            int j2 = g.AddNode(JoinOf(CommandJoinMode.Any), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, j1); g.Connect(par, 1, j2);
            var r = CommandGraphValidator.Validate(g);
            Check("V4. 짝 Join 모호 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "모호"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(ID);
            g.EntryNodeId = g.AddNode(new End(), Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("V5. identifier 중복 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "중복"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91106);
            g.EntryNodeId = g.AddNode(new Branch(), Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("V6. Branch 조건 없음 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "Branch 조건"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91107);
            End shared = new End();
            g.EntryNodeId = g.AddNode(shared, Vector2.zero);
            g.AddNode(shared, Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("V7. 명령 인스턴스 공유 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "공유"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91108);
            int branch = g.AddNode(BranchOf(new ConstantCondition()), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = branch;
            g.Connect(branch, 0, join); g.Connect(branch, 1, join);
            var r = CommandGraphValidator.Validate(g);
            Check("V8. Branch 의 두 길을 Join All 로 합류 → 오류 (BUG-09 가)", HasOnlyError(r, join, "짝 Parallel 이 없어"), r.ToReport());

            Set((Join)g.Nodes[g.FindNodeIndex(join)].Context, "mode", CommandJoinMode.Any);
            r = CommandGraphValidator.Validate(g);
            Check("V8-1. 같은 그래프를 Join Any 로 바꾸면 오류 없음", !r.HasError, r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91109);
            int par = g.AddNode(Par(2), Vector2.zero);
            int branch = g.AddNode(BranchOf(new ConstantCondition()), Vector2.zero);
            int end = g.AddNode(new End(), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, branch); g.Connect(par, 1, join);
            g.Connect(branch, 0, join); g.Connect(branch, 1, end);
            var r = CommandGraphValidator.Validate(g);
            Check("V9. 갈래가 조건에 따라 End 로 빠지는 Join All(AND 구성) → 경고만", HasIssue(r, CommandGraphIssueSeverity.Warning, "도착하지 않고 끝날 수 있는") && !r.HasError, r.ToReport());
        }
        {
            // Branch True → Parallel → Join All, Branch False → 같은 Join All
            CommandGraph g = NewGraph(91120);
            int branch = g.AddNode(BranchOf(new ConstantCondition()), Vector2.zero);
            int par = g.AddNode(Par(2), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = branch;
            g.Connect(branch, 0, par); g.Connect(par, 0, join); g.Connect(par, 1, join);
            var r = CommandGraphValidator.Validate(g);
            bool isCleanBefore = !r.HasError;
            g.Connect(branch, 1, join);
            r = CommandGraphValidator.Validate(g);
            Check("V9-1. 병렬 구간 밖에서 Join All 로 들어옴 → 오류 (BUG-09 나)", isCleanBefore && HasOnlyError(r, join, "거치지 않고"), r.ToReport());
        }
        {
            // Join All 뒤에서 병렬 구간 안으로 되돌아감
            CommandGraph g = NewGraph(91121);
            g.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
            int par = g.AddNode(Par(2), Vector2.zero);
            int inside = g.AddNode(WaitSlot(), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            int again = g.AddNode(BranchOf(new ConstantCondition()), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, inside); g.Connect(par, 1, join); g.Connect(inside, 0, join); g.Connect(join, 0, again);
            g.Connect(again, 0, inside);
            var r = CommandGraphValidator.Validate(g);
            Check("V9-2. Join All 뒤에서 병렬 구간 안으로 되돌아감 → 오류 (BUG-09 다)", HasOnlyError(r, join, "거치지 않고"), r.ToReport());

            g.Connect(again, 0, par);
            r = CommandGraphValidator.Validate(g);
            Check("V9-3. Parallel 앞으로 되돌아가는 반복은 정상", !r.HasError, r.ToReport());

            g.EntryNodeId = inside;
            r = CommandGraphValidator.Validate(g);
            Check("V9-4. 디버깅용 진입을 병렬 구간 안에 두어도 막지 않음", !r.HasError, r.ToReport());
        }
        {
            // 진입에서 이어지지 않은 Parallel 이 정상 경로의 Join All 을 가리킴
            CommandGraph g = NewGraph(91122);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            int unused = g.AddNode(Par(2), Vector2.zero);
            g.Connect(CommandGraph.START_NODE_ID, 0, join);
            g.Connect(unused, 0, join); g.Connect(unused, 1, join);
            var r = CommandGraphValidator.Validate(g);
            Check("V9-5. 안 쓰는 Parallel 이 정상 Join All 에 연결됨 → 오류 (BUG-09 라)", HasOnlyError(r, join, "거치지 않고"), r.ToReport());
        }
        {
            // 연결된 갈래가 하나뿐이면 Join All 은 1개만 와도 진행하므로 다른 길로 들어와도 정상
            CommandGraph g = NewGraph(91125);
            int branch = g.AddNode(BranchOf(new ConstantCondition()), Vector2.zero);
            int par = g.AddNode(Par(2), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = branch;
            g.Connect(branch, 0, par); g.Connect(par, 0, join); g.Connect(branch, 1, join);
            var r = CommandGraphValidator.Validate(g);
            Check("V9-9. 갈래가 하나만 연결된 Parallel 의 Join All 은 막지 않음", !r.HasError, r.ToReport());
        }
        {
            // 갈래 하나의 연결을 빠뜨려 절대 모일 수 없음
            CommandGraph g = NewGraph(91123);
            g.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
            int par = g.AddNode(Par(2), Vector2.zero);
            int alone = g.AddNode(WaitSlot(), Vector2.zero);
            int join = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, join); g.Connect(par, 1, alone);
            var r = CommandGraphValidator.Validate(g);
            Check("V9-6. Join All 에 절대 도착할 수 없는 갈래 → 오류", HasOnlyError(r, join, "도착할 수 없는"), r.ToReport());

            g.Connect(alone, 0, join);
            r = CommandGraphValidator.Validate(g);
            Check("V9-7. 빠뜨린 연결을 이으면 오류 없음", !r.HasError, r.ToReport());
        }
        {
            // 모호한 짝은 Parallel 의 오류 하나만 표시하고 Join 마다 오류를 더하지 않는다
            CommandGraph g = NewGraph(91124);
            int par = g.AddNode(Par(4), Vector2.zero);
            int j1 = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            int j2 = g.AddNode(JoinOf(CommandJoinMode.All), Vector2.zero);
            g.EntryNodeId = par;
            g.Connect(par, 0, j1); g.Connect(par, 1, j1); g.Connect(par, 2, j2); g.Connect(par, 3, j2);
            var r = CommandGraphValidator.Validate(g);
            Check("V9-8. 짝이 모호하면 그 오류만 표시", HasOnlyError(r, par, "모호"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91110);
            int a = g.AddNode(new SavePoint(), Vector2.zero);
            int b = g.AddNode(new End(), Vector2.zero);
            int c = g.AddNode(new End(), Vector2.zero);
            g.EntryNodeId = a;
            g.Connect(a, 0, b);
            var edges = (List<CommandGraphEdge>)Get(g, "edges");
            edges.Add(new CommandGraphEdge(a, 0, c));
            var r = CommandGraphValidator.Validate(g);
            Check("V10. 출력 포트 중복 연결 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "2개 이상"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91111);
            g.EntryNodeId = g.AddNode(new End(), Vector2.zero);
            g.AddNode(new End(), Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("V11. 도달 불가 노드 → 경고", HasIssue(r, CommandGraphIssueSeverity.Warning, "도달할 수 없는") && !r.HasError, r.ToReport());
        }

        // ---------- Start 노드 (7단계) ----------
        {
            CommandGraph g = NewGraph(91112);
            bool hasStart = g.Nodes.Count == 1 && g.Nodes[0].Id == CommandGraph.START_NODE_ID && g.Nodes[0].Context is Start
                && g.EntryNodeId == CommandGraph.START_NODE_ID;
            var r = CommandGraphValidator.Validate(g);
            Check("S1. 새 그래프: Start(ID 1) 1개, 진입 = Start, 오류 0, Start 미연결 경고 1",
                hasStart && !r.HasError && r.issues.Count == 1 && HasIssue(r, CommandGraphIssueSeverity.Warning, "Start 가 연결되지"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91113);
            g.EntryNodeId = g.AddNode(new End(), Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("S2. 진입을 옮겨도 Start 에는 도달 불가·미연결 경고 없음", r.issues.Count == 0, r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91114);
            int end = g.AddNode(new End(), Vector2.zero);
            int wait = g.AddNode(new SavePoint(), Vector2.zero);
            g.Connect(CommandGraph.START_NODE_ID, 0, wait);
            g.EntryNodeId = wait;
            g.RemoveNode(wait);
            Check("S3. 진입 노드 삭제 시 진입이 Start 로 복귀", g.EntryNodeId == CommandGraph.START_NODE_ID && g.FindNodeIndex(end) >= 0);
        }
        {
            CommandGraph g = NewGraph(91115);
            int wait = g.AddNode(new SavePoint(), Vector2.zero);
            g.Connect(CommandGraph.START_NODE_ID, 0, wait);
            ((List<CommandGraphEdge>)Get(g, "edges")).Add(new CommandGraphEdge(wait, 0, CommandGraph.START_NODE_ID));
            var r = CommandGraphValidator.Validate(g);
            Check("S4. Start 로 들어오는 연결 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "입력 포트가 없는"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91116);
            ((List<CommandGraphNode>)Get(g, "nodes")).RemoveAt(0);
            g.EntryNodeId = g.AddNode(new End(), Vector2.zero);
            var r = CommandGraphValidator.Validate(g);
            Check("S5. Start 없음 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "Start 노드가 없습니다"), r.ToReport());
        }
        {
            CommandGraph g = NewGraph(91117);
            ((List<CommandGraphNode>)Get(g, "nodes")).Add(new CommandGraphNode(50, Vector2.zero, new Start()));
            var r = CommandGraphValidator.Validate(g);
            Check("S6. Start 2개 → 오류", HasIssue(r, CommandGraphIssueSeverity.Error, "Start 노드의 ID"), r.ToReport());
        }
        {
            int next = CommandGraph.FindNextIdentifier();
            Check("S7. 다음 identifier = 기존 그래프 최대값 + 1(이상)", next > ID, next.ToString());
        }
        {
            // 빌드 규칙: 디버깅용 진입 변경·Start 미연결은 빌드 전 검사에서만 문제로 본다.
            graph.EntryNodeId = ids["set"];
            List<string> entryProblems = CommandGraphBuildCheck.CollectProblems();
            graph.EntryNodeId = CommandGraph.START_NODE_ID;
            graph.Disconnect(CommandGraph.START_NODE_ID, 0);
            List<string> connectProblems = CommandGraphBuildCheck.CollectProblems();
            graph.Connect(CommandGraph.START_NODE_ID, 0, ids["set"]);
            List<string> restored = CommandGraphBuildCheck.CollectProblems();
            Check("S8. 빌드 검사: 진입 ≠ Start 오류", entryProblems.Exists(p => p.Contains("진입 노드가 Start 가 아닙니다")), string.Join(" / ", entryProblems));
            Check("S9. 빌드 검사: Start 미연결 오류", connectProblems.Exists(p => p.Contains("Start 가 연결되지 않았습니다")), string.Join(" / ", connectProblems));
            Check("S10. 되돌리면 빌드 검사 통과", restored.Count == 0, string.Join(" / ", restored));
        }

        return End();
    }

    // ---------- Play Mode ----------

    public static async Task<string> RunPlay()
    {
        Begin();
        if (!Application.isPlaying) return "Play Mode 에서 실행해야 합니다.";

        float end = Time.realtimeSinceStartup + 30.0f;
        while (!(CommandSystem.IsDataLoaded && CommandSystem.IsSceneStarted) && Time.realtimeSinceStartup < end) await Task.Delay(20);

        var store = (JsonFileCommandProgressStore)CommandSystem.ProgressStore;
        CommandSystem.ResetProgress(ID);

        // 노드 인덱스: Start 0, set 1, save 2, par 3, wait 4, add 5, join 6, branch 7, end 8, longWait 9
        CommandContext waitSlot = SwapContext(ID, 4, new SmokeWait { second = 0.2f });
        CommandContext longWaitSlot = SwapContext(ID, 9, new SmokeWait { second = 30.0f });

        int baseRunners = CommandSystem.ActiveRunnerCount;
        bool started = CommandSystem.CreateNewCommandBehaviour(ID);
        bool saved = store.TryLoad(ID, out CommandProgressRecord record);
        Check("P1. Addressables 로 로드한 데이터로 시작, SavePoint 저장(count=7)",
            started && saved && record.savePointIndex == 2 /* Start(0) → set(1) → save(2) */ && record.intValues.Length == 1 && record.intValues[0] == 7 && record.boolValues.Length == 1 && record.boolValues[0],
            saved ? JsonUtility.ToJson(record) : $"started {started}, saved {saved}");

        end = Time.realtimeSinceStartup + 3.0f;
        while (CommandSystem.ActiveRunnerCount != baseRunners && Time.realtimeSinceStartup < end) await Task.Delay(20);
        Check("P2. Parallel/Join All 후 Branch(count == 8) True 로 완료, 완료 시 진행 기록 삭제",
            CommandSystem.ActiveRunnerCount == baseRunners && !File.Exists(store.GetFilePath(ID)),
            $"runners {CommandSystem.ActiveRunnerCount}");

        SwapContext(ID, 4, waitSlot);
        SwapContext(ID, 9, longWaitSlot);

        // P3 ~ P5. Play Mode 중에는 그래프만 저장되고 데이터는 바뀌지 않는다 (BUG-18)
        {
            CommandGraph graph = AssetDatabase.LoadAssetAtPath<CommandGraph>(GRAPH_PATH);
            CommandGraphData data = graph.ExportTarget;
            int version = data.ExportVersion;
            string hash = data.SourceHash;
            var logs = new List<string>();
            Application.LogCallback onLog = (message, stackTrace, type) => { if (type != LogType.Log) logs.Add(type + ": " + message.Split('\n')[0]); };
            Application.logMessageReceived += onLog;

            graph.AutoExportOnSave = true;
            int added = graph.AddNode(new End(), Vector2.zero);
            UnityEditor.EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssetIfDirty(graph);
            Check("P3. Play Mode 중 저장: 그래프는 저장, 자동 export 는 안내만", !UnityEditor.EditorUtility.IsDirty(graph) && data.ExportVersion == version && data.SourceHash == hash && logs.Count == 1 && logs[0].StartsWith("Warning") && logs[0].Contains("Play Mode"), string.Join(" / ", logs));

            logs.Clear();
            CommandGraphExportStatus status = CommandGraphExporter.Export(graph, true, out _);
            CommandGraphExporter.ExportAll();
            Check("P4. Play Mode 중 Export / Export All: 안내만", status == CommandGraphExportStatus.Blocked && data.ExportVersion == version && data.SourceHash == hash && logs.Count == 2 && logs.All(log => log.StartsWith("Warning") && log.Contains("Play Mode")), $"{status} / {string.Join(" / ", logs)}");

            // 내용이 데이터와 같아도 막는다. 끊긴 데이터 연결을 다시 잇는 일도 하지 않는다.
            logs.Clear();
            graph.RemoveNode(added);
            bool isSame = CommandGraphExporter.IsUpToDate(graph);
            graph.ExportTarget = null;
            status = CommandGraphExporter.Export(graph, false, out _);
            Check("P5. Play Mode 중에는 데이터와 내용이 같아도 막음", isSame && status == CommandGraphExportStatus.Blocked && graph.ExportTarget == null && logs.Count == 1 && logs[0].Contains("Play Mode"), $"{isSame} {status} / {string.Join(" / ", logs)}");
            Application.logMessageReceived -= onLog;

            graph.ExportTarget = data;
            graph.AutoExportOnSave = false;
            UnityEditor.EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssetIfDirty(graph);
        }

        return End();
    }

    // ---------- 정리 ----------

    public static string Cleanup()
    {
        if (Application.isPlaying) return "Play Mode 를 종료한 뒤 실행하세요.";

        string guid = AssetDatabase.AssetPathToGUID(DATA_PATH);
        AssetDatabase.DeleteAsset(GRAPH_PATH);
        AssetDatabase.DeleteAsset(DATA_PATH);
        AssetDatabase.DeleteAsset(FOLDER);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        bool entryRemaining = !string.IsNullOrEmpty(guid) && settings.FindAssetEntry(guid) != null;
        if (entryRemaining)
        {
            settings.RemoveAssetEntry(guid);
        }

        // 테스트가 만든 빈 그룹·라벨은 지운다. 실제 그래프 데이터가 들어 있으면 그대로 둔다.
        string groupState = "없음";
        var group = settings.FindGroup(CommandGraphExporter.GROUP_NAME);
        if (group != null && group.entries.Count == 0)
        {
            settings.RemoveGroup(group);
            groupState = "빈 그룹 제거";
        }
        else if (group != null)
        {
            groupState = $"유지(항목 {group.entries.Count}개)";
        }

        bool isLabelUsed = settings.groups.Any(g => g != null && g.entries.Any(e => e.labels.Contains(CommandSystem.COMMAND_DATA_LABEL)));
        if (!isLabelUsed)
        {
            settings.RemoveLabel(CommandSystem.COMMAND_DATA_LABEL);
        }
        AssetDatabase.SaveAssets();

        return $"정리 완료. Addressables 항목: {(entryRemaining ? "수동 제거함" : "자동 제거됨")}, 그룹: {groupState}, 라벨: {(isLabelUsed ? "유지" : "제거")}";
    }

    // ---------- 그래프 삭제 (BUG-07) ----------

    private const string DELETE_FOLDER = FOLDER + "/Delete";
    private const string PLAY_DELETE_GRAPH = DELETE_FOLDER + "/PlayDelete.asset";
    private const string PLAY_DELETE_DATA = DELETE_FOLDER + "/PlayDelete_Data.asset";
    private const string PLAY_DELETE_FOLDER = DELETE_FOLDER + "/PlayFolder";
    private const string GROUP_FILE = "Assets/AddressableAssetsData/AssetGroups/CommandData.asset";

    /// <summary>삭제 훅이 예약한 처리가 끝날 때까지 기다린다.</summary>
    private static async Task WaitDelayCall()
    {
        for (int i = 0; i < 2; i++)
        {
            var source = new TaskCompletionSource<bool>();
            EditorApplication.delayCall += () => source.SetResult(true);
            await source.Task;
        }
    }

    private static string CreateExported(string path, int identifier)
    {
        CommandGraph graph = NewGraph(identifier);
        graph.AutoExportOnSave = false;
        graph.Connect(CommandGraph.START_NODE_ID, 0, graph.AddNode(new End(), Vector2.zero));
        AssetDatabase.CreateAsset(graph, path);
        CommandGraphExporter.Export(graph, true, out _);
        return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(graph.ExportTarget));
    }

    private static bool HasData(string path) => AssetDatabase.LoadAssetAtPath<CommandGraphData>(path) != null && File.Exists(path);
    private static bool IsRegisteredOnDisk(string guid) => File.ReadAllText(GROUP_FILE).Contains(guid);

    /// <summary>Edit Mode. 끝나면 RunDeletePlay 가 쓸 PlayDelete 그래프와 PlayFolder 폴더만 남긴다. RunDeleteCleanup 으로 정리한다.</summary>
    public static async Task<string> RunDelete()
    {
        Begin();
        if (Application.isPlaying) return "Edit Mode 에서 실행해야 합니다.";
        if (AssetDatabase.IsValidFolder(DELETE_FOLDER)) return "이전 시험의 폴더가 남아 있습니다. RunDeleteCleanup 을 먼저 실행하세요.";

        if (!AssetDatabase.IsValidFolder(FOLDER)) AssetDatabase.CreateFolder("Assets/ScriptableObects/CommandSystem", "_Smoke");
        AssetDatabase.CreateFolder(FOLDER, "Delete");
        string P(string name) => $"{DELETE_FOLDER}/{name}.asset";

        // 이름 변경 + 옛 이름의 새 그래프
        string dataGuid = CreateExported(P("Tuto"), 91201);
        bool registeredBefore = IsRegisteredOnDisk(dataGuid);
        AssetDatabase.RenameAsset(P("Tuto"), "Tuto2");
        await WaitDelayCall();
        Check("D1. 이름만 바꾸면 데이터 유지", registeredBefore && HasData(P("Tuto_Data")));

        AssetDatabase.CreateAsset(NewGraph(91202), P("Tuto"));
        AssetDatabase.DeleteAsset(P("Tuto"));
        await WaitDelayCall();
        Check("D2. 옛 이름의 새 그래프를 지워도 다른 그래프의 데이터 유지", HasData(P("Tuto_Data")) && IsRegisteredOnDisk(dataGuid));

        AssetDatabase.CopyAsset(P("Tuto2"), P("Copy"));
        bool copyPointsOriginal = AssetDatabase.LoadAssetAtPath<CommandGraph>(P("Copy")).ExportTarget == AssetDatabase.LoadAssetAtPath<CommandGraphData>(P("Tuto_Data"));
        AssetDatabase.DeleteAsset(P("Copy"));
        await WaitDelayCall();
        Check("D3. 복제본을 지워도 원본의 데이터 유지", copyPointsOriginal && HasData(P("Tuto_Data")) && IsRegisteredOnDisk(dataGuid));

        typeof(CommandGraphDeleteHook).GetMethod("OnWillDeleteAsset", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { P("Tuto2"), RemoveAssetOptions.MoveAssetToTrash });
        await WaitDelayCall();
        Check("D4. 삭제가 이루어지지 않으면 데이터 유지", HasData(P("Tuto_Data")));

        AssetDatabase.MoveAssetToTrash(P("Tuto2"));
        await WaitDelayCall();
        Check("D5. 이름을 바꾼 그래프를 지우면 옛 이름의 데이터도 지우고 등록 해제를 디스크에 저장", !File.Exists(P("Tuto_Data")) && !IsRegisteredOnDisk(dataGuid),
            $"file {File.Exists(P("Tuto_Data"))}, registered {IsRegisteredOnDisk(dataGuid)}");

        // 여러 개 동시 삭제
        string guidA = CreateExported(P("MultiA"), 91203);
        string guidB = CreateExported(P("MultiB"), 91204);
        string guidKeep = CreateExported(P("Keep"), 91205);
        AssetDatabase.MoveAssetsToTrash(new[] { P("MultiA"), P("MultiB") }, new List<string>());
        await WaitDelayCall();
        Check("D6. 여러 그래프를 함께 지우면 각자의 데이터만 지움",
            !File.Exists(P("MultiA_Data")) && !File.Exists(P("MultiB_Data")) && !IsRegisteredOnDisk(guidA) && !IsRegisteredOnDisk(guidB) && HasData(P("Keep_Data")) && IsRegisteredOnDisk(guidKeep));

        // 폴더 삭제: 안쪽 폴더의 그래프, 데이터는 폴더 밖
        AssetDatabase.CreateFolder(DELETE_FOLDER, "Outer");
        AssetDatabase.CreateFolder(DELETE_FOLDER + "/Outer", "Inner");
        string guidOut = CreateExported(P("Outer/Inner/Moved"), 91206);
        string guidIn = CreateExported(P("Outer/Inside"), 91207);
        AssetDatabase.MoveAsset(P("Outer/Inner/Moved_Data"), P("Moved_Data"));
        AssetDatabase.MoveAssetToTrash(DELETE_FOLDER + "/Outer");
        await WaitDelayCall();
        Check("D7. 폴더째 지우면 폴더 밖으로 옮긴 데이터도 지움", !File.Exists(P("Moved_Data")) && !IsRegisteredOnDisk(guidOut));
        Check("D8. 폴더째 지우면 폴더 안 데이터의 등록 해제도 디스크에 저장", !IsRegisteredOnDisk(guidIn) && HasData(P("Keep_Data")));

        // 에디터 밖에서 삭제 → 빌드 검사가 알림
        bool cleanBefore = !CommandGraphBuildCheck.CollectProblems().Any(p => p.Contains("원본 그래프가 없는"));
        File.Delete(P("Keep"));
        File.Delete(P("Keep") + ".meta");
        AssetDatabase.Refresh();
        await WaitDelayCall();
        List<string> problems = CommandGraphBuildCheck.CollectProblems().Where(p => p.Contains("원본 그래프가 없는")).ToList();
        Check("D9. 에디터 밖에서 지우면 데이터가 남고 빌드 검사가 알림", cleanBefore && HasData(P("Keep_Data")) && problems.Count == 1 && problems[0].Contains(P("Keep_Data")), string.Join(" / ", problems));
        AssetDatabase.DeleteAsset(P("Keep_Data"));

        // 데이터만 지우고 다시 export (BUG-13)
        CreateExported(P("Again"), 91209);
        CommandGraph again = AssetDatabase.LoadAssetAtPath<CommandGraph>(P("Again"));
        string firstHash = again.ExportTarget.SourceHash;
        AssetDatabase.DeleteAsset(P("Again_Data"));
        CommandGraphExporter.Export(again, true, out _);
        Check("D10. 데이터를 지우고 같은 내용으로 다시 export → 해시 같음", again.ExportTarget.SourceHash == firstHash);
        AssetDatabase.DeleteAsset(P("Again_Data"));
        again.AddVariable(new CommandGraphVariable("added", CommandVariableType.Int));
        CommandGraphExporter.Export(again, true, out _);
        Check("D11. 데이터를 지우고 다른 내용으로 다시 export → 버전은 1 로 같아도 해시가 다름", again.ExportTarget.ExportVersion == 1 && again.ExportTarget.SourceHash != firstHash);

        CreateExported(PLAY_DELETE_GRAPH, 91208);
        AssetDatabase.CreateFolder(DELETE_FOLDER, "PlayFolder");
        CreateExported(PLAY_DELETE_FOLDER + "/InFolder.asset", 91210);
        return End();
    }

    /// <summary>Play Mode. RunDelete 다음에 실행한다.</summary>
    public static async Task<string> RunDeletePlay()
    {
        Begin();
        if (!Application.isPlaying) return "Play Mode 에서 실행해야 합니다.";

        List<string> logs = new List<string>();
        Application.LogCallback capture = (message, stack, type) => { if (message.Contains("[CommandGraph]")) logs.Add($"{type}: {message}"); };
        Application.logMessageReceived += capture;
        AssetDatabase.DeleteAsset(PLAY_DELETE_GRAPH);
        await WaitDelayCall();
        Application.logMessageReceived -= capture;

        Check("DP1. Play Mode 중 그래프를 지우면 데이터는 남기고 경고", !File.Exists(PLAY_DELETE_GRAPH) && HasData(PLAY_DELETE_DATA)
            && logs.Count == 1 && logs[0].StartsWith("Warning") && logs[0].Contains(PLAY_DELETE_DATA), string.Join(" / ", logs));

        string keepGuid = AssetDatabase.AssetPathToGUID(PLAY_DELETE_DATA);
        string folderGuid = AssetDatabase.AssetPathToGUID(PLAY_DELETE_FOLDER + "/InFolder_Data.asset");
        bool registeredBefore = IsRegisteredOnDisk(folderGuid);
        AssetDatabase.DeleteAsset(PLAY_DELETE_FOLDER);
        await WaitDelayCall();
        Check("DP2. Play Mode 중 폴더째 지워도 등록 해제를 디스크에 저장, 남긴 데이터의 등록은 유지",
            registeredBefore && !IsRegisteredOnDisk(folderGuid) && IsRegisteredOnDisk(keepGuid), $"{registeredBefore} {IsRegisteredOnDisk(folderGuid)} {IsRegisteredOnDisk(keepGuid)}");
        return End();
    }

    /// <summary>삭제 시험이 만든 폴더만 지운다. 공용 그룹과 라벨은 건드리지 않는다.</summary>
    public static async Task<string> RunDeleteCleanup()
    {
        if (Application.isPlaying) return "Play Mode 를 종료한 뒤 실행하세요.";
        AssetDatabase.DeleteAsset(DELETE_FOLDER);
        if (AssetDatabase.IsValidFolder(FOLDER) && Directory.GetFileSystemEntries(FOLDER).Length == 0) AssetDatabase.DeleteAsset(FOLDER);
        await WaitDelayCall();
        AssetDatabase.SaveAssetIfDirty(AddressableAssetSettingsDefaultObject.Settings.FindGroup(CommandGraphExporter.GROUP_NAME));
        return $"정리 완료. 폴더 남음: {AssetDatabase.IsValidFolder(FOLDER)}";
    }
}
