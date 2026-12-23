// CommandGraph 5단계(복사/붙여넣기·스타일·디버그) 스모크 테스트 (설계 문서 12장).
// 1) Edit Mode: unity command script run --file AgentScripts/CommandGraphPolishSmoke.cs --entry CommandGraphPolishSmoke.RunEdit --timeout 120
// 2) Edit Mode: --entry CommandGraphPolishSmoke.PreparePlay   (디버그용 그래프를 만들고 export)
// 3) Title 씬 Play Mode 진입 후: --entry CommandGraphPolishSmoke.RunPlay --timeout 60
// 4) Play Mode 종료 후: --entry CommandGraphPolishSmoke.Cleanup   (테스트 에셋, 빈 CommandData 그룹·라벨 제거, 샘플 다시 열기)
// 테스트 에셋은 Assets/ScriptableObects/CommandSystem/_Smoke/ 에 만든다.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.UIElements;

public static class CommandGraphPolishSmoke
{
    private const string FOLDER = "Assets/ScriptableObects/CommandSystem/_Smoke";
    private const string EDIT_PATH = FOLDER + "/PolishSmokeGraph.asset";
    private const string OTHER_PATH = FOLDER + "/PolishSmokeOther.asset";
    private const string PLAY_PATH = FOLDER + "/PolishPlayGraph.asset";
    private const string SAMPLE_PATH = "Assets/ScriptableObects/CommandSystem/Samples/SampleCommandGraph.asset";
    private const int PLAY_ID = 91003;

    private static readonly StringBuilder REPORT = new StringBuilder();
    private static int failCount;

    private static CommandGraphWindow window;
    private static CommandGraph graph;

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

    private static void Check(string name, bool condition, string detail = "")
    {
        if (!condition) failCount++;
        REPORT.AppendLine($"[{(condition ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? "  | " + detail : "")}");
    }

    private static string Finish()
    {
        string head = failCount == 0 ? "ALL PASS" : $"FAIL {failCount}";
        string text = head + "\n" + REPORT;
        REPORT.Clear();
        failCount = 0;
        return text;
    }

