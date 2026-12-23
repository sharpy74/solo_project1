// CommandGraph 3단계(에디터 골격) 스모크 테스트 (설계 문서 12장 에디터 검증).
// 모두 Edit Mode 에서 실행한다.
// 1) 샘플 생성: unity command script run --file AgentScripts/CommandGraphWindowSmoke.cs --entry CommandGraphWindowSmoke.CreateSample
//    (이미 있으면 그대로 둔다. --args '[true]' 로 다시 만든다.)
// 2) 창 검증:   --entry CommandGraphWindowSmoke.Run --timeout 60
//    이후 unity command capture editor_window --window CommandGraphWindow --output-path Screenshots/CommandGraphWindow.png
// 3) 오류 표시·에셋 삭제 처리: --entry CommandGraphWindowSmoke.RunIssues --timeout 60
//    임시 에셋은 Assets/ScriptableObects/CommandSystem/_Smoke/ 에 만들고 끝나면 지운다.
using System;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

public static class CommandGraphWindowSmoke
{
    public const string SAMPLE_FOLDER = "Assets/ScriptableObects/CommandSystem/Samples";
    public const string SAMPLE_PATH = SAMPLE_FOLDER + "/SampleCommandGraph.asset";
    private const string SMOKE_FOLDER = "Assets/ScriptableObects/CommandSystem/_Smoke";
    private const string SMOKE_PATH = SMOKE_FOLDER + "/WindowSmokeGraph.asset";
    private const int SAMPLE_ID = 90001;

    private static readonly StringBuilder REPORT = new StringBuilder();
    private static int failCount;

    // ---------- 도우미 ----------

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

