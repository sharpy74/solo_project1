// CommandGraph 4단계(편집) 스모크 테스트 (설계 문서 12장 에디터 검증). 모두 Edit Mode.
//   unity command script run --file AgentScripts/CommandGraphEditSmoke.cs --entry CommandGraphEditSmoke.Run --timeout 120
// 끄는 도중의 편집만: --entry CommandGraphEditSmoke.RunDragCancel
// 에디터 밖에서 파일이 바뀐 경우만: RunFileChange (Edit Mode), RunFileChangePlay (Play Mode)
// 임시 그래프를 Assets/ScriptableObects/CommandSystem/_Smoke/ 에 만들고 끝나면 지운다(실패해도 Cleanup 으로 지울 수 있음).
// 마지막에 샘플 그래프를 다시 연다.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.UIElements;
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
        int save = model.AddNode(typeof(SavePoint), new Vector2(0, 0));
        int end = model.AddNode(typeof(End), new Vector2(300, 0));
        int parallel = model.AddNode(typeof(Parallel), new Vector2(300, 150));
        Check("1-1 노드 추가 3개(+Start), ID 2·3·4", graph.Nodes.Count == 4 && save == 2 && end == 3 && parallel == 4, Ids());
        Check("1-2 뷰 반영", await WaitViewSynced());

        UndoStep();
        Check("1-3 Undo: 마지막 노드만 제거", graph.Nodes.Count == 3 && graph.FindNodeIndex(parallel) < 0, Ids());
        RedoStep();
        Check("1-4 Redo: 같은 ID 로 복원", graph.Nodes.Count == 4 && graph.FindNodeIndex(parallel) == 3, Ids());
        Check("1-5 Undo/Redo 후 뷰 반영", await WaitViewSynced());

        model.Connect(save, 0, end);
        model.Connect(save, 0, parallel);
        Check("1-6 같은 출력 포트 재연결은 교체", graph.Edges.Count == 1 && HasEdge(save, 0, parallel));
        UndoStep();
        Check("1-7 Undo: 이전 연결 복원", graph.Edges.Count == 1 && HasEdge(save, 0, end));

        int join = model.AddNodeConnected(typeof(Join), new Vector2(600, 150), parallel, 1, true);
        Check("1-8 출력 포트에서 노드 생성 + 자동 연결", graph.Nodes.Count == 5 && HasEdge(parallel, 1, join));
        UndoStep();
        Check("1-9 Undo 1단계로 노드·연결 함께 제거", graph.Nodes.Count == 4 && graph.Edges.Count == 1, $"nodes {graph.Nodes.Count}, edges {graph.Edges.Count}");
        RedoStep();
        Check("1-10 Redo 로 노드·연결 함께 복원", graph.Nodes.Count == 5 && HasEdge(parallel, 1, join));

        int before = model.AddNodeConnected(typeof(SavePoint), new Vector2(150, 300), end, 0, false);
        Check("1-11 입력 포트에서 노드 생성 + 자동 연결(새 노드 출력 0 → 입력)", HasEdge(before, 0, end));

        Vector2 oldSave = graph.FindNodeOrNull(save).Position;
        Vector2 oldEnd = graph.FindNodeOrNull(end).Position;
        model.MoveNodes(new List<int> { save, end }, new List<Vector2> { new Vector2(10, 20), new Vector2(330, 40) });
        Check("1-12 여러 노드 이동", graph.FindNodeOrNull(save).Position == new Vector2(10, 20) && graph.FindNodeOrNull(end).Position == new Vector2(330, 40));
        UndoStep();
        Check("1-13 Undo 1단계로 이동 전체 복원", graph.FindNodeOrNull(save).Position == oldSave && graph.FindNodeOrNull(end).Position == oldEnd);

        model.SetEntryNode(save);
        Check("1-14 진입 노드 지정", graph.EntryNodeId == save);
        CommandNodeView entryView = null;
        await WaitUntil(() => (entryView = window.Canvas.FindNodeViewOrNull(save)) != null && entryView.ClassListContains(CommandNodeView.USS_ENTRY), 2.0f);
        Check("1-15 진입 노드 표시 갱신", entryView != null && entryView.ClassListContains(CommandNodeView.USS_ENTRY));

        int edgesBefore = graph.Edges.Count;
        string idsBefore = Ids();
        model.RemoveNodes(new List<int> { parallel });
        Check("1-16 노드 삭제 시 붙은 연결도 삭제", graph.FindNodeIndex(parallel) < 0 && !HasEdge(parallel, 1, join) && !HasEdge(save, 0, parallel));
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
        int save = FindNodeId(CommandContextType.SavePoint);

        selection.Set(save);
        Check("3-1 선택 표시", window.Canvas.FindNodeViewOrNull(save).IsSelected);
        Check("3-2 노드 인스펙터 바인딩", inspector.BoundNodeId == save && inspector.FieldCount >= 2, $"bound {inspector.BoundNodeId}, fields {inspector.FieldCount}");

        // 인스펙터 경로로 값 변경 → 데이터 반영
        int index = graph.FindNodeIndex(save);
        SerializedObject so = new SerializedObject(graph);
        Undo.IncrementCurrentGroup();
        so.FindProperty($"nodes.Array.data[{index}].context.waitSceneOnResume").boolValue = false;
        so.ApplyModifiedProperties();
        await WaitUntil(() => UnityEditor.EditorUtility.GetDirtyCount(graph) >= 0, 0.3f);
        Check("3-3 값 변경 후 인스펙터 재바인딩 없음(같은 노드)", inspector.BoundNodeId == save);
        UndoStep();

        selection.Set(FindNodeId(CommandContextType.End));
        selection.Add(save);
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
        int save = FindNodeId(CommandContextType.SavePoint);
        Vector2 oldPosition = graph.FindNodeOrNull(save).Position;
        Vector2 start = HeaderPoint(save);
        await Drag(start, start + new Vector2(60, 30));
        Vector2 moved = graph.FindNodeOrNull(save).Position - oldPosition;
        Check("5-1 노드 드래그 이동", (moved - new Vector2(60, 30)).sqrMagnitude < 1.0f, moved.ToString());
        Check("5-2 클릭한 노드 선택", window.Selection.Single == save);
        UndoStep();
        Check("5-3 Undo: 이동 복원", graph.FindNodeOrNull(save).Position == oldPosition);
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

    // ---------- 7. 끄는 도중의 편집 (BUG-14) ----------

    private static readonly List<string> ERRORS = new List<string>();

    private static void CaptureError(string message, string stack, LogType type)
    {
        if (type != LogType.Log && type != LogType.Warning) ERRORS.Add($"{type}: {message.Split('\n')[0]}");
    }

    /// <summary>누른 채 끌기만 하고 놓지 않는다.</summary>
    private static async Task HoldDrag(Vector2 from, Vector2 to)
    {
        ERRORS.Clear();
        await Mouse(UnityEngine.EventType.MouseDown, from);
        await Mouse(UnityEngine.EventType.MouseDrag, Vector2.Lerp(from, to, 0.5f));
        await Mouse(UnityEngine.EventType.MouseDrag, to);
    }

    private static async Task Escape()
    {
        window.SendEvent(new Event { type = UnityEngine.EventType.KeyDown, keyCode = KeyCode.Escape });
        await Task.Delay(60);
    }

    private static async Task Settle()
    {
        await WaitViewSynced();
        await Task.Delay(100);
    }

    /// <summary>Edit Mode. 끄는 도중의 편집만 따로 시험한다.</summary>
    public static async Task<string> RunDragCancel()
    {
        // 사용자가 열어 둔 창을 빌려 쓰면 끝난 뒤 보던 그래프로 되돌린다.
        CommandGraphWindow[] opened = Resources.FindObjectsOfTypeAll<CommandGraphWindow>();
        CommandGraph previous = opened.Length > 0 && opened[0].Canvas != null ? opened[0].Canvas.Graph : null;

        Cleanup();
        EnsureFolder(SMOKE_FOLDER);
        graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = 91002;
        graph.AutoExportOnSave = false;
        graph.ExcludeFromBuildCheck = true;
        AssetDatabase.CreateAsset(graph, SMOKE_PATH);
        window = CommandGraphWindow.Open(graph);
        model = window.EditModel;
        window.Canvas.SetView(new Vector2(40, 40), 1.0f);

        Application.logMessageReceived += CaptureError;
        await TestDragCancel();
        Application.logMessageReceived -= CaptureError;

        if (previous != null) CommandGraphWindow.Open(previous);
        else if (opened.Length == 0) window.Close();
        Cleanup();
        return Finish();
    }

    private static async Task TestDragCancel()
    {
        CommandGraphCanvas canvas = window.Canvas;
        Vector2 offset = new Vector2(60, 30);
        int save = model.AddNode(typeof(SavePoint), new Vector2(250, 0));
        int end = model.AddNode(typeof(End), new Vector2(500, 0));
        await Settle();

        // 노드를 끄는 도중 삭제
        Vector2 savePosition = graph.FindNodeOrNull(save).Position;
        Vector2 point = HeaderPoint(save);
        await HoldDrag(point, point + offset);
        await Command("SoftDelete");
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Check("7-1 끄는 도중 삭제하고 놓아도 오류 없음", graph.FindNodeIndex(save) < 0 && ERRORS.Count == 0, string.Join(" / ", ERRORS));
        UndoStep();
        Check("7-2 Undo 1단계로 원래 위치에 복원", graph.FindNodeIndex(save) >= 0 && graph.FindNodeOrNull(save).Position == savePosition);
        await Settle();

        // Start 는 지워지지 않으므로 함께 끌다 지우면 Start 만 남는다
        Vector2 startPosition = graph.FindNodeOrNull(CommandGraph.START_NODE_ID).Position;
        window.Selection.SetRange(new List<int> { CommandGraph.START_NODE_ID, save });
        point = HeaderPoint(save);
        await HoldDrag(point, point + offset);
        await Command("SoftDelete");
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Check("7-3 Start 와 함께 끌다 삭제하면 Start 는 제자리", graph.FindNodeIndex(save) < 0 && graph.FindNodeOrNull(CommandGraph.START_NODE_ID).Position == startPosition && ERRORS.Count == 0, string.Join(" / ", ERRORS));
        UndoStep();
        await Settle();

        // 끌던 노드의 생성을 Undo
        int added = model.AddNode(typeof(End), new Vector2(250, 200));
        await Settle();
        point = HeaderPoint(added);
        await HoldDrag(point, point + offset);
        UndoStep();
        await Task.Delay(60);
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Check("7-4 끌던 노드의 생성을 Undo 해도 오류 없음", graph.FindNodeIndex(added) < 0 && ERRORS.Count == 0, string.Join(" / ", ERRORS));

        // 다른 편집을 Undo
        added = model.AddNode(typeof(End), new Vector2(250, 200));
        await Settle();
        point = HeaderPoint(save);
        await HoldDrag(point, point + offset);
        UndoStep();
        await Task.Delay(60);
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Check("7-5 끄는 도중 Undo 하면 끌기 취소", graph.FindNodeIndex(added) < 0 && graph.FindNodeOrNull(save).Position == savePosition && ERRORS.Count == 0, graph.FindNodeOrNull(save).Position.ToString());
        await Settle();

        // 선택된 노드의 포트에서 선을 끌다가 삭제
        window.Selection.Set(save);
        await Settle();
        Vector2 from = ConnectorPoint(canvas.FindNodeViewOrNull(save).GetOutputPortOrNull(0));
        Vector2 to = HeaderPoint(end);
        await HoldDrag(from, to);
        bool hadPreview = canvas.EdgeLayer.HasPreview;
        await Command("SoftDelete");
        bool hasPreview = canvas.EdgeLayer.HasPreview;
        await Mouse(UnityEngine.EventType.MouseUp, to);
        Check("7-6 선을 끌다가 출발 노드를 지워도 오류 없음", hadPreview && !hasPreview && graph.FindNodeIndex(save) < 0 && graph.Edges.Count == 0 && ERRORS.Count == 0, $"{hadPreview} {hasPreview} " + string.Join(" / ", ERRORS));
        UndoStep();
        await Settle();

        // Esc
        point = HeaderPoint(save);
        await HoldDrag(point, point + offset);
        await Escape();
        bool isSelectionKept = window.Selection.Single == save;
        Vector2 viewOffset = HeaderPoint(save) - point;
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Check("7-7 끄는 도중 Esc: 끌기만 취소하고 선택 유지", isSelectionKept && viewOffset.sqrMagnitude < 1.0f && graph.FindNodeOrNull(save).Position == savePosition && ERRORS.Count == 0, $"{isSelectionKept} {viewOffset} {graph.FindNodeOrNull(save).Position}");
        await Escape();
        Check("7-8 끌지 않을 때 Esc: 선택 해제", window.Selection.Count == 0);

        // 사각 선택 도중 Esc
        Vector2 corner = canvas.worldBound.min + new Vector2(2, 2);
        await HoldDrag(corner, canvas.worldBound.max - new Vector2(2, 2));
        int selectedCount = window.Selection.Count;
        await Escape();
        await Mouse(UnityEngine.EventType.MouseDrag, corner + offset);
        await Mouse(UnityEngine.EventType.MouseUp, corner + offset);
        Check("7-9 사각 선택 도중 Esc: 고른 선택은 남기고 끝냄", selectedCount == graph.Nodes.Count && window.Selection.Count == selectedCount && ERRORS.Count == 0, $"{selectedCount} {window.Selection.Count}");
        window.Selection.Clear();

        // 평소 끌기, 끄는 도중 창 갱신
        await Settle();
        point = HeaderPoint(save);
        await HoldDrag(point, point + offset);
        UnityEditor.EditorUtility.SetDirty(graph);
        await Task.Delay(400);
        await Mouse(UnityEngine.EventType.MouseUp, point + offset);
        Vector2 moved = graph.FindNodeOrNull(save).Position - savePosition;
        Check("7-10 취소한 뒤에도 끌기가 되고, 주기적인 창 갱신에는 취소되지 않음", (moved - offset / canvas.Scale).sqrMagnitude < 1.0f && ERRORS.Count == 0, moved.ToString());
    }

    // ---------- 8. 에디터 밖에서 파일이 바뀜 (BUG-15) ----------

    private const string SMOKE_DATA_PATH = SMOKE_FOLDER + "/EditSmokeGraph_Data.asset";

    private static async Task WriteFile(string path, string text)
    {
        System.IO.File.WriteAllText(path, text);
        AssetDatabase.Refresh();
        await Task.Delay(500);
    }

    private static int SettingsIdentifier()
    {
        PropertyField field = window.rootVisualElement.Query<PropertyField>().Where(f => f.bindingPath == "identifier").First();
        return field.Q<IntegerField>().value;
    }

    private static CommandGraphWindow[] OpenFileGraph(out CommandGraph previous)
    {
        CommandGraphWindow[] opened = Resources.FindObjectsOfTypeAll<CommandGraphWindow>();
        previous = opened.Length > 0 && opened[0].Canvas != null ? opened[0].Canvas.Graph : null;

        Cleanup();
        EnsureFolder(SMOKE_FOLDER);
        graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = 91002;
        graph.AutoExportOnSave = false;
        graph.ExcludeFromBuildCheck = true;
        int save = graph.AddNode(new SavePoint(), new Vector2(200, 0));
        int end = graph.AddNode(new End(), new Vector2(500, 0));
        graph.FindNodeOrNull(save).Description = "before";
        graph.Connect(CommandGraph.START_NODE_ID, 0, save);
        graph.Connect(save, 0, end);
        AssetDatabase.CreateAsset(graph, SMOKE_PATH);
        AssetDatabase.SaveAssetIfDirty(graph);
        window = CommandGraphWindow.Open(graph);
        model = window.EditModel;
        return opened;
    }

    private static void CloseFileGraph(CommandGraphWindow[] opened, CommandGraph previous)
    {
        if (previous != null) CommandGraphWindow.Open(previous);
        else if (opened.Length == 0) window.Close();
        Cleanup();
    }

    /// <summary>Edit Mode. 창을 연 채 그래프와 데이터 파일을 밖에서 바꾼다.</summary>
    public static async Task<string> RunFileChange()
    {
        if (Application.isPlaying) return "Edit Mode 에서 실행해야 합니다.";
        CommandGraphWindow[] opened = OpenFileGraph(out CommandGraph previous);
        CommandGraphExporter.Export(graph, true, out _);
        await Settle();
        await Task.Delay(300);
        ERRORS.Clear();
        Application.logMessageReceived += CaptureError;

        CommandGraphCanvas canvas = window.Canvas;
        int save = FindNodeId(CommandContextType.SavePoint);
        int end = FindNodeId(CommandContextType.End);
        string original = System.IO.File.ReadAllText(SMOKE_PATH);
        string originalData = System.IO.File.ReadAllText(SMOKE_DATA_PATH);
        bool isUpToDate = window.StatusText.StartsWith("최신");
        window.Selection.Set(save);
        await Task.Delay(100);

        // 위치, 식별자, 설명이 바뀐 파일
        await WriteFile(SMOKE_PATH, original.Replace("{x: 200, y: 0}", "{x: 260, y: 40}").Replace("identifier: 91002", "identifier: 91003").Replace("description: before", "description: after"));
        CommandNodeView view = canvas.FindNodeViewOrNull(save);
        Check("8-1 그래프 파일이 바뀌면 화면과 상태 갱신", isUpToDate && view.style.left.value.value == 260.0f && window.StatusText.StartsWith("export 필요"), $"{view.style.left.value.value} {window.StatusText}");
        string description = window.NodeInspector.Q<TextField>("").value;
        Check("8-2 노드 인스펙터와 설정 패널 갱신", description == "after" && SettingsIdentifier() == 91003, $"{description} {SettingsIdentifier()}");
        await Task.Delay(600);
        Check("8-3 한 번만 갱신하고 그래프를 고치지 않음", ReferenceEquals(view, canvas.FindNodeViewOrNull(save)) && !UnityEditor.EditorUtility.IsDirty(graph));

        await WriteFile(SMOKE_PATH, original);
        Check("8-4 되돌리면 다시 최신", canvas.FindNodeViewOrNull(save).style.left.value.value == 200.0f && window.StatusText.StartsWith("최신"), window.StatusText);

        // 데이터 파일
        await WriteFile(SMOKE_DATA_PATH, System.Text.RegularExpressions.Regex.Replace(originalData, "sourceHash: \\w+", "sourceHash: old"));
        Check("8-5 데이터 파일이 바뀌면 상태 갱신", window.StatusText.StartsWith("export 필요"), window.StatusText);
        await WriteFile(SMOKE_DATA_PATH, originalData);
        bool isRestored = window.StatusText.StartsWith("최신");
        AssetDatabase.DeleteAsset(SMOKE_DATA_PATH);
        await Task.Delay(500);
        Check("8-6 데이터를 지우면 상태 갱신", isRestored && window.StatusText.StartsWith("export 필요 (데이터 없음)"), window.StatusText);

        // 끄는 도중 노드가 사라진 파일
        int a = original.IndexOf("  - id: " + end);
        int b = original.IndexOf("  edges:");
        string removed = original.Substring(0, a) + "  edges: []" + original.Substring(original.IndexOf("\n  variables:"));
        window.Selection.Set(end);
        await Task.Delay(100);
        Vector2 point = HeaderPoint(end);
        await Mouse(UnityEngine.EventType.MouseDown, point);
        await Mouse(UnityEngine.EventType.MouseDrag, point + new Vector2(20, 10));
        await Mouse(UnityEngine.EventType.MouseDrag, point + new Vector2(40, 20));
        await WriteFile(SMOKE_PATH, removed);
        await Mouse(UnityEngine.EventType.MouseUp, point + new Vector2(40, 20));
        Check("8-7 끌던 노드가 파일에서 사라져도 오류 없이 갱신", a > 0 && b > a && graph.Nodes.Count == 2 && canvas.NodeViewCount == 2 && window.Selection.Count == 0 && ERRORS.Count == 0, $"{graph.Nodes.Count} {canvas.NodeViewCount} {window.Selection.Count} " + string.Join(" / ", ERRORS));

        // 평소 편집과 저장
        model.MoveNodes(new[] { save }, new[] { new Vector2(320, 0) });
        AssetDatabase.SaveAssetIfDirty(graph);
        await Task.Delay(500);
        view = canvas.FindNodeViewOrNull(save);
        await Task.Delay(600);
        Check("8-8 편집하고 저장한 뒤에는 갱신이 반복되지 않음", ReferenceEquals(view, canvas.FindNodeViewOrNull(save)) && view.style.left.value.value == 320.0f && ERRORS.Count == 0);

        Application.logMessageReceived -= CaptureError;
        CloseFileGraph(opened, previous);
        return Finish();
    }

    /// <summary>Play Mode. 화면만 갱신되고 재생은 계속되는지 본다.</summary>
    public static async Task<string> RunFileChangePlay()
    {
        if (!Application.isPlaying) return "Play Mode 에서 실행해야 합니다.";
        CommandGraphWindow[] opened = OpenFileGraph(out CommandGraph previous);
        await Settle();
        await Task.Delay(300);
        ERRORS.Clear();
        Application.logMessageReceived += CaptureError;
        int save = FindNodeId(CommandContextType.SavePoint);
        await WriteFile(SMOKE_PATH, System.IO.File.ReadAllText(SMOKE_PATH).Replace("{x: 200, y: 0}", "{x: 260, y: 40}"));
        Application.logMessageReceived -= CaptureError;
        float x = window.Canvas.FindNodeViewOrNull(save).style.left.value.value;
        Check("8P-1 Play Mode 중에도 화면 갱신, 재생 유지", x == 260.0f && Application.isPlaying && !UnityEditor.EditorUtility.IsDirty(graph) && ERRORS.Count == 0, $"{x} " + string.Join(" / ", ERRORS));
        CloseFileGraph(opened, previous);
        return Finish();
    }

    private static void TestCreateMenuTypes()
    {
        IReadOnlyList<Type> types = CommandNodeCreateDropdown.GetCreatableTypes();
        Type[] expected = { typeof(SavePoint), typeof(SetVariable), typeof(Branch), typeof(Parallel), typeof(Join), typeof(End) };
        bool all = true;
        for (int i = 0; i < expected.Length; i++)
        {
            bool found = false;
            for (int j = 0; j < types.Count; j++) found |= types[j] == expected[i];
            all &= found;
        }
        Check("6-1 생성 메뉴가 명령 타입 6종을 모두 수집", all && types.Count == expected.Length, types.Count.ToString());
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
