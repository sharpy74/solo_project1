using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// CommandGraph 편집 창. 에셋 더블클릭(<see cref="OnOpenAssetAttribute"/>) 또는 인스펙터의 "그래프 열기"로 연다.
/// 툴바(저장 / 검증 / Export / 전체 보기 / export 상태) + 좌측 캔버스 + 우측 노드 인스펙터·설정·검증 결과 패널.
/// 편집 조작은 캔버스 조작기와 우클릭 메뉴가 <see cref="CommandGraphEditModel"/> 을 통해 처리하고(Undo 기록), 선택 노드는 우측 노드 인스펙터에서 편집한다.
/// 데이터 변경(바인딩 편집, Undo/Redo, 외부 수정)은 dirty count 로 감지해 뷰를 전체 재구성한다.
/// </summary>
public sealed class CommandGraphWindow : EditorWindow
{
    public const string USS_FILE_NAME = "CommandGraph.uss";

    private const long POLL_INTERVAL_MS = 250;
    private const long DEBUG_POLL_INTERVAL_MS = 100;
    private const float SIDE_PANEL_WIDTH = 320.0f;
    private static readonly Vector2 MIN_WINDOW_SIZE = new Vector2(640.0f, 360.0f);
    private static readonly Vector2 DEFAULT_WINDOW_SIZE = new Vector2(1280.0f, 720.0f);

    /// <summary>열려 있는 그래프. 아직 열지 않았거나 에셋이 삭제되면 null(의도된 상태).</summary>
    [SerializeField] private CommandGraph graph;

    // 도메인 리로드 후에도 보던 위치를 유지하기 위해 직렬화한다.
    [SerializeField] private Vector2 viewTranslate;
    [SerializeField] private float viewScale = 1.0f;
    [SerializeField] private bool hasViewState;

    private CommandGraphCanvas canvas;
    private CommandGraphSettingsPanel settingsPanel;
    private CommandGraphIssueList issueList;
    private CommandNodeInspector nodeInspector;
    private Label statusLabel;
    private Label debugLabel;
    private Label emptyLabel;
    private VisualElement body;

    private CommandGraph boundGraph;
    private CommandGraphEditModel editModel;
    private readonly CommandGraphSelection selection = new CommandGraphSelection();
    private readonly CommandGraphDebugHighlighter debugHighlighter = new CommandGraphDebugHighlighter();
    private int cachedDirtyCount = -1;

    // 에디터 밖에서 파일이 바뀌면 dirty 횟수는 그대로라 파일 해시로 확인한다.
    private Hash128 cachedGraphFileHash;
    private Hash128 cachedDataFileHash;
    private string boundGraphGuid;

    /// <summary>마지막 Refresh 에서 계산한 그래프 해시. 검증 오류면 null. 디버그 표시가 데이터와 비교한다.</summary>
    private string currentHash;

    public CommandGraph Graph => graph;
    public CommandGraphCanvas Canvas => canvas;
    public CommandGraphEditModel EditModel => editModel;
    public CommandGraphSelection Selection => selection;
    public CommandNodeInspector NodeInspector => nodeInspector;
    public string StatusText => statusLabel != null ? statusLabel.text : string.Empty;
    public CommandGraphDebugHighlighter DebugHighlighter => debugHighlighter;
    public string DebugText => debugLabel != null ? debugLabel.text : string.Empty;

    [OnOpenAsset]
    private static bool OnOpenAsset(EntityId entityId, int line)
    {
        CommandGraph target = UnityEditor.EditorUtility.EntityIdToObject(entityId) as CommandGraph;
        if (target == null)
        {
            return false;
        }

        Open(target);
        return true;
    }

    /// <summary>그래프 창을 열고 그래프를 표시한다. 창은 하나를 재사용한다.</summary>
    public static CommandGraphWindow Open(CommandGraph target)
    {
        Debug.Assert(target != null);

        bool isNew = !HasOpenInstances<CommandGraphWindow>();
        CommandGraphWindow window = GetWindow<CommandGraphWindow>();
        window.minSize = MIN_WINDOW_SIZE;

        // 새로 만든 창은 기본 크기가 작아 우측 패널이 캔버스를 가리므로 초기 크기를 지정한다.
        if (isNew)
        {
            Rect position = window.position;
            window.position = new Rect(position.x, position.y, DEFAULT_WINDOW_SIZE.x, DEFAULT_WINDOW_SIZE.y);
        }

        window.SetGraph(target);
        window.Show();
        window.Focus();
        return window;
    }