    private static CommandVariableReference Ref(string name, CommandVariableType type) => new CommandVariableReference(name, type, -1);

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

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        int slash = folder.LastIndexOf('/');
        AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
    }

    /// <summary>count 를 바꾸지 않는 SetVariable(병렬 구간을 채우는 용도).</summary>
    private static SetVariable KeepCount()
    {
        SetVariable command = new SetVariable();
        Set(command, "variable", Ref("count", CommandVariableType.Int));
        Set(command, "operation", CommandVariableOperation.Add);
        Set(command, "intValue", 0);
        return command;
    }

    /// <summary>
    /// 샘플: Start → SavePoint → Parallel(2) → SetVariable / SetVariable → Join(All) → SetVariable(count += 1)
    ///       → Branch(count == 1) → True: SavePoint → End / False: End
    /// </summary>
    private static CommandGraph BuildSampleGraph()
    {
        CommandGraph graph = ScriptableObject.CreateInstance<CommandGraph>();
        graph.Identifier = SAMPLE_ID;
        graph.ProgressPolicy = CommandProgressPolicy.ResumeFromSavePoint;
        graph.AutoExportOnSave = false;
        graph.ExcludeFromBuildCheck = true;
        graph.BeginCondition = new OnceBeginCondition();
        graph.AddVariable(new CommandGraphVariable("count", CommandVariableType.Int));

        SetVariable increase = new SetVariable();
        Set(increase, "variable", Ref("count", CommandVariableType.Int));
        Set(increase, "operation", CommandVariableOperation.Add);
        Set(increase, "intValue", 1);

        VariableCondition isFirst = new VariableCondition();
        Set(isFirst, "variable", Ref("count", CommandVariableType.Int));
        Set(isFirst, "compareOperator", CommandCompareOperator.Equal);
        Set(isFirst, "intValue", 1);

        int enter = graph.AddNode(new SavePoint(), new Vector2(0, 0));
        int parallel = graph.AddNode(Set(new Parallel(), "flowCount", 2), new Vector2(240, 0));
        int wait1 = graph.AddNode(KeepCount(), new Vector2(480, -90));
        int wait2 = graph.AddNode(KeepCount(), new Vector2(480, 90));
        int join = graph.AddNode(Set(new Join(), "mode", CommandJoinMode.All), new Vector2(720, 0));
        int setVar = graph.AddNode(increase, new Vector2(960, 0));
        int branch = graph.AddNode(Set(new Branch(), "condition", isFirst), new Vector2(1200, 0));
        int save = graph.AddNode(new SavePoint(), new Vector2(1440, -90));
        int endTrue = graph.AddNode(new End(), new Vector2(1680, -90));
        int endFalse = graph.AddNode(new End(), new Vector2(1440, 90));

        // 진입은 기본값(Start) 그대로 둔다.
        graph.FindNodeOrNull(CommandGraph.START_NODE_ID).Position = new Vector2(-240, 0);
        graph.Connect(CommandGraph.START_NODE_ID, 0, enter);
        graph.Connect(enter, 0, parallel);
        graph.Connect(parallel, 0, wait1);
        graph.Connect(parallel, 1, wait2);
        graph.Connect(wait1, 0, join);
        graph.Connect(wait2, 0, join);
        graph.Connect(join, 0, setVar);
        graph.Connect(setVar, 0, branch);
        graph.Connect(branch, Branch.TRUE_PORT, save);
        graph.Connect(save, 0, endTrue);
        graph.Connect(branch, Branch.FALSE_PORT, endFalse);
        return graph;
    }

    // ---------- 진입점 ----------

    public static string CreateSample(bool recreate = false)
    {
        if (AssetDatabase.LoadAssetAtPath<CommandGraph>(SAMPLE_PATH) != null)
        {
            if (!recreate) return "이미 있음: " + SAMPLE_PATH;
            AssetDatabase.DeleteAsset(SAMPLE_PATH);
        }

        EnsureFolder(SAMPLE_FOLDER);
        AssetDatabase.CreateAsset(BuildSampleGraph(), SAMPLE_PATH);
        AssetDatabase.SaveAssets();
        return "생성: " + SAMPLE_PATH;
    }

    public static async Task<string> Run()
    {
        CommandGraph graph = AssetDatabase.LoadAssetAtPath<CommandGraph>(SAMPLE_PATH);
        Check("샘플 에셋 존재", graph != null, SAMPLE_PATH);
        if (graph == null) return Finish();

        // 1. 에셋 열기 경로([OnOpenAsset])로 연다.
        bool opened = AssetDatabase.OpenAsset(graph);
        CommandGraphWindow window = EditorWindow.HasOpenInstances<CommandGraphWindow>() ? EditorWindow.GetWindow<CommandGraphWindow>() : null;
        Check("OpenAsset 으로 창 열림", opened && window != null && window.Graph == graph);
        if (window == null) return Finish();

        CommandGraphCanvas canvas = window.Canvas;
        bool laidOut = await WaitUntil(() => canvas.NodeViewCount == graph.Nodes.Count && canvas.EdgeLayer.DrawnEdgeCount == graph.Edges.Count, 5.0f);
        Check("노드 뷰 수 = 노드 수", canvas.NodeViewCount == graph.Nodes.Count, $"{canvas.NodeViewCount}/{graph.Nodes.Count}");
        Check("그린 연결 수 = 연결 수", canvas.EdgeLayer.DrawnEdgeCount == graph.Edges.Count, $"{canvas.EdgeLayer.DrawnEdgeCount}/{graph.Edges.Count}");
        Check("레이아웃 완료", laidOut);

        // 2. 노드 표시: 진입 노드, 포트 수, 분류
        CommandNodeView entry = canvas.FindNodeViewOrNull(graph.EntryNodeId);
        Check("진입 노드 표시", entry != null && entry.ClassListContains(CommandNodeView.USS_ENTRY));
        bool portsMatch = true;
        for (int i = 0; i < graph.Nodes.Count; i++)
        {
            CommandGraphNode node = graph.Nodes[i];
            CommandNodeView view = canvas.FindNodeViewOrNull(node.Id);
            portsMatch &= view != null && view.OutputPortCount == node.Context.OutputPortCount;
        }
        Check("출력 포트 수 일치", portsMatch);
        Check("유효한 샘플은 오류 표시 없음", !HasAnyError(canvas));
        Check("상태 표시: export 필요 + 빌드 검사 제외", window.StatusText.Contains("export 필요") && window.StatusText.Contains("빌드 검사 제외"), window.StatusText);

        // 3. 줌·팬
        canvas.SetView(Vector2.zero, 1.0f);
        Vector2 pivot = new Vector2(200, 150);
        Vector2 before = canvas.CanvasToGraph(pivot);
        canvas.ZoomAt(pivot, 1.5f);
        Vector2 after = canvas.CanvasToGraph(pivot);
        Check("포인터 기준 줌(피벗 고정)", Mathf.Approximately(canvas.Scale, 1.5f) && (before - after).sqrMagnitude < 0.0001f, $"scale={canvas.Scale}, before={before}, after={after}");

        canvas.ZoomAt(pivot, 100.0f);
        Check("줌 상한", Mathf.Approximately(canvas.Scale, CommandGraphCanvas.MAX_SCALE), canvas.Scale.ToString());
        canvas.ZoomAt(pivot, 0.0001f);
        Check("줌 하한", Mathf.Approximately(canvas.Scale, CommandGraphCanvas.MIN_SCALE), canvas.Scale.ToString());

        canvas.SetView(Vector2.zero, 1.0f);
        canvas.Pan(new Vector2(30, -20));
        Check("팬", canvas.Translate == new Vector2(30, -20), canvas.Translate.ToString());

        // 4. 전체 보기: 모든 노드가 캔버스 안에 들어와야 한다.
        canvas.FrameAll();
        await Task.Delay(100);
        Check("전체 보기 후 모든 노드가 화면 안", AllNodesVisible(canvas), $"scale={canvas.Scale}, translate={canvas.Translate}");

        // 5. 설정 패널 편집(바인딩 경로) → 그래프 반영 → Undo 로 복원
        int oldId = graph.Identifier;
        SerializedObject so = new SerializedObject(graph);
        so.FindProperty("identifier").intValue = oldId + 1;
        so.ApplyModifiedProperties();
        Check("SerializedObject 편집 반영", graph.Identifier == oldId + 1);
        Undo.PerformUndo();
        Check("Undo 로 복원", graph.Identifier == oldId, graph.Identifier.ToString());
        bool rebuilt = await WaitUntil(() => canvas.NodeViewCount == graph.Nodes.Count, 2.0f);
        Check("Undo 후 뷰 유지", rebuilt);

        return Finish();
    }

    public static async Task<string> RunIssues()
    {
        EnsureFolder(SMOKE_FOLDER);
        CommandGraph graph = BuildSampleGraph();
        AssetDatabase.CreateAsset(graph, SMOKE_PATH);

        CommandGraphWindow window = CommandGraphWindow.Open(graph);
        CommandGraphCanvas canvas = window.Canvas;
        await WaitUntil(() => canvas.NodeViewCount == graph.Nodes.Count, 5.0f);
        Check("임시 그래프 표시", canvas.NodeViewCount == graph.Nodes.Count && !HasAnyError(canvas));

        // Branch 조건을 지우면 Branch 노드에 오류가 표시되어야 한다(dirty count 폴링으로 감지).
        int branchId = FindNodeId(graph, CommandContextType.Branch);
        Set(graph.FindNodeOrNull(branchId).Context, "condition", null);
        UnityEditor.EditorUtility.SetDirty(graph);
        bool marked = await WaitUntil(() => canvas.FindNodeViewOrNull(branchId) != null && canvas.FindNodeViewOrNull(branchId).HasError, 3.0f);
        Check("오류 노드 표시", marked, canvas.FindNodeViewOrNull(branchId)?.tooltip ?? "");
        Check("상태 표시: 검증 오류", window.StatusText.Contains("검증 오류"), window.StatusText);

        // 연결 1개를 끊으면 연결선 수가 줄어야 한다.
        int edgeCount = graph.Edges.Count;
        graph.Disconnect(branchId, Branch.FALSE_PORT);
        UnityEditor.EditorUtility.SetDirty(graph);
        bool redrawn = await WaitUntil(() => canvas.EdgeLayer.DrawnEdgeCount == edgeCount - 1, 3.0f);
        Check("연결 해제 후 다시 그림", redrawn, $"{canvas.EdgeLayer.DrawnEdgeCount}/{edgeCount - 1}");

        // 에셋을 지우면 창은 빈 상태로 바뀌어야 한다.
        AssetDatabase.DeleteAsset(SMOKE_PATH);
        AssetDatabase.DeleteAsset(SMOKE_FOLDER);
        bool emptied = await WaitUntil(() => window.Graph == null && window.StatusText == "그래프 없음", 3.0f);
        Check("에셋 삭제 후 빈 상태", emptied, window.StatusText);

        // 샘플로 되돌려 둔다.
        CommandGraph sample = AssetDatabase.LoadAssetAtPath<CommandGraph>(SAMPLE_PATH);
        if (sample != null) CommandGraphWindow.Open(sample);

        return Finish();
    }

    // ---------- 판정 ----------

    private static int FindNodeId(CommandGraph graph, CommandContextType type)
    {
        for (int i = 0; i < graph.Nodes.Count; i++)
        {
            if (graph.Nodes[i].Context != null && graph.Nodes[i].Context.CommandContextType == type) return graph.Nodes[i].Id;
        }
        return CommandGraph.NO_NODE;
    }

    private static bool HasAnyError(CommandGraphCanvas canvas)
    {
        for (int i = 0; i < canvas.NodeViewCount; i++)
        {
            if (canvas.NodeViews[i].HasError) return true;
        }
        return false;
    }

    private static bool AllNodesVisible(CommandGraphCanvas canvas)
    {
        Rect view = canvas.contentRect;
        for (int i = 0; i < canvas.NodeViewCount; i++)
        {
            Rect node = canvas.NodeViews[i].layout;
            Vector2 min = node.min * canvas.Scale + canvas.Translate;
            Vector2 max = node.max * canvas.Scale + canvas.Translate;
            if (min.x < view.xMin - 0.5f || min.y < view.yMin - 0.5f || max.x > view.xMax + 0.5f || max.y > view.yMax + 0.5f) return false;
        }
        return true;
    }
}
