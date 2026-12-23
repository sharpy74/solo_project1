using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 모든 연결선을 요소 1개에서 베지어로 그린다(요소 수 최소화).
/// 줌·팬 변환 밖에서 캔버스 크기 그대로 두고, 포트 위치를 이 레이어 좌표로 변환해 그린다.
/// 그래서 content 가 원점 크기 0 이어도 잘림·컬링 영향을 받지 않는다.
/// 선 색은 USS 사용자 속성 --edge-color 로 지정한다.
/// </summary>
public sealed class CommandEdgeLayer : VisualElement
{
    public const string USS_CLASS = "command-edge-layer";

    private const float LINE_WIDTH = 2.5f;
    private const float MIN_TANGENT = 40.0f;

    private static readonly CustomStyleProperty<Color> EDGE_COLOR_PROPERTY = new CustomStyleProperty<Color>("--edge-color");

    private static readonly CustomStyleProperty<Color> PREVIEW_COLOR_PROPERTY = new CustomStyleProperty<Color>("--edge-preview-color");
    private static readonly CustomStyleProperty<Color> SELECTED_COLOR_PROPERTY = new CustomStyleProperty<Color>("--edge-selected-color");

    /// <summary>선택 노드에 붙은 연결의 두께 배율.</summary>
    private const float SELECTED_WIDTH_RATIO = 1.4f;

    private readonly CommandGraphCanvas canvas;

    private Color edgeColor = new Color(0.8f, 0.8f, 0.8f, 1.0f);
    private Color previewColor = new Color(0.4f, 0.7f, 1.0f, 1.0f);
    private Color selectedColor = new Color(0.35f, 0.67f, 1.0f, 1.0f);

    // 포트 드래그 중 임시 연결선(이 레이어 좌표). previewFromOutput 이 true 면 previewStart 가 출력 쪽이다.
    private bool hasPreview;
    private bool previewFromOutput;
    private Vector2 previewStart;
    private Vector2 previewEnd;

    public bool HasPreview => hasPreview;

    /// <summary>마지막으로 그린 연결 수(양 끝 포트를 찾은 연결만). 검증·스모크용.</summary>
    public int DrawnEdgeCount { get; private set; }

    /// <summary>마지막으로 강조색으로 그린(선택 노드에 붙은) 연결 수. 검증·스모크용.</summary>
    public int SelectedEdgeCount { get; private set; }

    public CommandEdgeLayer(CommandGraphCanvas canvas)
    {
        Debug.Assert(canvas != null);
        this.canvas = canvas;

        AddToClassList(USS_CLASS);
        pickingMode = PickingMode.Ignore;
        generateVisualContent += OnGenerateVisualContent;
        RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
    }

    private void OnCustomStyleResolved(CustomStyleResolvedEvent evt)
    {
        if (evt.customStyle.TryGetValue(EDGE_COLOR_PROPERTY, out Color color))
        {
            edgeColor = color;
        }
        if (evt.customStyle.TryGetValue(PREVIEW_COLOR_PROPERTY, out Color preview))
        {
            previewColor = preview;
        }
        if (evt.customStyle.TryGetValue(SELECTED_COLOR_PROPERTY, out Color selected))
        {
            selectedColor = selected;
        }
        MarkDirtyRepaint();
    }

