using System;
using System.Collections.Generic;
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

        this.AddManipulator(new PanZoomManipulator(this));
        RegisterCallback<GeometryChangedEvent>(OnCanvasGeometryChanged);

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
        edgeLayer.MarkDirtyRepaint();
    }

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
