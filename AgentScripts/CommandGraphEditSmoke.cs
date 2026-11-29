// CommandGraph 4단계(편집) 스모크 테스트 (설계 문서 12장 에디터 검증). 모두 Edit Mode.
//   unity command script run --file AgentScripts/CommandGraphEditSmoke.cs --entry CommandGraphEditSmoke.Run --timeout 120
// 임시 그래프를 Assets/ScriptableObects/CommandSystem/_Smoke/ 에 만들고 끝나면 지운다(실패해도 Cleanup 으로 지울 수 있음).
// 마지막에 샘플 그래프를 다시 연다.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public static class CommandGraphEditSmoke
{
    private const string SMOKE_FOLDER = "Assets/ScriptableObects/CommandSystem/_Smoke";
    private const string SMOKE_PATH = SMOKE_FOLDER + "/EditSmokeGraph.asset";
    private const string SAMPLE_PATH = "Assets/ScriptableObects/CommandSystem/Samples/SampleCommandGraph.asset";

    private static readonly StringBuilder REPORT = new StringBuilder();
    private static int failCount;

    private static CommandGraphWindow window;
    private static CommandGraph graph;
    private static CommandGraphEditModel model;

    // ---------- 도우미 ----------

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

    private static string Ids()
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < graph.Nodes.Count; i++) builder.Append(graph.Nodes[i].Id).Append(',');
        return builder.ToString();
    }

    private static bool HasEdge(int from, int port, int to)
    {
        for (int i = 0; i < graph.Edges.Count; i++)
        {
            CommandGraphEdge edge = graph.Edges[i];
            if (edge.FromNodeId == from && edge.FromPort == port && edge.ToNodeId == to) return true;
        }
        return false;
    }

    /// <summary>뷰가 데이터와 같아질 때까지 기다린다(노드 뷰 수, 그린 연결 수).</summary>
    private static Task<bool> WaitViewSynced()
    {
        CommandGraphCanvas canvas = window.Canvas;
        return WaitUntil(() => canvas.NodeViewCount == graph.Nodes.Count && canvas.EdgeLayer.DrawnEdgeCount == graph.Edges.Count, 3.0f);
    }

    private static void UndoStep()
    {
        Undo.PerformUndo();
    }

    private static void RedoStep()
    {
        Undo.PerformRedo();
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        int slash = folder.LastIndexOf('/');
        AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
    }

    // ---------- 마우스 이벤트(창으로 IMGUI 이벤트를 보내 UI Toolkit 포인터 이벤트로 처리되게 함) ----------

    private static async Task Mouse(UnityEngine.EventType type, Vector2 position, int button = 0, EventModifiers modifiers = EventModifiers.None)
    {
        Event evt = new Event { type = type, mousePosition = position, button = button, modifiers = modifiers, clickCount = 1 };
        if (type == UnityEngine.EventType.MouseDrag) evt.delta = Vector2.one;
        window.SendEvent(evt);
        await Task.Delay(40);
    }

    private static async Task Drag(Vector2 from, Vector2 to, EventModifiers modifiers = EventModifiers.None)
    {
        await Mouse(UnityEngine.EventType.MouseDown, from, 0, modifiers);
        await Mouse(UnityEngine.EventType.MouseDrag, Vector2.Lerp(from, to, 0.5f), 0, modifiers);
        await Mouse(UnityEngine.EventType.MouseDrag, to, 0, modifiers);
        await Mouse(UnityEngine.EventType.MouseUp, to, 0, modifiers);
    }

    private static async Task Command(string name)
    {
        window.Canvas.Focus();
        window.SendEvent(new Event { type = UnityEngine.EventType.ValidateCommand, commandName = name });
        window.SendEvent(new Event { type = UnityEngine.EventType.ExecuteCommand, commandName = name });
        await Task.Delay(60);
    }

    private static Vector2 HeaderPoint(int nodeId)
    {
        Rect bound = window.Canvas.FindNodeViewOrNull(nodeId).worldBound;
        return new Vector2(bound.center.x, bound.yMin + 8.0f);
    }

    private static Vector2 ConnectorPoint(CommandPortView port)
    {
        return port.Connector.worldBound.center;
    }

    // ---------- 진입점 ----------

    public static async Task<string> Run()
    {
        Cleanup();
        EnsureFolder(SMOKE_FOLDER);
        graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = 91002;
        graph.AutoExportOnSave = false;
        graph.ExcludeFromBuildCheck = true;
        graph.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));
        AssetDatabase.CreateAsset(graph, SMOKE_PATH);

        window = CommandGraphWindow.Open(graph);
        model = window.EditModel;
        Check("창·편집 모델 연결", model != null && model.Graph == graph);
        if (model == null) return Finish();

        await TestModelUndoRedo();
        await TestPrune();
        await TestSelectionAndInspector();
        await TestDrawers();
        await TestPointerInput();
        TestCreateMenuTypes();

        Cleanup();
        CommandGraph sample = AssetDatabase.LoadAssetAtPath<CommandGraph>(SAMPLE_PATH);
        if (sample != null) CommandGraphWindow.Open(sample);
        return Finish();
    }

    public static string Cleanup()
    {
        if (AssetDatabase.IsValidFolder(SMOKE_FOLDER))
        {
            AssetDatabase.DeleteAsset(SMOKE_FOLDER);
            return "정리 완료";
        }
        return "정리할 것 없음";
    }

    // ---------- 1. 편집 + Undo/Redo ----------

    private static async Task TestModelUndoRedo()
    {
        int wait = model.AddNode(typeof(WaitForSeconds), new Vector2(0, 0));
        int end = model.AddNode(typeof(End), new Vector2(300, 0));
        int parallel = model.AddNode(typeof(Parallel), new Vector2(300, 150));
        Check("1-1 노드 추가 3개(+Start), ID 2·3·4", graph.Nodes.Count == 4 && wait == 2 && end == 3 && parallel == 4, Ids());
        Check("1-2 뷰 반영", await WaitViewSynced());

        UndoStep();
        Check("1-3 Undo: 마지막 노드만 제거", graph.Nodes.Count == 3 && graph.FindNodeIndex(parallel) < 0, Ids());
        RedoStep();
        Check("1-4 Redo: 같은 ID 로 복원", graph.Nodes.Count == 4 && graph.FindNodeIndex(parallel) == 3, Ids());
        Check("1-5 Undo/Redo 후 뷰 반영", await WaitViewSynced());

        model.Connect(wait, 0, end);
        model.Connect(wait, 0, parallel);
        Check("1-6 같은 출력 포트 재연결은 교체", graph.Edges.Count == 1 && HasEdge(wait, 0, parallel));
        UndoStep();
        Check("1-7 Undo: 이전 연결 복원", graph.Edges.Count == 1 && HasEdge(wait, 0, end));

        int join = model.AddNodeConnected(typeof(Join), new Vector2(600, 150), parallel, 1, true);
        Check("1-8 출력 포트에서 노드 생성 + 자동 연결", graph.Nodes.Count == 5 && HasEdge(parallel, 1, join));
        UndoStep();
        Check("1-9 Undo 1단계로 노드·연결 함께 제거", graph.Nodes.Count == 4 && graph.Edges.Count == 1, $"nodes {graph.Nodes.Count}, edges {graph.Edges.Count}");
        RedoStep();
        Check("1-10 Redo 로 노드·연결 함께 복원", graph.Nodes.Count == 5 && HasEdge(parallel, 1, join));

        int before = model.AddNodeConnected(typeof(WaitForSeconds), new Vector2(150, 300), end, 0, false);
        Check("1-11 입력 포트에서 노드 생성 + 자동 연결(새 노드 출력 0 → 입력)", HasEdge(before, 0, end));

        Vector2 oldWait = graph.FindNodeOrNull(wait).Position;
        Vector2 oldEnd = graph.FindNodeOrNull(end).Position;
        model.MoveNodes(new List<int> { wait, end }, new List<Vector2> { new Vector2(10, 20), new Vector2(330, 40) });
        Check("1-12 여러 노드 이동", graph.FindNodeOrNull(wait).Position == new Vector2(10, 20) && graph.FindNodeOrNull(end).Position == new Vector2(330, 40));
        UndoStep();
        Check("1-13 Undo 1단계로 이동 전체 복원", graph.FindNodeOrNull(wait).Position == oldWait && graph.FindNodeOrNull(end).Position == oldEnd);

        model.SetEntryNode(wait);
        Check("1-14 진입 노드 지정", graph.EntryNodeId == wait);
        CommandNodeView entryView = null;
        await WaitUntil(() => (entryView = window.Canvas.FindNodeViewOrNull(wait)) != null && entryView.ClassListContains(CommandNodeView.USS_ENTRY), 2.0f);
        Check("1-15 진입 노드 표시 갱신", entryView != null && entryView.ClassListContains(CommandNodeView.USS_ENTRY));

        int edgesBefore = graph.Edges.Count;
        string idsBefore = Ids();
        model.RemoveNodes(new List<int> { parallel });
        Check("1-16 노드 삭제 시 붙은 연결도 삭제", graph.FindNodeIndex(parallel) < 0 && !HasEdge(parallel, 1, join) && !HasEdge(wait, 0, parallel));
        UndoStep();
        Check("1-17 Undo: 노드·연결·ID 그대로 복원", Ids() == idsBefore && graph.Edges.Count == edgesBefore, $"{Ids()} / edges {graph.Edges.Count}");

        model.DisconnectInput(end);
        Check("1-18 들어오는 연결 모두 해제", !HasEdge(before, 0, end));
        UndoStep();
        Check("1-19 Undo: 복원", HasEdge(before, 0, end));

        model.Disconnect(parallel, 1);
        Check("1-20 출력 포트 연결 해제", !HasEdge(parallel, 1, join));
        UndoStep();
        Check("1-21 Undo: 복원", HasEdge(parallel, 1, join));

        Check("1-22 최종 뷰 반영", await WaitViewSynced(), $"views {window.Canvas.NodeViewCount}/{graph.Nodes.Count}, edges {window.Canvas.EdgeLayer.DrawnEdgeCount}/{graph.Edges.Count}");
    }

    // ---------- 2. 포트 수 감소 시 끊긴 연결 자동 정리 ----------

    private static async Task TestPrune()
    {
        int parallel = FindNodeId(CommandContextType.Parallel);
        int join = FindNodeId(CommandContextType.Join);
        Check("2-0 준비: Parallel 포트 1 → Join", HasEdge(parallel, 1, join));

        // 노드 인스펙터와 같은 경로(SerializedObject)로 흐름 수를 1 로 줄인다.
        int index = graph.FindNodeIndex(parallel);
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        so.FindProperty($"nodes.Array.data[{index}].context.flowCount").intValue = 1;
        so.ApplyModifiedProperties();

        bool pruned = await WaitUntil(() => !HasEdge(parallel, 1, join), 3.0f);
        Check("2-1 범위 밖 포트 연결 자동 정리", pruned);

        UndoStep();
        await Task.Delay(600);
        Check("2-2 Undo: 정리만 되돌림(다시 정리되지 않음)", HasEdge(parallel, 1, join) && graph.FindNodeOrNull(parallel).Context.OutputPortCount == 1,
            $"edge {HasEdge(parallel, 1, join)}, ports {graph.FindNodeOrNull(parallel).Context.OutputPortCount}");
        UndoStep();
        await Task.Delay(400);
        Check("2-3 Undo: 흐름 수 복원, 연결 유지", graph.FindNodeOrNull(parallel).Context.OutputPortCount == 2 && HasEdge(parallel, 1, join));
        Check("2-4 뷰 반영", await WaitViewSynced());
    }

    // ---------- 3. 선택·노드 인스펙터 ----------

    private static async Task TestSelectionAndInspector()
    {
        CommandGraphSelection selection = window.Selection;
        CommandNodeInspector inspector = window.NodeInspector;
        int wait = FindNodeId(CommandContextType.WaitForSeconds);

        selection.Set(wait);
        Check("3-1 선택 표시", window.Canvas.FindNodeViewOrNull(wait).IsSelected);
        Check("3-2 노드 인스펙터 바인딩", inspector.BoundNodeId == wait && inspector.FieldCount >= 2, $"bound {inspector.BoundNodeId}, fields {inspector.FieldCount}");

        // 인스펙터 경로로 값 변경 → 데이터 반영
        int index = graph.FindNodeIndex(wait);
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        so.FindProperty($"nodes.Array.data[{index}].context.second").floatValue = 3.5f;
        so.ApplyModifiedProperties();
        await WaitUntil(() => UnityEditor.EditorUtility.GetDirtyCount(graph) >= 0, 0.3f);
        Check("3-3 값 변경 후 인스펙터 재바인딩 없음(같은 노드)", inspector.BoundNodeId == wait);
        UndoStep();

        selection.Set(FindNodeId(CommandContextType.End));
        selection.Add(wait);
        Check("3-4 다중 선택 시 인스펙터는 안내만", selection.Count == 2 && inspector.BoundNodeId == CommandGraph.NO_NODE);

        // 선택 노드 삭제(Delete 명령 경로) 후 Undo
        int count = graph.Nodes.Count;
        window.Canvas.DeleteSelection();
        Check("3-5 선택 삭제", graph.Nodes.Count == count - 2 && selection.Count == 0);
        UndoStep();
        Check("3-6 Undo: 복원", graph.Nodes.Count == count);
        await WaitViewSynced();

        // 선택된 노드가 Undo 로 사라지면 선택에서 빠져야 한다.
        int temp = model.AddNode(typeof(End), new Vector2(900, 300));
        selection.Set(temp);
        UndoStep();
        bool removed = await WaitUntil(() => !selection.Contains(temp), 2.0f);
        Check("3-7 Undo 로 사라진 노드는 선택에서 제거", removed && inspector.BoundNodeId == CommandGraph.NO_NODE);
    }

    // ---------- 4. 드로어 ----------

    private static async Task TestDrawers()
    {
        List<Type> conditions = ManagedReferenceTypeDrawer.GetCandidateTypes(typeof(CommandCondition));
        Check("4-1 조건 후보 타입", conditions.Contains(typeof(ConstantCondition)) && conditions.Contains(typeof(VariableCondition)), string.Join(",", conditions));
        List<Type> begins = ManagedReferenceTypeDrawer.GetCandidateTypes(typeof(BeginCommandCondition));
        Check("4-2 시작 조건 후보 타입", begins.Contains(typeof(OnceBeginCondition)));

        // Branch 추가 → 선택 → 인스펙터에 타입 선택 드로어가 쓰이는지
        int branch = model.AddNode(typeof(Branch), new Vector2(600, 0));
        window.Selection.Set(branch);
        await Task.Delay(100);
        VisualElement typeDrawer = window.NodeInspector.Q(className: ManagedReferenceTypeDrawer.USS_CLASS);
        Check("4-3 Branch 조건에 타입 선택 드로어 적용", typeDrawer != null);

        string path = $"nodes.Array.data[{graph.FindNodeIndex(branch)}].context.condition";
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        ManagedReferenceTypeDrawer.SetType(so, path, typeof(VariableCondition));
        Branch branchContext = (Branch)graph.FindNodeOrNull(branch).Context;
        Check("4-4 타입 선택: VariableCondition", branchContext.Condition is VariableCondition);
        bool childrenShown = await WaitUntil(() => window.NodeInspector.Q(className: GraphVariableReferenceDrawer.USS_CLASS) != null, 2.0f);
        Check("4-5 바꾼 타입의 하위 필드 표시(변수 참조 드로어 포함)", childrenShown);

        so.Update();
        SerializedProperty variable = so.FindProperty(path + ".variable");
        GraphVariableReferenceDrawer.ApplyVariable(variable, graph.Variables[0]);
        so.Update();
        string described = GraphVariableReferenceDrawer.Describe(graph, so.FindProperty(path + ".variable"), out bool broken);
        Check("4-6 변수 드롭다운 선택 결과(이름·타입 복사)", !broken && described == "count (Int)", described);

        CommandGraphValidationResult result = CommandGraphValidator.Validate(graph);
        bool brokenReported = false;
        for (int i = 0; i < result.issues.Count; i++) brokenReported |= result.issues[i].nodeId == branch && result.issues[i].message.Contains("변수");
        Check("4-7 유효한 변수 참조는 검증 오류 없음", !brokenReported);

        Undo.IncrementCurrentGroup();
        ManagedReferenceTypeDrawer.SetType(so, path, null);
        Check("4-8 None 선택", branchContext.Condition == null);
        UndoStep();
        Check("4-9 Undo: 조건 복원", ((Branch)graph.FindNodeOrNull(branch).Context).Condition is VariableCondition);

        VisualElement settingsDrawer = window.rootVisualElement.Q<CommandGraphSettingsPanel>().Q(className: ManagedReferenceTypeDrawer.USS_CLASS);
        Check("4-10 설정 패널 시작 조건에 타입 선택 드로어 적용", settingsDrawer != null);
    }

    // ---------- 5. 마우스 조작(실제 이벤트 경로) ----------

    private static async Task TestPointerInput()
    {
        CommandGraphCanvas canvas = window.Canvas;
        canvas.SetView(new Vector2(40, 40), 1.0f);
        await WaitViewSynced();
        await Task.Delay(100);

        // 5-1 노드 드래그
        int wait = FindNodeId(CommandContextType.WaitForSeconds);
        Vector2 oldPosition = graph.FindNodeOrNull(wait).Position;
        Vector2 start = HeaderPoint(wait);
        await Drag(start, start + new Vector2(60, 30));
        Vector2 moved = graph.FindNodeOrNull(wait).Position - oldPosition;
        Check("5-1 노드 드래그 이동", (moved - new Vector2(60, 30)).sqrMagnitude < 1.0f, moved.ToString());
        Check("5-2 클릭한 노드 선택", window.Selection.Single == wait);
        UndoStep();
        Check("5-3 Undo: 이동 복원", graph.FindNodeOrNull(wait).Position == oldPosition);
        await WaitViewSynced();
        await Task.Delay(100);

        // 5-4 사각 선택: 캔버스 왼쪽 위 빈 곳부터 모든 노드를 덮도록
        canvas.FrameAll();
        await Task.Delay(150);
        Rect area = canvas.worldBound;
        await Drag(area.min + new Vector2(2, 2), area.max - new Vector2(2, 2));
        Check("5-4 사각 선택으로 전체 선택", window.Selection.Count == graph.Nodes.Count, $"{window.Selection.Count}/{graph.Nodes.Count}");

        // 5-5 빈 곳 클릭은 선택 해제
        await Mouse(UnityEngine.EventType.MouseDown, area.min + new Vector2(2, 2));
        await Mouse(UnityEngine.EventType.MouseUp, area.min + new Vector2(2, 2));
        Check("5-5 빈 곳 클릭으로 선택 해제", window.Selection.Count == 0);

        // 5-6 포트 드래그 연결: Branch True → End 입력
        canvas.SetView(new Vector2(40, 40), 0.6f);
        await Task.Delay(150);
        int branch = FindNodeId(CommandContextType.Branch);
        int end = FindNodeId(CommandContextType.End);
        CommandPortView truePort = canvas.FindNodeViewOrNull(branch).GetOutputPortOrNull(Branch.TRUE_PORT);
        CommandPortView endInput = canvas.FindNodeViewOrNull(end).InputPort;
        await Drag(ConnectorPoint(truePort), ConnectorPoint(endInput));
        Check("5-6 포트 드래그로 연결", HasEdge(branch, Branch.TRUE_PORT, end));
        Check("5-7 드래그 후 임시 연결선 정리", !canvas.EdgeLayer.HasPreview);
        UndoStep();
        Check("5-8 Undo: 연결 취소", !HasEdge(branch, Branch.TRUE_PORT, end));
        await WaitViewSynced();
        await Task.Delay(100);

        // 5-9 Delete 명령(키보드 Delete 와 같은 경로)
        window.Selection.Set(end);
        int count = graph.Nodes.Count;
        await Command("SoftDelete");
        Check("5-9 SoftDelete 명령으로 선택 노드 삭제", graph.Nodes.Count == count - 1 && graph.FindNodeIndex(end) < 0);
        UndoStep();
        Check("5-10 Undo: 복원", graph.Nodes.Count == count);

        // 5-11 SelectAll 명령
        await Command("SelectAll");
        Check("5-11 SelectAll 명령", window.Selection.Count == graph.Nodes.Count);
        window.Selection.Clear();
    }

    private static void TestCreateMenuTypes()
    {
        IReadOnlyList<Type> types = CommandNodeCreateDropdown.GetCreatableTypes();
        Type[] expected = { typeof(WaitEnterScene), typeof(WaitForSeconds), typeof(SavePoint), typeof(SetVariable), typeof(Branch), typeof(Parallel), typeof(Join), typeof(End) };
        bool all = true;
        for (int i = 0; i < expected.Length; i++)
        {
            bool found = false;
            for (int j = 0; j < types.Count; j++) found |= types[j] == expected[i];
            all &= found;
        }
        Check("6-1 생성 메뉴가 명령 타입 8종을 모두 수집", all && types.Count == expected.Length, types.Count.ToString());
    }

    private static int FindNodeId(CommandContextType type)
    {
        for (int i = 0; i < graph.Nodes.Count; i++)
        {
            if (graph.Nodes[i].Context != null && graph.Nodes[i].Context.CommandContextType == type) return graph.Nodes[i].Id;
        }
        return CommandGraph.NO_NODE;
    }
}
