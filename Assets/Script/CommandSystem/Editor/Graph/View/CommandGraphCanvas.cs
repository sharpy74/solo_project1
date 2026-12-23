using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 그래프 캔버스 루트. 레이어 순서는 격자 → 연결선 → content(노드) 이다.
/// 줌·팬은 content 의 style.translate / style.scale 로 적용한다(VisualElement.transform 은 6000.3 에서 Obsolete).
/// 격자와 연결선 레이어는 변환 밖에서 캔버스 크기 그대로 두고 현재 변환 값으로 그린다.
/// 뷰는 상태를 보유하지 않으며, 데이터가 바뀌면 <see cref="Rebuild"/> 로 전체를 다시 만든다.
/// </summary>
public sealed class CommandGraphCanvas : VisualElement
{
    public const string USS_CLASS = "command-canvas";
    public const string USS_CONTENT = USS_CLASS + "__content";

    public const float MIN_SCALE = 0.2f;
    public const float MAX_SCALE = 2.0f;
    private const float FRAME_PADDING = 40.0f;

    private readonly GridBackground grid;
    private readonly CommandEdgeLayer edgeLayer;
    private readonly VisualElement content;
    private readonly NodeDragManipulator nodeDrag;
    private readonly EdgeConnectManipulator edgeConnect;
    private readonly RectSelectManipulator rectSelect;
    private readonly Dictionary<int, CommandNodeView> nodeViews = new Dictionary<int, CommandNodeView>(32);
    private readonly List<CommandNodeView> nodeViewList = new List<CommandNodeView>(32);

    private Vector2 translate;
    private float scale = 1.0f;
    private bool pendingFrameAll;

    /// <summary>줌·팬이 바뀔 때 (translate, scale). 창이 도메인 리로드 후 복원용으로 저장한다.</summary>
    public event Action<Vector2, float> ViewChanged;

    /// <summary>표시 중인 그래프. Rebuild 전에는 null(의도된 상태).</summary>
    public CommandGraph Graph { get; private set; }
    public Vector2 Translate => translate;
    public float Scale => scale;
    public int NodeViewCount => nodeViewList.Count;
    public IReadOnlyList<CommandNodeView> NodeViews => nodeViewList;
    public CommandEdgeLayer EdgeLayer => edgeLayer;

    /// <summary>편집 모델. 그래프를 연결하기 전에는 null(의도된 상태)이며, 그동안 편집 조작은 무시된다.</summary>
    public CommandGraphEditModel EditModel { get; private set; }
    public CommandGraphSelection Selection { get; private set; }

    /// <summary>노드 생성 메뉴를 띄울 창. 메뉴 위치를 화면 좌표로 바꾸는 데 쓴다.</summary>
    public EditorWindow HostWindow { get; set; }

    private Vector2 lastPointerPanel;

    public CommandGraphCanvas()
    {
        AddToClassList(USS_CLASS);
        focusable = true;

        grid = new GridBackground();
        Add(grid);

        edgeLayer = new CommandEdgeLayer(this);
        Add(edgeLayer);

        content = new VisualElement { pickingMode = PickingMode.Ignore };
        content.AddToClassList(USS_CONTENT);
        content.style.transformOrigin = new TransformOrigin(0.0f, 0.0f, 0.0f);
        Add(content);

        // 각 조작기는 시작 조건(버튼·수정키·대상 요소)이 서로 겹치지 않는다.
        // 팬: 중클릭 / Alt+좌클릭, 연결: 포트 위 좌클릭, 노드 이동: 노드 본체 좌클릭, 사각 선택: 빈 곳 좌클릭.
        this.AddManipulator(new PanZoomManipulator(this));
        edgeConnect = new EdgeConnectManipulator(this);
        nodeDrag = new NodeDragManipulator(this);
        rectSelect = new RectSelectManipulator(this);
        this.AddManipulator(edgeConnect);
        this.AddManipulator(nodeDrag);
        this.AddManipulator(rectSelect);
        this.AddManipulator(new ContextualMenuManipulator(BuildContextMenu));

        RegisterCallback<GeometryChangedEvent>(OnCanvasGeometryChanged);
        RegisterCallback<PointerMoveEvent>(OnPointerMoveTrack, TrickleDown.TrickleDown);
        RegisterCallback<KeyDownEvent>(OnKeyDown);
        RegisterCallback<ValidateCommandEvent>(OnValidateCommand);
        RegisterCallback<ExecuteCommandEvent>(OnExecuteCommand);

        ApplyView();
    }