    private void OnGenerateVisualContent(MeshGenerationContext context)
    {
        DrawnEdgeCount = 0;
        SelectedEdgeCount = 0;

        CommandGraph graph = canvas.Graph;
        if (graph == null)
        {
            return;
        }

        float scale = canvas.Scale;
        float lineWidth = Mathf.Max(1.0f, LINE_WIDTH * scale);
        Painter2D painter = context.painter2D;
        painter.lineCap = LineCap.Round;

        // 1차: 일반 연결, 2차: 선택 노드에 붙은 연결(위에 강조색으로 덧그림).
        painter.strokeColor = edgeColor;
        painter.lineWidth = lineWidth;
        painter.BeginPath();
        AppendEdges(painter, graph, scale, false);
        painter.Stroke();

        painter.strokeColor = selectedColor;
        painter.lineWidth = lineWidth * SELECTED_WIDTH_RATIO;
        painter.BeginPath();
        SelectedEdgeCount = AppendEdges(painter, graph, scale, true);
        painter.Stroke();
        DrawnEdgeCount += SelectedEdgeCount;

        painter.lineWidth = lineWidth;
        if (hasPreview)
        {
            Vector2 from = previewFromOutput ? previewStart : previewEnd;
            Vector2 to = previewFromOutput ? previewEnd : previewStart;
            float tangent = Mathf.Max(MIN_TANGENT * scale, Mathf.Abs(to.x - from.x) * 0.5f);

            painter.strokeColor = previewColor;
            painter.BeginPath();
            painter.MoveTo(from);
            painter.BezierCurveTo(from + new Vector2(tangent, 0.0f), to - new Vector2(tangent, 0.0f), to);
            painter.Stroke();
        }
    }

    /// <summary>
    /// 연결을 경로에 추가한다. selectedPass 가 true 면 선택 노드에 붙은 연결만, false 면 나머지만 추가한다. 추가한 수를 반환한다.
    /// 깨진 연결(삭제된 노드, 범위 밖 포트)은 검증기가 보고하므로 그리지 않는다.
    /// </summary>
    private int AppendEdges(Painter2D painter, CommandGraph graph, float scale, bool selectedPass)
    {
        CommandGraphSelection selection = canvas.Selection;
        int appended = 0;

        IReadOnlyList<CommandGraphEdge> edges = graph.Edges;
        int edgeCount = edges.Count;
        for (int i = 0; i < edgeCount; i++)
        {
            CommandGraphEdge edge = edges[i];
            bool isSelected = selection != null && (selection.Contains(edge.FromNodeId) || selection.Contains(edge.ToNodeId));
            if (isSelected != selectedPass)
            {
                continue;
            }

            CommandNodeView fromNode = canvas.FindNodeViewOrNull(edge.FromNodeId);
            CommandNodeView toNode = canvas.FindNodeViewOrNull(edge.ToNodeId);
            if (fromNode == null || toNode == null)
            {
                continue;
            }

            CommandPortView fromPort = fromNode.GetOutputPortOrNull(edge.FromPort);
            if (fromPort == null)
            {
                continue;
            }

            if (!TryGetConnectorCenter(fromPort, out Vector2 from) || !TryGetConnectorCenter(toNode.InputPort, out Vector2 to))
            {
                continue;
            }

            float tangent = Mathf.Max(MIN_TANGENT * scale, Mathf.Abs(to.x - from.x) * 0.5f);
            painter.MoveTo(from);
            painter.BezierCurveTo(from + new Vector2(tangent, 0.0f), to - new Vector2(tangent, 0.0f), to);
            appended++;
        }

        if (!selectedPass)
        {
            DrawnEdgeCount = appended;
        }
        return appended;
    }

    /// <summary>포트 드래그 중 임시 연결선을 그린다. 좌표는 이 레이어(= 캔버스) 좌표.</summary>
    public void SetPreview(Vector2 start, Vector2 end, bool fromOutput)
    {
        hasPreview = true;
        previewStart = start;
        previewEnd = end;
        previewFromOutput = fromOutput;
        MarkDirtyRepaint();
    }

    public void ClearPreview()
    {
        if (!hasPreview)
        {
            return;
        }

        hasPreview = false;
        MarkDirtyRepaint();
    }

    /// <summary>포트 점의 중심을 이 레이어 좌표로 구한다. 레이아웃 전이면 false.</summary>
    public bool TryGetConnectorCenter(CommandPortView port, out Vector2 center)
    {
        Rect rect = port.Connector.contentRect;
        if (float.IsNaN(rect.width))
        {
            center = default;
            return false;
        }

        center = port.Connector.ChangeCoordinatesTo(this, rect.center);
        return true;
    }
}