    public void SetGraph(CommandGraph target)
    {
        Debug.Assert(target != null);

        if (graph != target)
        {
            graph = target;
            hasViewState = false;
        }

        // CreateGUI 전이면 CreateGUI 에서 바인딩한다.
        if (canvas != null)
        {
            BindGraph();
        }
    }

    private void OnEnable()
    {
        Undo.undoRedoPerformed += OnUndoRedo;
        selection.Changed += OnSelectionChanged;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        selection.Changed -= OnSelectionChanged;
        if (settingsPanel != null)
        {
            settingsPanel.UnbindGraph();
        }
        if (nodeInspector != null)
        {
            nodeInspector.Release();
        }
    }

    private void CreateGUI()
    {
        VisualElement root = rootVisualElement;
        root.AddToClassList("command-graph-window");

        StyleSheet styleSheet = LoadStyleSheet();
        Debug.Assert(styleSheet != null, $"{USS_FILE_NAME} 을 찾을 수 없습니다.");
        root.styleSheets.Add(styleSheet);

        root.Add(CreateToolbar());

        body = new TwoPaneSplitView(1, SIDE_PANEL_WIDTH, TwoPaneSplitViewOrientation.Horizontal);
        body.AddToClassList("command-graph-window__body");
        root.Add(body);

        canvas = new CommandGraphCanvas { HostWindow = this };
        canvas.ViewChanged += OnViewChanged;
        body.Add(canvas);

        ScrollView side = new ScrollView(ScrollViewMode.Vertical);
        side.AddToClassList("command-graph-window__side");
        body.Add(side);

        nodeInspector = new CommandNodeInspector();
        side.Add(nodeInspector);

        settingsPanel = new CommandGraphSettingsPanel();
        side.Add(settingsPanel);

        issueList = new CommandGraphIssueList();
        issueList.NodeClicked += OnIssueNodeClicked;
        side.Add(issueList);

        emptyLabel = new Label("그래프가 없습니다. CommandGraph 에셋을 더블클릭해 여세요.");
        emptyLabel.AddToClassList("command-graph-window__empty");
        root.Add(emptyLabel);

        root.schedule.Execute(Poll).Every(POLL_INTERVAL_MS);
        root.schedule.Execute(PollDebug).Every(DEBUG_POLL_INTERVAL_MS);

        BindGraph();
    }

    private Toolbar CreateToolbar()
    {
        Toolbar toolbar = new Toolbar();

        toolbar.Add(new ToolbarButton(OnSaveClicked) { text = "저장", tooltip = "그래프를 저장한다. 자동 export 가 켜져 있으면 함께 export 된다." });
        toolbar.Add(new ToolbarButton(OnValidateClicked) { text = "검증", tooltip = "검증 결과를 다시 계산하고 콘솔에도 출력한다." });
        toolbar.Add(new ToolbarButton(OnExportClicked) { text = "Export", tooltip = "검증 후 데이터 에셋을 갱신한다." });
        toolbar.Add(new ToolbarButton(OnFrameAllClicked) { text = "전체 보기", tooltip = "모든 노드가 보이도록 맞춘다." });

        toolbar.Add(new ToolbarSpacer { flex = true });

        debugLabel = new Label();
        debugLabel.AddToClassList("command-graph-window__debug");
        debugLabel.style.display = DisplayStyle.None;
        toolbar.Add(debugLabel);

        statusLabel = new Label();
        statusLabel.AddToClassList("command-graph-window__status");
        toolbar.Add(statusLabel);

        return toolbar;
    }

    private void BindGraph()
    {
        bool hasGraph = graph != null;
        body.style.display = hasGraph ? DisplayStyle.Flex : DisplayStyle.None;
        emptyLabel.style.display = hasGraph ? DisplayStyle.None : DisplayStyle.Flex;

        if (!ReferenceEquals(boundGraph, graph))
        {
            selection.Clear();
        }

        if (editModel != null)
        {
            editModel.Changed -= OnModelChanged;
            editModel = null;
        }

        if (!hasGraph)
        {
            boundGraph = null;
            boundGraphGuid = null;
            currentHash = null;
            settingsPanel.UnbindGraph();
            nodeInspector.Release();
            issueList.SetResult(null);
            SetStatus("그래프 없음", null);
            titleContent = new GUIContent("Command Graph");
            return;
        }

        boundGraph = graph;
        boundGraphGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(graph));
        titleContent = new GUIContent(graph.name);
        settingsPanel.BindGraph(graph);