    /// <summary>그래프 데이터로부터 노드 뷰를 전부 다시 만든다. 줌·팬은 유지한다.</summary>
    public void Rebuild(CommandGraph graph)
    {
        Debug.Assert(graph != null);
        Graph = graph;

        content.Clear();
        nodeViews.Clear();
        nodeViewList.Clear();

        IReadOnlyList<CommandGraphNode> nodes = graph.Nodes;
        int nodeCount = nodes.Count;
        for (int i = 0; i < nodeCount; i++)
        {
            CommandGraphNode node = nodes[i];
            CommandNodeView view = new CommandNodeView(node, node.Id == graph.EntryNodeId);
            view.RegisterCallback<GeometryChangedEvent>(OnNodeGeometryChanged);

            // ID 중복은 검증기가 오류로 보고한다. 뷰는 첫 노드만 조회 대상으로 둔다.
            nodeViews.TryAdd(node.Id, view);
            nodeViewList.Add(view);
            content.Add(view);
        }

        UpdatePortConnections(graph);
        ApplySelection();
        edgeLayer.MarkDirtyRepaint();
    }

    /// <summary>편집 모델과 선택을 연결한다. 그래프가 바뀔 때마다 창이 호출한다.</summary>
    public void SetEditContext(CommandGraphEditModel model, CommandGraphSelection selection)
    {
        Debug.Assert(model != null && selection != null);

        if (Selection != null)
        {
            Selection.Changed -= ApplySelection;
        }

        EditModel = model;
        Selection = selection;
        Selection.Changed += ApplySelection;
        ApplySelection();
    }

    /// <summary>
    /// 진행 중인 끌기(노드 이동, 연결, 사각 선택)를 취소한다.
    /// 끄는 도중 그래프가 바뀌면 조작기가 기억한 노드가 없어졌을 수 있으므로, 편집과 Undo/Redo 때 창이 호출한다.
    /// 캡처만 놓으면 PointerCaptureOutEvent 가 다음 포인터 이벤트 뒤에 올 수 있어, 조작기를 직접 취소한다.
    /// </summary>
    /// <returns>끌던 중이었으면 true.</returns>
    public bool CancelDrag()
    {
        // 셋 중 하나만 진행 중일 수 있다.
        return nodeDrag.Cancel() || edgeConnect.Cancel() || rectSelect.Cancel();
    }

    /// <summary>선택 상태를 노드 뷰에 반영한다.</summary>
    public void ApplySelection()
    {
        int viewCount = nodeViewList.Count;
        for (int i = 0; i < viewCount; i++)
        {
            CommandNodeView view = nodeViewList[i];
            view.SetSelected(Selection != null && Selection.Contains(view.NodeId));
        }

        // 선택 노드에 붙은 연결을 강조색으로 다시 그린다.
        edgeLayer.MarkDirtyRepaint();
    }

    /// <summary>
    /// Play Mode 디버그: 노드 ID 별 머문 흐름 수를 표시한다. counts 에 없는 노드는 표시를 지운다.
    /// counts 가 null 이면 모든 표시를 지운다(Play Mode 아님, 데이터 불일치 등).
    /// </summary>
    public void ApplyRunningCounts(Dictionary<int, int> counts)
    {
        int viewCount = nodeViewList.Count;
        for (int i = 0; i < viewCount; i++)
        {
            CommandNodeView view = nodeViewList[i];
            int count = 0;
            if (counts != null)
            {
                counts.TryGetValue(view.NodeId, out count);
            }
            view.SetRunningFlowCount(count);
        }
    }