    private static async Task<bool> WaitUntil(Func<bool> condition, float seconds)
    {
        double end = EditorApplication.timeSinceStartup + seconds;
        while (!condition())
        {
            if (EditorApplication.timeSinceStartup > end) return false;
            await Task.Delay(30);
        }
        return true;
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

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder(FOLDER)) AssetDatabase.CreateFolder("Assets/ScriptableObects/CommandSystem", "_Smoke");
    }

    private static bool HasEdge(CommandGraph target, int from, int port, int to)
    {
        for (int i = 0; i < target.Edges.Count; i++)
        {
            CommandGraphEdge edge = target.Edges[i];
            if (edge.FromNodeId == from && edge.FromPort == port && edge.ToNodeId == to) return true;
        }
        return false;
    }

    private static int FindNodeId(CommandGraph target, CommandContextType type, int skip = 0)
    {
        for (int i = 0; i < target.Nodes.Count; i++)
        {
            if (target.Nodes[i].Context != null && target.Nodes[i].Context.CommandContextType == type && skip-- == 0) return target.Nodes[i].Id;
        }
        return CommandGraph.NO_NODE;
    }

    private static async Task Command(string name)
    {
        window.Canvas.Focus();
        window.SendEvent(new Event { type = UnityEngine.EventType.ValidateCommand, commandName = name });
        window.SendEvent(new Event { type = UnityEngine.EventType.ExecuteCommand, commandName = name });
        await Task.Delay(60);
    }

    private static Task<bool> WaitViewSynced()
    {
        CommandGraphCanvas canvas = window.Canvas;
        return WaitUntil(() => canvas.Graph == graph && canvas.NodeViewCount == graph.Nodes.Count && canvas.EdgeLayer.DrawnEdgeCount == graph.Edges.Count, 3.0f);
    }

    private static CommandVariableReference Ref(string name, CommandVariableType type) => new CommandVariableReference(name, type, -1);

    /// <summary>SavePoint → Branch(count == 1) → True: End / False: SetVariable(count += 1). 변수 count(Int), flag(Bool).</summary>
    private static CommandGraph BuildEditGraph()
    {
        CommandGraph target = ScriptableObject.CreateInstance<CommandGraph>();
        target.Identifier = 91004;
        target.AutoExportOnSave = false;
        target.ExcludeFromBuildCheck = true;
        target.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
        target.AddVariable(new CommandGraphVariable("flag", CommandVariableType.Bool));

        VariableCondition condition = new VariableCondition();
        Set(condition, "variable", Ref("count", CommandVariableType.Int));
        Set(condition, "intValue", 1);

        SetVariable increase = new SetVariable();
        Set(increase, "variable", Ref("count", CommandVariableType.Int));
        Set(increase, "operation", CommandVariableOperation.Add);
        Set(increase, "intValue", 1);

        int wait = target.AddNode(Set(new SavePoint(), "waitSceneOnResume", false), new Vector2(0, 0));
        int branch = target.AddNode(Set(new Branch(), "condition", condition), new Vector2(250, 0));
        int end = target.AddNode(new End(), new Vector2(500, -60));
        int setVar = target.AddNode(increase, new Vector2(500, 80));
        target.EntryNodeId = wait;
        target.Connect(wait, 0, branch);
        target.Connect(branch, Branch.TRUE_PORT, end);
        target.Connect(branch, Branch.FALSE_PORT, setVar);
        return target;
    }

    // ---------- Edit Mode ----------

    public static async Task<string> RunEdit()
    {
        DeleteSmokeAssets();
        EnsureFolder();
        graph = BuildEditGraph();
        AssetDatabase.CreateAsset(graph, EDIT_PATH);
        window = CommandGraphWindow.Open(graph);
        await WaitViewSynced();

        await TestCopyPaste();
        await TestStartNode();
        await TestCrossGraphAndInvalidClipboard();
        await TestVariableTypeFields();
        await TestStyles();

        DeleteSmokeAssets();
        OpenSample();
        return Finish();
    }

    private static async Task TestCopyPaste()
    {
        CommandGraphSelection selection = window.Selection;
        int wait = FindNodeId(graph, CommandContextType.SavePoint);
        int branch = FindNodeId(graph, CommandContextType.Branch);
        int nodeCount = graph.Nodes.Count;
        int edgeCount = graph.Edges.Count;

        // 1. 복사(Ctrl+C 명령) → 클립보드 형식
        selection.SetRange(new List<int> { wait, branch });
        await Command("Copy");
        string clipboard = EditorGUIUtility.systemCopyBuffer;
        Check("1-1 Copy 명령: 클립보드 머리말", clipboard != null && clipboard.StartsWith(CommandGraphClipboard.PREFIX), clipboard?.Substring(0, Math.Min(40, clipboard.Length)) ?? "null");
        Check("1-2 붙여넣기 가능 판정", CommandGraphClipboard.CanPaste());

        // 2. 붙여넣기(Ctrl+V 명령)
        await Command("Paste");
        Check("1-3 Paste: 노드 2개 추가", graph.Nodes.Count == nodeCount + 2, $"{graph.Nodes.Count}");
        List<int> pasted = new List<int>(selection.Ids);
        Check("1-4 붙여넣은 노드가 선택됨(새 ID)", pasted.Count == 2 && !pasted.Contains(wait) && !pasted.Contains(branch), string.Join(",", pasted));

        int newWait = pasted.Count == 2 ? pasted[0] : -1;
        int newBranch = pasted.Count == 2 ? pasted[1] : -1;
        Check("1-5 선택 범위 안의 연결만 새 ID 로 복제", HasEdge(graph, newWait, 0, newBranch) && graph.Edges.Count == edgeCount + 1, $"edges {graph.Edges.Count}");

        CommandGraphNode oldWaitNode = graph.FindNodeOrNull(wait);
        CommandGraphNode newWaitNode = graph.FindNodeOrNull(newWait);
        CommandGraphNode oldBranchNode = graph.FindNodeOrNull(branch);
        CommandGraphNode newBranchNode = graph.FindNodeOrNull(newBranch);
        bool deepCopied = newWaitNode != null && newBranchNode != null
            && !ReferenceEquals(oldWaitNode.Context, newWaitNode.Context)
            && !(bool)Get(newWaitNode.Context, "waitSceneOnResume")
            && !ReferenceEquals(((Branch)oldBranchNode.Context).Condition, ((Branch)newBranchNode.Context).Condition)
            && ((Branch)newBranchNode.Context).Condition is VariableCondition;
        Check("1-6 깊은 복사(명령·중첩 조건이 새 인스턴스, 값 유지)", deepCopied);
        Check("1-7 상대 위치 유지", newWaitNode != null && newBranchNode != null
            && (newBranchNode.Position - newWaitNode.Position - (oldBranchNode.Position - oldWaitNode.Position)).sqrMagnitude < 0.01f);
        Check("1-8 진입 노드는 복사하지 않음", graph.EntryNodeId == wait);
        Check("1-9 공유 인스턴스 검증 오류 없음", !CommandGraphValidator.Validate(graph).issues.Any(i => i.message.Contains("공유")));

        Undo.PerformUndo();
        Check("1-10 Undo 1단계로 붙여넣기 취소", graph.Nodes.Count == nodeCount && graph.Edges.Count == edgeCount);
        await WaitViewSynced();

        // 3. 복제(Ctrl+D)
        selection.Set(wait);
        await Command("Duplicate");
        int duplicated = selection.Single;
        CommandGraphNode duplicatedNode = graph.FindNodeOrNull(duplicated);
        Check("1-11 Duplicate: +30 위치에 복제·선택", duplicatedNode != null && duplicated != wait
            && duplicatedNode.Position == graph.FindNodeOrNull(wait).Position + new Vector2(30, 30));
        Check("1-12 Duplicate 는 클립보드를 바꾸지 않음", EditorGUIUtility.systemCopyBuffer == clipboard);
        Undo.PerformUndo();

        // 4. 잘라내기(Ctrl+X) → 붙여넣기
        int end = FindNodeId(graph, CommandContextType.End);
        selection.Set(end);
        await Command("Cut");
        Check("1-13 Cut: 삭제 + 클립보드 갱신", graph.FindNodeIndex(end) < 0 && EditorGUIUtility.systemCopyBuffer != clipboard);
        await Command("Paste");
        Check("1-14 잘라낸 노드 붙여넣기(새 ID)", graph.Nodes.Count == nodeCount && FindNodeId(graph, CommandContextType.End) != CommandGraph.NO_NODE);
        Undo.PerformUndo();
        Undo.PerformUndo();
        Check("1-15 Undo 2단계로 원래 상태(연결 포함)", graph.FindNodeIndex(end) >= 0 && HasEdge(graph, branch, Branch.TRUE_PORT, end));
        await WaitViewSynced();
    }

    private static int CountStart(CommandGraph target)
    {
        int count = 0;
        for (int i = 0; i < target.Nodes.Count; i++)
        {
            if (target.Nodes[i].Context is Start) count++;
        }
        return count;
    }

    /// <summary>7단계: Start 노드는 복사·삭제·잘라내기·복제 대상이 아니고 입력 포트가 없다.</summary>
    private static async Task TestStartNode()
    {
        CommandGraphSelection selection = window.Selection;
        int start = CommandGraph.START_NODE_ID;
        int wait = FindNodeId(graph, CommandContextType.SavePoint);
        int nodeCount = graph.Nodes.Count;

        CommandNodeView startView = window.Canvas.FindNodeViewOrNull(start);
        Check("S-1 Start 노드 뷰: 입력 포트 없음(숨김)", startView != null && !startView.HasInputPort
            && startView.InputPort.resolvedStyle.display == DisplayStyle.None);

        // Start + 다른 노드 복사 → 붙여넣기: Start 는 빠진다.
        selection.SetRange(new List<int> { start, wait });
        await Command("Copy");
        await Command("Paste");
        Check("S-2 Start 포함 복사·붙여넣기: Start 제외 1개만 추가", graph.Nodes.Count == nodeCount + 1 && CountStart(graph) == 1, $"{graph.Nodes.Count}");
        Undo.PerformUndo();
        await WaitViewSynced();

        // Start 만 선택: 복사·잘라내기·복제·삭제 모두 아무 일도 없다.
        string clipboard = EditorGUIUtility.systemCopyBuffer;
        selection.Set(start);
        await Command("Copy");
        await Command("Cut");
        await Command("Duplicate");
        await Command("SoftDelete");
        Check("S-3 Start 만 선택: 복사·잘라내기·복제·삭제 무시", graph.Nodes.Count == nodeCount && CountStart(graph) == 1
            && EditorGUIUtility.systemCopyBuffer == clipboard && selection.Contains(start), $"{graph.Nodes.Count}");

        // 전체 선택 후 삭제: Start 만 남고 선택 유지.
        await Command("SelectAll");
        await Command("SoftDelete");
        Check("S-4 전체 선택 삭제: Start 만 남고 선택 유지", graph.Nodes.Count == 1 && graph.Nodes[0].Id == start && selection.Single == start,
            $"{graph.Nodes.Count}");
        Check("S-5 진입 노드가 지워지면 Start 로 복귀", graph.EntryNodeId == start);
        Undo.PerformUndo();
        Check("S-6 Undo: 노드·진입 복원", graph.Nodes.Count == nodeCount && graph.EntryNodeId == wait);
        await WaitViewSynced();
    }

    private static async Task TestCrossGraphAndInvalidClipboard()
    {
        CommandGraphSelection selection = window.Selection;
        int branch = FindNodeId(graph, CommandContextType.Branch);
        selection.Set(branch);
        await Command("Copy");
        string clipboard = EditorGUIUtility.systemCopyBuffer;

        // 다른 그래프로 붙여넣기: 변수 선언이 없으므로 검증기가 깨진 참조를 보고해야 한다.
        CommandGraph other = ScriptableObject.CreateInstance<CommandGraph>();
        other.Identifier = 91005;
        other.ExcludeFromBuildCheck = true;
        other.AutoExportOnSave = false;
        AssetDatabase.CreateAsset(other, OTHER_PATH);
        CommandGraph previous = graph;
        graph = other;
        window = CommandGraphWindow.Open(other);
        await WaitViewSynced();
        await Command("Paste");
        Check("2-1 다른 그래프로 붙여넣기(Start 뒤에 추가)", other.Nodes.Count == 2 && other.Nodes[1].Context is Branch);
        bool brokenReported = CommandGraphValidator.Validate(other).issues.Any(i => i.severity == CommandGraphIssueSeverity.Error && i.message.Contains("count"));
        Check("2-2 선언 없는 변수 참조는 검증 오류", brokenReported);

        // 형식이 다른 클립보드: 붙여넣기 불가
        EditorGUIUtility.systemCopyBuffer = "hello";
        Check("2-3 일반 텍스트는 붙여넣기 불가", !CommandGraphClipboard.CanPaste());
        await Command("Paste");
        Check("2-4 일반 텍스트 Paste 명령은 무시", other.Nodes.Count == 2);

        // 깨진 JSON(머리말은 있음): 처리하지 않는다(9.6-2). 실제 Paste 명령 경로에서 예외 로그 1건만 남고 그래프는 그대로여야 한다.
        EditorGUIUtility.systemCopyBuffer = CommandGraphClipboard.PREFIX + "{ broken";
        int exceptionCount = 0;
        Application.LogCallback onLog = (condition, stackTrace, type) =>
        {
            if (type == LogType.Exception) exceptionCount++;
        };
        int nodeCount = other.Nodes.Count;
        int edgeCount = other.Edges.Count;
        int dirtyCount = UnityEditor.EditorUtility.GetDirtyCount(other);
        Application.logMessageReceived += onLog;
        await Command("Paste");
        Application.logMessageReceived -= onLog;
        Check("2-5 깨진 데이터 Paste: 예외 로그만 남고 그래프·dirty 그대로(의도된 예외 1건)",
            exceptionCount == 1 && other.Nodes.Count == nodeCount && other.Edges.Count == edgeCount && UnityEditor.EditorUtility.GetDirtyCount(other) == dirtyCount,
            $"exceptions {exceptionCount}, nodes {other.Nodes.Count}, dirty {dirtyCount}→{UnityEditor.EditorUtility.GetDirtyCount(other)}");

        EditorGUIUtility.systemCopyBuffer = clipboard;
        graph = previous;
        window = CommandGraphWindow.Open(previous);
        await WaitViewSynced();
    }

    private static async Task TestVariableTypeFields()
    {
        CommandNodeInspector inspector = window.NodeInspector;
        int setVar = FindNodeId(graph, CommandContextType.SetVariable);
        window.Selection.Set(setVar);
        await Task.Delay(100);

        List<VisualElement> fields = inspector.Query(className: VariableTypeFieldDrawer.USS_CLASS).ToList();
        List<VisualElement> visible = fields.Where(f => f.resolvedStyle.display != DisplayStyle.None).ToList();
        Check("3-1 SetVariable: 값 필드 3개 중 Int 1개만 표시", fields.Count == 3 && visible.Count == 1 && visible[0] is IntegerField,
            $"fields {fields.Count}, visible {string.Join(",", visible.Select(v => v.GetType().Name))}");

        // 변수를 Bool 로 바꾸면 Toggle 만 보여야 한다.
        int index = graph.FindNodeIndex(setVar);
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        GraphVariableReferenceDrawer.ApplyVariable(so.FindProperty($"nodes.Array.data[{index}].context.variable"), graph.Variables[1]);
        bool switched = await WaitUntil(() =>
        {
            List<VisualElement> shown = inspector.Query(className: VariableTypeFieldDrawer.USS_CLASS).ToList().Where(f => f.resolvedStyle.display != DisplayStyle.None).ToList();
            return shown.Count == 1 && shown[0] is Toggle;
        }, 2.0f);
        Check("3-2 변수를 Bool 로 바꾸면 Toggle 만 표시", switched);
        Undo.PerformUndo();

        // Branch 안의 VariableCondition(중첩 SerializeReference)에도 적용
        window.Selection.Set(FindNodeId(graph, CommandContextType.Branch));
        await Task.Delay(100);
        List<VisualElement> conditionFields = inspector.Query(className: VariableTypeFieldDrawer.USS_CLASS).ToList();
        int conditionVisible = conditionFields.Count(f => f.resolvedStyle.display != DisplayStyle.None);
        Check("3-3 VariableCondition(중첩)에도 타입별 표시", conditionFields.Count == 3 && conditionVisible == 1, $"fields {conditionFields.Count}, visible {conditionVisible}");
    }

    private static async Task TestStyles()
    {
        CommandGraphCanvas canvas = window.Canvas;
        int branch = FindNodeId(graph, CommandContextType.Branch);

        // 선택 노드에 붙은 연결 강조: Branch 는 들어오는 1 + 나가는 2
        window.Selection.Set(branch);
        bool highlighted = await WaitUntil(() => canvas.EdgeLayer.SelectedEdgeCount == 3, 2.0f);
        Check("4-1 선택 노드에 붙은 연결 강조", highlighted, $"{canvas.EdgeLayer.SelectedEdgeCount}");
        Check("4-2 강조해도 전체 그린 연결 수 유지", canvas.EdgeLayer.DrawnEdgeCount == graph.Edges.Count);
        window.Selection.Clear();
        await WaitUntil(() => canvas.EdgeLayer.SelectedEdgeCount == 0, 2.0f);
        Check("4-3 선택 해제 시 강조 해제", canvas.EdgeLayer.SelectedEdgeCount == 0);

        // 오류 배지: Branch 조건 제거 → "오류 n"
        string path = $"nodes.Array.data[{graph.FindNodeIndex(branch)}].context.condition";
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        ManagedReferenceTypeDrawer.SetType(so, path, null);
        bool badge = await WaitUntil(() => canvas.FindNodeViewOrNull(branch)?.IssueBadgeText.StartsWith("오류") == true, 2.0f);
        Check("4-4 오류 배지 표시", badge, canvas.FindNodeViewOrNull(branch)?.IssueBadgeText ?? "");
        Undo.PerformUndo();
        bool cleared = await WaitUntil(() => canvas.FindNodeViewOrNull(branch)?.IssueBadgeText == string.Empty, 2.0f);
        Check("4-5 오류 해소 시 배지 제거", cleared);

        Check("4-6 Play Mode 가 아니면 디버그 표시 없음", window.DebugHighlighter.State == CommandGraphDebugState.NotPlaying && window.DebugText.Length == 0);
    }

    // ---------- Play Mode 디버그 ----------

    public static string PreparePlay()
    {
        if (Application.isPlaying) return "Edit Mode 에서 실행하세요.";
        EnsureFolder();
        AssetDatabase.DeleteAsset(PLAY_PATH);

        CommandGraph target = ScriptableObject.CreateInstance<CommandGraph>();
        target.Identifier = PLAY_ID;
        target.AutoExportOnSave = false;
        target.ExcludeFromBuildCheck = true;
        int wait = target.AddNode(new SavePoint(), new Vector2(0, 0));
        int end = target.AddNode(new End(), new Vector2(250, 0));
        target.EntryNodeId = wait;
        target.Connect(wait, 0, end);
        AssetDatabase.CreateAsset(target, PLAY_PATH);

        CommandGraphExportStatus status = CommandGraphExporter.Export(target, true, out CommandGraphValidationResult result);
        CommandGraphWindow.Open(target);
        return $"export: {status}\n{result.ToReport()}";
    }

    public static async Task<string> RunPlay()
    {
        if (!Application.isPlaying) return "Play Mode 에서 실행해야 합니다.";

        CommandGraph target = AssetDatabase.LoadAssetAtPath<CommandGraph>(PLAY_PATH);
        Check("P0 디버그용 그래프 존재", target != null);
        if (target == null) return Finish();

        window = CommandGraphWindow.Open(target);
        graph = target;

        float end = Time.realtimeSinceStartup + 30.0f;
        while (!(CommandSystem.IsDataLoaded && CommandSystem.IsSceneStarted) && Time.realtimeSinceStartup < end) await Task.Delay(20);
        Check("P1 데이터 로드·씬 시작", CommandSystem.IsDataLoaded && CommandSystem.IsSceneStarted);

        bool idle = await WaitUntil(() => window.DebugHighlighter.State == CommandGraphDebugState.Idle, 2.0f);
        Check("P2 실행 전: 실행 중 아님", idle, window.DebugText);

        CommandSystem.ResetProgress(PLAY_ID);
        CommandContext waitSlot = SwapContext(PLAY_ID, 1, new SmokeWait { second = 3.0f }); // Start 0, 대기 자리 1
        bool started = CommandSystem.CreateNewCommandBehaviour(PLAY_ID);
        int waitId = FindNodeId(target, CommandContextType.SavePoint);
        bool running = await WaitUntil(() => window.Canvas.FindNodeViewOrNull(waitId)?.RunningFlowCount == 1, 2.0f);
        Check("P3 실행 중 노드 하이라이트(Wait)", started && running, window.DebugText);
        Check("P4 상태 표시: 실행 중 1개 · 흐름 1개", window.DebugText.Contains("실행 중 1개") && window.DebugText.Contains("흐름 1개"), window.DebugText);
        Check("P5 실행 중 클래스 적용", window.Canvas.FindNodeViewOrNull(waitId)?.ClassListContains(CommandNodeView.USS_RUNNING) == true);

        // 그래프 값을 바꾸면 데이터와 해시가 달라져 위치 표시를 막아야 한다.
        int index = target.FindNodeIndex(waitId);
        SerializedObject so = new SerializedObject(target);
        Undo.IncrementCurrentGroup();
        so.FindProperty($"nodes.Array.data[{index}].context.waitSceneOnResume").boolValue = false;
        so.ApplyModifiedProperties();
        bool outdated = await WaitUntil(() => window.DebugHighlighter.State == CommandGraphDebugState.Outdated, 2.0f);
        Check("P6 그래프가 데이터와 다르면 Outdated, 하이라이트 해제", outdated && window.Canvas.FindNodeViewOrNull(waitId)?.RunningFlowCount == 0, window.DebugText);
        Undo.PerformUndo();
        bool restored = await WaitUntil(() => window.DebugHighlighter.State == CommandGraphDebugState.Running, 2.0f);
        Check("P7 Undo 로 같아지면 다시 표시", restored, window.DebugText);

        bool finished = await WaitUntil(() => window.DebugHighlighter.State == CommandGraphDebugState.Idle, 5.0f);
        Check("P8 실행 끝나면 하이라이트 해제", finished && window.Canvas.FindNodeViewOrNull(waitId)?.RunningFlowCount == 0, window.DebugText);
        SwapContext(PLAY_ID, 1, waitSlot);

        return Finish();
    }

    // ---------- 정리 ----------

    public static string Cleanup()
    {
        if (Application.isPlaying) return "Play Mode 를 종료한 뒤 실행하세요.";

        string dataGuid = AssetDatabase.AssetPathToGUID(FOLDER + "/PolishPlayGraph_Data.asset");
        DeleteSmokeAssets();

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!string.IsNullOrEmpty(dataGuid) && settings.FindAssetEntry(dataGuid) != null)
        {
            settings.RemoveAssetEntry(dataGuid);
        }

        // 테스트가 만든 빈 그룹·라벨은 지운다. 실제 그래프 데이터가 들어 있으면 그대로 둔다.
        var group = settings.FindGroup(CommandGraphExporter.GROUP_NAME);
        string groupState = group == null ? "없음" : group.entries.Count == 0 ? "빈 그룹 제거" : $"유지(항목 {group.entries.Count}개)";
        if (group != null && group.entries.Count == 0)
        {
            settings.RemoveGroup(group);
        }

        bool isLabelUsed = settings.groups.Any(g => g != null && g.entries.Any(e => e.labels.Contains(CommandSystem.COMMAND_DATA_LABEL)));
        if (!isLabelUsed)
        {
            settings.RemoveLabel(CommandSystem.COMMAND_DATA_LABEL);
        }
        AssetDatabase.SaveAssets();
        OpenSample();
        return $"정리 완료. 그룹: {groupState}, 라벨: {(isLabelUsed ? "유지" : "제거")}";
    }

    private static void DeleteSmokeAssets()
    {
        if (AssetDatabase.IsValidFolder(FOLDER))
        {
            AssetDatabase.DeleteAsset(FOLDER);
        }
    }

    private static void OpenSample()
    {
        CommandGraph sample = AssetDatabase.LoadAssetAtPath<CommandGraph>(SAMPLE_PATH);
        if (sample != null) CommandGraphWindow.Open(sample);
    }
}