        editModel = new CommandGraphEditModel(graph);
        editModel.Changed += OnModelChanged;
        canvas.SetEditContext(editModel, selection);

        if (hasViewState)
        {
            canvas.SetView(viewTranslate, viewScale);
        }

        Refresh(false);

        if (!hasViewState)
        {
            canvas.FrameAll();
        }
    }

    /// <summary>
    /// 데이터로부터 캔버스와 검증·export 상태를 다시 만든다.
    /// allowPrune 이 true 면 범위 밖 포트의 연결을 먼저 정리한다(9.5-3). Undo/Redo 로 인한 갱신에서는 정리하지 않는다.
    /// Undo 직후 정리하면 다시 기록되어 Undo 로 되돌아갈 수 없게 되기 때문이다.
    /// </summary>
    private void Refresh(bool allowPrune)
    {
        Debug.Assert(graph != null);

        // 정리하면 편집 모델의 Changed 로 Refresh 가 다시 불리므로 여기서는 끝낸다.
        if (allowPrune && editModel.HasDanglingEdges() && editModel.PruneDanglingEdges())
        {
            return;
        }

        // 아래에서 예외가 나도 Poll 이 같은 갱신을 반복하지 않도록 먼저 기록한다.
        cachedDirtyCount = UnityEditor.EditorUtility.GetDirtyCount(graph);
        cachedGraphFileHash = GetFileHash(graph);
        cachedDataFileHash = GetFileHash(graph.ExportTarget);

        selection.RemoveMissing(graph);
        canvas.Rebuild(graph);
        nodeInspector.SetTarget(graph, selection);

        bool hashed = CommandGraphExporter.TryComputeHash(graph, out string hash, out CommandGraphValidationResult result);
        canvas.ApplyIssues(result);
        issueList.SetResult(result);
        currentHash = hashed ? hash : null;
        UpdateStatus(hashed, hash, result);
        PollDebug();
    }

    private void UpdateStatus(bool hashed, string hash, CommandGraphValidationResult result)
    {
        string suffix = graph.ExcludeFromBuildCheck ? " · 빌드 검사 제외" : string.Empty;

        if (!hashed)
        {
            SetStatus($"검증 오류 {result.Count(CommandGraphIssueSeverity.Error)}건 — export 불가" + suffix, "command-graph-window__status--error");
        }
        else if (graph.ExportTarget == null)
        {
            SetStatus("export 필요 (데이터 없음)" + suffix, "command-graph-window__status--warning");
        }
        else if (graph.ExportTarget.SourceHash != hash)
        {
            SetStatus("export 필요 (그래프가 데이터보다 최신)" + suffix, "command-graph-window__status--warning");
        }
        else
        {
            SetStatus($"최신 (exportVersion {graph.ExportTarget.ExportVersion})" + suffix, "command-graph-window__status--ok");
        }
    }

    private void SetStatus(string text, string stateClass)
    {
        statusLabel.text = text;
        statusLabel.RemoveFromClassList("command-graph-window__status--error");
        statusLabel.RemoveFromClassList("command-graph-window__status--warning");
        statusLabel.RemoveFromClassList("command-graph-window__status--ok");
        if (stateClass != null)
        {
            statusLabel.AddToClassList(stateClass);
        }
    }

    /// <summary>에셋 삭제와 편집, 에디터 밖에서 바뀐 그래프·데이터 파일을 주기적으로 확인한다.</summary>
    private void Poll()
    {
        // 에셋이 삭제되면 Unity 의 null 비교가 true 가 된다. 파괴된 참조도 null 과 같게 비교되므로
        // "바인딩되어 있었는가" 는 ReferenceEquals 로 판단한다.
        if (graph == null)
        {
            if (!ReferenceEquals(boundGraph, null))
            {
                graph = null;
                BindGraph();
            }
            return;
        }

        if (!ReferenceEquals(graph, boundGraph))
        {
            BindGraph();
            return;
        }

        if (UnityEditor.EditorUtility.GetDirtyCount(graph) != cachedDirtyCount)
        {
            Refresh(true);
        }
        else if (GetFileHash(graph) != cachedGraphFileHash || GetFileHash(graph.ExportTarget) != cachedDataFileHash)
        {
            // 끌던 노드가 바뀐 파일에는 없을 수 있다. 파일 내용을 그대로 보여 주기만 하고 연결 정리로 고치지 않는다.
            canvas.CancelDrag();
            Refresh(false);
        }
    }

    /// <summary>에셋 파일의 해시. 데이터가 없으면(null) 빈 해시다.</summary>
    private static Hash128 GetFileHash(Object asset)
    {
        return AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(asset));
    }

    private void OnUndoRedo()
    {
        if (graph != null && canvas != null)
        {
            canvas.CancelDrag();
            Refresh(false);
        }
    }

    private void OnModelChanged()
    {
        // 끌어 놓아서 생긴 변경이면 조작기가 이미 끌기를 끝낸 뒤라 취소되지 않는다.
        canvas.CancelDrag();
        Refresh(true);
    }

    /// <summary>
    /// Play Mode 디버그 표시를 갱신한다(100ms 주기 + Refresh 직후). Play Mode 가 아니면 표시를 지우고 라벨을 숨긴다.
    /// </summary>
    private void PollDebug()
    {
        if (canvas == null || debugLabel == null)
        {
            return;
        }

        if (graph == null || !ReferenceEquals(graph, boundGraph))
        {
            canvas.ApplyRunningCounts(null);
            debugLabel.style.display = DisplayStyle.None;
            return;
        }

        CommandGraphDebugState state = debugHighlighter.Update(graph, boundGraphGuid, currentHash);
        canvas.ApplyRunningCounts(debugHighlighter.Counts);

        debugLabel.style.display = state == CommandGraphDebugState.NotPlaying ? DisplayStyle.None : DisplayStyle.Flex;
        debugLabel.EnableInClassList("command-graph-window__debug--outdated", state == CommandGraphDebugState.Outdated);
        switch (state)
        {
            case CommandGraphDebugState.Idle:
                debugLabel.text = "디버그: 실행 중 아님";
                break;
            case CommandGraphDebugState.Running:
                debugLabel.text = $"디버그: 실행 중 {debugHighlighter.RunnerCount}개 · 흐름 {debugHighlighter.FlowCount}개";
                break;
            case CommandGraphDebugState.Outdated:
                debugLabel.text = $"디버그: 실행 중 {debugHighlighter.RunnerCount}개 — 데이터가 그래프와 달라 위치 표시 불가(export 필요)";
                break;
        }
    }

    private void OnSelectionChanged()
    {
        if (graph != null && nodeInspector != null)
        {
            nodeInspector.SetTarget(graph, selection);
        }
    }

    private void OnViewChanged(Vector2 translate, float scale)
    {
        viewTranslate = translate;
        viewScale = scale;
        hasViewState = graph != null;
    }

    private void OnIssueNodeClicked(int nodeId)
    {
        if (graph != null && graph.FindNodeIndex(nodeId) >= 0)
        {
            selection.Set(nodeId);
        }
        canvas.FrameNode(nodeId);
    }

    private void OnSaveClicked()
    {
        if (graph == null)
        {
            return;
        }

        AssetDatabase.SaveAssetIfDirty(graph);
        Refresh(false);
    }

    private void OnValidateClicked()
    {
        if (graph == null)
        {
            return;
        }

        Refresh(false);
        CommandGraphValidationResult result = CommandGraphValidator.Validate(graph);
        string report = result.issues.Count == 0 ? "문제 없음" : result.ToReport();
        Debug.Log($"[CommandGraph] {graph.name} 검증 결과\n{report}", graph);
    }

    private void OnExportClicked()
    {
        if (graph == null)
        {
            return;
        }

        CommandGraphExportStatus status = CommandGraphExporter.Export(graph, true, out CommandGraphValidationResult result);
        if (status == CommandGraphExportStatus.Failed)
        {
            Debug.LogError($"[CommandGraph] {graph.name} export 실패\n{result.ToReport()}", graph);
        }
        else if (status != CommandGraphExportStatus.Blocked)
        {
            Debug.Log($"[CommandGraph] {graph.name} export: {status}", graph);
        }
        Refresh(false);
    }

    private void OnFrameAllClicked()
    {
        if (canvas != null)
        {
            canvas.FrameAll();
        }
    }

    /// <summary>이 스크립트와 같은 폴더의 USS 를 읽는다. 폴더를 옮겨도 경로를 고칠 필요가 없다.</summary>
    private StyleSheet LoadStyleSheet()
    {
        string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
        string directory = Path.GetDirectoryName(scriptPath).Replace('\\', '/');
        return AssetDatabase.LoadAssetAtPath<StyleSheet>(directory + "/" + USS_FILE_NAME);
    }
}