    /// <summary>노드 뷰의 캔버스 좌표 사각형.</summary>
    public Rect GetNodeCanvasRect(CommandNodeView view)
    {
        Rect rect = view.layout;
        return new Rect(rect.position * scale + translate, rect.size * scale);
    }

    /// <summary>요소 자신 또는 부모 중 노드 뷰를 찾는다. 없으면 null.</summary>
    public static CommandNodeView FindNodeViewOf(VisualElement element)
    {
        for (VisualElement current = element; current != null; current = current.parent)
        {
            if (current is CommandNodeView node)
            {
                return node;
            }
        }
        return null;
    }

    /// <summary>요소 자신 또는 부모 중 포트 뷰를 찾는다. 없으면 null.</summary>
    public static CommandPortView FindPortViewOf(VisualElement element)
    {
        for (VisualElement current = element; current != null; current = current.parent)
        {
            if (current is CommandPortView port)
            {
                return port;
            }
            if (current is CommandNodeView)
            {
                return null;
            }
        }
        return null;
    }

    #region 편집 명령

    /// <summary>패널 좌표 위치에 노드 생성 메뉴를 연다.</summary>
    public void OpenCreateMenu(Vector2 panelPosition, Action<Type> onSelected)
    {
        Debug.Assert(HostWindow != null, "HostWindow 가 지정되지 않았습니다.");
        CommandNodeCreateDropdown.Show(HostWindow, panelPosition, onSelected);
    }

    /// <summary>패널 좌표 위치에 노드를 만드는 생성 메뉴를 연다. 만든 노드를 선택한다.</summary>
    public void OpenCreateMenuAt(Vector2 panelPosition)
    {
        if (EditModel == null)
        {
            return;
        }

        Vector2 graphPosition = CanvasToGraph(this.WorldToLocal(panelPosition));
        OpenCreateMenu(panelPosition, type =>
        {
            int id = EditModel.AddNode(type, graphPosition);
            Selection.Set(id);
        });
    }

    public void DeleteSelection()
    {
        if (EditModel == null || Selection.Count == 0)
        {
            return;
        }

        // Start 는 지울 수 없으므로(RemoveNodes 가 건너뜀) 선택에 있었다면 선택을 유지한다.
        List<int> ids = new List<int>(Selection.Ids);
        bool keepStart = Selection.Contains(CommandGraph.START_NODE_ID);
        Selection.Clear();
        EditModel.RemoveNodes(ids);
        if (keepStart)
        {
            Selection.Set(CommandGraph.START_NODE_ID);
        }
    }

    /// <summary>복제(Ctrl+D)와 붙여넣기 위치를 정할 수 없을 때의 간격(그래프 좌표).</summary>
    private static readonly Vector2 DUPLICATE_OFFSET = new Vector2(30.0f, 30.0f);

    private readonly List<CommandGraphClipboardPayload.Entry> pasteEntries = new List<CommandGraphClipboardPayload.Entry>(8);
    private readonly List<CommandGraphEdge> pasteEdges = new List<CommandGraphEdge>(8);

    public bool CopySelection()
    {
        return EditModel != null && Selection.Count > 0 && CommandGraphClipboard.Copy(EditModel.Graph, Selection.Ids);
    }

    public void CutSelection()
    {
        if (CopySelection())
        {
            DeleteSelection();
        }
    }

    /// <summary>시스템 클립보드의 노드를 패널 좌표 위치(복사 범위의 왼쪽 위 기준)에 붙여넣고 선택한다.</summary>
    public void PasteAt(Vector2 panelPosition)
    {
        if (EditModel == null || !CommandGraphClipboard.TryDeserialize(EditorGUIUtility.systemCopyBuffer, pasteEntries, pasteEdges))
        {
            return;
        }

        Vector2 target = CanvasToGraph(this.WorldToLocal(panelPosition));
        Paste(target - GetEntriesMin(pasteEntries));
    }

    /// <summary>선택 노드를 클립보드를 거치지 않고 옆에 복제한다.</summary>
    public void DuplicateSelection()
    {
        if (EditModel == null || Selection.Count == 0)
        {
            return;
        }

        string text = CommandGraphClipboard.Serialize(EditModel.Graph, Selection.Ids);
        if (CommandGraphClipboard.TryDeserialize(text, pasteEntries, pasteEdges))
        {
            Paste(DUPLICATE_OFFSET);
        }
    }

    private void Paste(Vector2 offset)
    {
        List<int> ids = EditModel.PasteNodes(pasteEntries, pasteEdges, offset);
        pasteEntries.Clear();
        pasteEdges.Clear();
        Selection.SetRange(ids);
    }

    private static Vector2 GetEntriesMin(List<CommandGraphClipboardPayload.Entry> entries)
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        int loopCount = entries.Count;
        for (int i = 0; i < loopCount; i++)
        {
            min = Vector2.Min(min, entries[i].position);
        }
        return loopCount > 0 ? min : Vector2.zero;
    }

    /// <summary>붙여넣기 기준 위치: 포인터가 캔버스 안이면 포인터, 아니면 캔버스 가운데(패널 좌표).</summary>
    private Vector2 GetPastePanelPosition()
    {
        return worldBound.Contains(lastPointerPanel) ? lastPointerPanel : worldBound.center;
    }

    public void SelectAll()
    {
        if (Selection == null)
        {
            return;
        }

        List<int> ids = new List<int>(nodeViewList.Count);
        int viewCount = nodeViewList.Count;
        for (int i = 0; i < viewCount; i++)
        {
            ids.Add(nodeViewList[i].NodeId);
        }
        Selection.SetRange(ids);
    }

    /// <summary>선택한 노드가 있으면 그 노드들을, 없으면 전체를 화면에 맞춘다.</summary>
    public void FrameSelection()
    {
        if (Selection == null || Selection.Count == 0 || !IsLayoutReady())
        {
            FrameAll();
            return;
        }

        bool hasBounds = false;
        Rect bounds = default;
        IReadOnlyList<int> ids = Selection.Ids;
        for (int i = 0; i < ids.Count; i++)
        {
            CommandNodeView view = FindNodeViewOrNull(ids[i]);
            if (view == null)
            {
                continue;
            }

            Rect rect = view.layout;
            bounds = hasBounds
                ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, rect.xMin), Mathf.Min(bounds.yMin, rect.yMin), Mathf.Max(bounds.xMax, rect.xMax), Mathf.Max(bounds.yMax, rect.yMax))
                : rect;
            hasBounds = true;
        }

        if (hasBounds)
        {
            FrameRect(bounds, 1.0f);
        }
        else
        {
            FrameAll();
        }
    }

    private void BuildContextMenu(ContextualMenuPopulateEvent evt)
    {
        if (EditModel == null)
        {
            return;
        }

        Vector2 panelPosition = evt.mousePosition;
        VisualElement element = evt.target as VisualElement;
        CommandPortView port = FindPortViewOf(element);
        CommandNodeView node = FindNodeViewOf(element);

        if (port != null)
        {
            int nodeId = port.Node.NodeId;
            if (port.Direction == CommandPortDirection.Output)
            {
                int portIndex = port.PortIndex;
                evt.menu.AppendAction("연결 해제", _ => EditModel.Disconnect(nodeId, portIndex),
                    HasEdgeFrom(nodeId, portIndex) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            }
            else
            {
                evt.menu.AppendAction("들어오는 연결 모두 해제", _ => EditModel.DisconnectInput(nodeId),
                    HasEdgeTo(nodeId) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            }
            evt.StopPropagation();
            return;
        }

        if (node != null)
        {
            // 선택되지 않은 노드를 우클릭하면 그 노드만 선택한다.
            if (!Selection.Contains(node.NodeId))
            {
                Selection.Set(node.NodeId);
            }

            int nodeId = node.NodeId;
            bool isEntry = EditModel.Graph.EntryNodeId == nodeId;
            evt.menu.AppendAction("진입 노드로 지정", _ => EditModel.SetEntryNode(nodeId),
                isEntry ? DropdownMenuAction.Status.Checked | DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal);
            evt.menu.AppendAction("들어오는 연결 모두 해제", _ => EditModel.DisconnectInput(nodeId),
                HasEdgeTo(nodeId) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            // Start 는 복사·삭제 대상이 아니므로 개수에서 빼고, Start 만 선택했으면 비활성으로 둔다.
            int editableCount = Selection.Count - (Selection.Contains(CommandGraph.START_NODE_ID) ? 1 : 0);
            DropdownMenuAction.Status editableStatus = editableCount > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("복사", _ => CopySelection(), editableStatus);
            evt.menu.AppendAction("잘라내기", _ => CutSelection(), editableStatus);
            evt.menu.AppendAction("복제", _ => DuplicateSelection(), editableStatus);
            evt.menu.AppendSeparator();
            evt.menu.AppendAction(editableCount > 1 ? $"선택한 노드 {editableCount}개 삭제" : "삭제", _ => DeleteSelection(), editableStatus);
            evt.menu.AppendAction("선택한 노드 보기", _ => FrameSelection());
            evt.StopPropagation();
            return;
        }

        evt.menu.AppendAction("노드 추가", _ => OpenCreateMenuAt(panelPosition));
        evt.menu.AppendAction("붙여넣기", _ => PasteAt(panelPosition),
            CommandGraphClipboard.CanPaste() ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        evt.menu.AppendAction("전체 보기", _ => FrameAll());
        evt.menu.AppendAction("모두 선택", _ => SelectAll());
        evt.StopPropagation();
    }

    private bool HasEdgeFrom(int nodeId, int port)
    {
        IReadOnlyList<CommandGraphEdge> edges = EditModel.Graph.Edges;
        for (int i = 0; i < edges.Count; i++)
        {
            if (edges[i].FromNodeId == nodeId && edges[i].FromPort == port)
            {
                return true;
            }
        }
        return false;
    }

    private bool HasEdgeTo(int nodeId)
    {
        IReadOnlyList<CommandGraphEdge> edges = EditModel.Graph.Edges;
        for (int i = 0; i < edges.Count; i++)
        {
            if (edges[i].ToNodeId == nodeId)
            {
                return true;
            }
        }
        return false;
    }

    private void OnPointerMoveTrack(PointerMoveEvent evt)
    {
        lastPointerPanel = evt.position;
    }

    private void OnKeyDown(KeyDownEvent evt)
    {
        if (EditModel == null)
        {
            return;
        }

        // Space: 마지막 포인터 위치에 노드 생성 메뉴. 삭제·전체 선택·프레임은 명령 이벤트로 처리한다.
        if (evt.keyCode == KeyCode.Space && !evt.actionKey && !evt.altKey)
        {
            OpenCreateMenuAt(worldBound.Contains(lastPointerPanel) ? lastPointerPanel : worldBound.center);
            evt.StopPropagation();
        }
        else if (evt.keyCode == KeyCode.Escape)
        {
            // 끌던 중이면 끌기만 취소하고 선택은 남긴다.
            if (!CancelDrag())
            {
                Selection.Clear();
            }
            evt.StopPropagation();
        }
    }

    /// <summary>
    /// 에디터 공용 명령(Delete, SoftDelete, FrameSelected, SelectAll, Copy, Cut, Paste, Duplicate)을 이 창에서 처리한다.
    /// 처리하지 않으면 Delete 키가 프로젝트 창의 선택 에셋 삭제 같은 전역 명령으로 넘어갈 수 있다.
    /// 복사 계열은 선택이 있을 때만, 붙여넣기는 클립보드에 그래프 노드가 있을 때만 받는다.
    /// </summary>
    private void OnValidateCommand(ValidateCommandEvent evt)
    {
        if (EditModel == null || !IsHandledCommand(evt.commandName))
        {
            return;
        }

        bool canExecute;
        switch (evt.commandName)
        {
            case COMMAND_COPY:
            case COMMAND_CUT:
            case COMMAND_DUPLICATE:
                canExecute = Selection.Count > 0;
                break;
            case COMMAND_PASTE:
                canExecute = CommandGraphClipboard.CanPaste();
                break;
            default:
                canExecute = true;
                break;
        }

        if (!canExecute)
        {
            return;
        }

        evt.StopPropagation();
        evt.imguiEvent?.Use();
    }

    private void OnExecuteCommand(ExecuteCommandEvent evt)
    {
        if (EditModel == null || !IsHandledCommand(evt.commandName))
        {
            return;
        }

        switch (evt.commandName)
        {
            case COMMAND_DELETE:
            case COMMAND_SOFT_DELETE:
                DeleteSelection();
                break;
            case COMMAND_FRAME_SELECTED:
                FrameSelection();
                break;
            case COMMAND_SELECT_ALL:
                SelectAll();
                break;
            case COMMAND_COPY:
                CopySelection();
                break;
            case COMMAND_CUT:
                CutSelection();
                break;
            case COMMAND_PASTE:
                PasteAt(GetPastePanelPosition());
                break;
            case COMMAND_DUPLICATE:
                DuplicateSelection();
                break;
        }

        evt.StopPropagation();
        evt.imguiEvent?.Use();
    }

    private const string COMMAND_DELETE = "Delete";
    private const string COMMAND_SOFT_DELETE = "SoftDelete";
    private const string COMMAND_FRAME_SELECTED = "FrameSelected";
    private const string COMMAND_SELECT_ALL = "SelectAll";
    private const string COMMAND_COPY = "Copy";
    private const string COMMAND_CUT = "Cut";
    private const string COMMAND_PASTE = "Paste";
    private const string COMMAND_DUPLICATE = "Duplicate";

    private static bool IsHandledCommand(string commandName)
    {
        return commandName == COMMAND_DELETE || commandName == COMMAND_SOFT_DELETE
            || commandName == COMMAND_FRAME_SELECTED || commandName == COMMAND_SELECT_ALL
            || commandName == COMMAND_COPY || commandName == COMMAND_CUT
            || commandName == COMMAND_PASTE || commandName == COMMAND_DUPLICATE;
    }

    #endregion

    public CommandNodeView FindNodeViewOrNull(int nodeId)
    {
        return nodeViews.TryGetValue(nodeId, out CommandNodeView view) ? view : null;
    }

    /// <summary>검증 결과를 노드 오류·경고 표시에 반영한다. 노드 ID 가 없는 이슈(그래프 전체)는 이슈 목록에만 표시된다.</summary>
    public void ApplyIssues(CommandGraphValidationResult result)
    {
        Debug.Assert(result != null);

        int viewCount = nodeViewList.Count;
        for (int i = 0; i < viewCount; i++)
        {
            nodeViewList[i].ClearIssues();
        }

        List<CommandGraphIssue> issues = result.issues;
        int issueCount = issues.Count;
        for (int i = 0; i < issueCount; i++)
        {
            CommandGraphIssue issue = issues[i];
            if (issue.nodeId == CommandGraph.NO_NODE)
            {
                continue;
            }

            CommandNodeView view = FindNodeViewOrNull(issue.nodeId);
            if (view != null)
            {
                view.AddIssue(issue);
            }
        }
    }

    #region 줌·팬

    public void SetView(Vector2 newTranslate, float newScale)
    {
        translate = newTranslate;
        scale = Mathf.Clamp(newScale, MIN_SCALE, MAX_SCALE);
        ApplyView();
    }

    public void Pan(Vector2 delta)
    {
        SetView(translate + delta, scale);
    }

    /// <summary>캔버스 좌표 pivot 이 가리키는 그래프 위치가 그대로 남도록 줌한다.</summary>
    public void ZoomAt(Vector2 pivot, float factor)
    {
        float newScale = Mathf.Clamp(scale * factor, MIN_SCALE, MAX_SCALE);
        if (Mathf.Approximately(newScale, scale))
        {
            return;
        }

        // 화면 = 그래프 * scale + translate 이므로 pivot 의 그래프 좌표를 고정하고 translate 를 다시 구한다.
        Vector2 graphPoint = (pivot - translate) / scale;
        SetView(pivot - graphPoint * newScale, newScale);
    }

    public Vector2 CanvasToGraph(Vector2 canvasPoint)
    {
        return (canvasPoint - translate) / scale;
    }

    /// <summary>모든 노드가 보이도록 맞춘다. 레이아웃 전이면 레이아웃이 끝난 뒤 실행한다. 노드가 없으면 원점으로.</summary>
    public void FrameAll()
    {
        if (!IsLayoutReady())
        {
            pendingFrameAll = true;
            return;
        }

        pendingFrameAll = false;

        if (nodeViewList.Count == 0)
        {
            SetView(new Vector2(FRAME_PADDING, FRAME_PADDING), 1.0f);
            return;
        }

        Rect bounds = nodeViewList[0].layout;
        int viewCount = nodeViewList.Count;
        for (int i = 1; i < viewCount; i++)
        {
            Rect rect = nodeViewList[i].layout;
            bounds = Rect.MinMaxRect(
                Mathf.Min(bounds.xMin, rect.xMin), Mathf.Min(bounds.yMin, rect.yMin),
                Mathf.Max(bounds.xMax, rect.xMax), Mathf.Max(bounds.yMax, rect.yMax));
        }

        FrameRect(bounds, 1.0f);
    }

    /// <summary>노드를 화면 가운데로 옮긴다. 확대 중이면 배율은 유지하고, 너무 작으면 1.0 으로 맞춘다.</summary>
    public void FrameNode(int nodeId)
    {
        CommandNodeView view = FindNodeViewOrNull(nodeId);
        if (view == null || !IsLayoutReady())
        {
            return;
        }

        Rect rect = view.layout;
        Vector2 size = contentRect.size;
        float targetScale = Mathf.Max(scale, 1.0f);
        SetView(size * 0.5f - rect.center * targetScale, targetScale);
    }

    private void FrameRect(Rect bounds, float maxScale)
    {
        Vector2 size = contentRect.size;
        float fitX = (size.x - FRAME_PADDING * 2.0f) / Mathf.Max(bounds.width, 1.0f);
        float fitY = (size.y - FRAME_PADDING * 2.0f) / Mathf.Max(bounds.height, 1.0f);
        float newScale = Mathf.Clamp(Mathf.Min(fitX, fitY, maxScale), MIN_SCALE, MAX_SCALE);
        SetView(size * 0.5f - bounds.center * newScale, newScale);
    }

    private bool IsLayoutReady()
    {
        Rect rect = contentRect;
        if (float.IsNaN(rect.width) || rect.width <= 0.0f || rect.height <= 0.0f)
        {
            return false;
        }

        int viewCount = nodeViewList.Count;
        for (int i = 0; i < viewCount; i++)
        {
            Rect nodeRect = nodeViewList[i].layout;
            if (float.IsNaN(nodeRect.width) || nodeRect.width <= 0.0f)
            {
                return false;
            }
        }
        return true;
    }

    private void ApplyView()
    {
        content.style.translate = new Translate(translate.x, translate.y);
        content.style.scale = new Scale(new Vector3(scale, scale, 1.0f));
        grid.SetView(translate, scale);
        edgeLayer.MarkDirtyRepaint();
        ViewChanged?.Invoke(translate, scale);
    }

    #endregion

    private void UpdatePortConnections(CommandGraph graph)
    {
        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            CommandGraphEdge edge = edges[i];
            CommandNodeView fromNode = FindNodeViewOrNull(edge.FromNodeId);
            CommandNodeView toNode = FindNodeViewOrNull(edge.ToNodeId);
            if (fromNode == null || toNode == null)
            {
                continue;
            }

            CommandPortView fromPort = fromNode.GetOutputPortOrNull(edge.FromPort);
            if (fromPort == null)
            {
                continue;
            }

            fromPort.SetConnected(true);
            toNode.InputPort.SetConnected(true);
        }
    }

    private void OnCanvasGeometryChanged(GeometryChangedEvent evt)
    {
        if (pendingFrameAll)
        {
            FrameAll();
        }
        edgeLayer.MarkDirtyRepaint();
    }

    private void OnNodeGeometryChanged(GeometryChangedEvent evt)
    {
        if (pendingFrameAll)
        {
            FrameAll();
        }
        edgeLayer.MarkDirtyRepaint();
    }
}
