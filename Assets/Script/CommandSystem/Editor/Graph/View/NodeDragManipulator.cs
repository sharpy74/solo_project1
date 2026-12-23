using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 노드 클릭 선택과 선택 노드 일괄 이동. 캔버스에 붙이며, 좌클릭이 노드 본체(포트 제외)에 떨어졌을 때만 동작한다.
/// - 클릭: 단일 선택 / Shift: 추가 / Ctrl(Cmd): 토글
/// - 드래그 중에는 뷰 위치만 바꾸고, 놓을 때 편집 모델로 위치를 기록한다(드래그 1회 = Undo 1단계).
/// </summary>
public sealed class NodeDragManipulator : PointerManipulator
{
    /// <summary>이 거리(화면 px) 이상 움직여야 드래그로 본다.</summary>
    private const float DRAG_THRESHOLD = 3.0f;

    private readonly CommandGraphCanvas canvas;
    private readonly List<int> dragIds = new List<int>(16);
    private readonly List<CommandNodeView> dragViews = new List<CommandNodeView>(16);
    private readonly List<Vector2> startPositions = new List<Vector2>(16);
    private readonly List<Vector2> newPositions = new List<Vector2>(16);

    private bool isActive;
    private bool isDragging;
    private int pointerId = PointerId.invalidPointerId;
    private Vector2 startPointer;
    private int clickedNodeId;
    private bool selectSingleOnRelease;

    public NodeDragManipulator(CommandGraphCanvas canvas)
    {
        Debug.Assert(canvas != null);
        this.canvas = canvas;
    }

    protected override void RegisterCallbacksOnTarget()
    {
        target.RegisterCallback<PointerDownEvent>(OnPointerDown);
        target.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        target.RegisterCallback<PointerUpEvent>(OnPointerUp);
        target.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    protected override void UnregisterCallbacksFromTarget()
    {
        target.UnregisterCallback<PointerDownEvent>(OnPointerDown);
        target.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
        target.UnregisterCallback<PointerUpEvent>(OnPointerUp);
        target.UnregisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    private void OnPointerDown(PointerDownEvent evt)
    {
        if (isActive || evt.button != (int)MouseButton.LeftMouse || evt.altKey || canvas.EditModel == null)
        {
            return;
        }

        VisualElement element = evt.target as VisualElement;
        if (CommandGraphCanvas.FindPortViewOf(element) != null)
        {
            return;
        }

        CommandNodeView node = CommandGraphCanvas.FindNodeViewOf(element);
        if (node == null)
        {
            return;
        }

        CommandGraphSelection selection = canvas.Selection;
        clickedNodeId = node.NodeId;
        selectSingleOnRelease = false;

        if (evt.shiftKey)
        {
            selection.Add(clickedNodeId);
        }
        else if (evt.actionKey)
        {
            selection.Toggle(clickedNodeId);
        }
        else if (!selection.Contains(clickedNodeId))
        {
            selection.Set(clickedNodeId);
        }
        else
        {
            // 이미 선택된 노드를 눌렀으면 여러 노드를 함께 끌 수 있게 두고, 끌지 않고 놓으면 단일 선택으로 바꾼다.
            selectSingleOnRelease = selection.Count > 1;
        }

        canvas.Focus();
        isActive = true;
        isDragging = false;
        pointerId = evt.pointerId;
        startPointer = evt.position;
        CollectDragTargets();

        target.CapturePointer(pointerId);
        evt.StopPropagation();
    }

    private void OnPointerMove(PointerMoveEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        Vector2 delta = (Vector2)evt.position - startPointer;
        if (!isDragging && delta.sqrMagnitude < DRAG_THRESHOLD * DRAG_THRESHOLD)
        {
            return;
        }

        isDragging = true;
        Vector2 graphDelta = delta / canvas.Scale;
        int loopCount = dragViews.Count;
        for (int i = 0; i < loopCount; i++)
        {
            dragViews[i].SetPosition(startPositions[i] + graphDelta);
        }
        canvas.EdgeLayer.MarkDirtyRepaint();
        evt.StopPropagation();
    }

    private void OnPointerUp(PointerUpEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        if (isDragging)
        {
            Vector2 graphDelta = ((Vector2)evt.position - startPointer) / canvas.Scale;
            newPositions.Clear();
            int loopCount = startPositions.Count;
            for (int i = 0; i < loopCount; i++)
            {
                newPositions.Add(startPositions[i] + graphDelta);
            }
            End();
            canvas.EditModel.MoveNodes(dragIds, newPositions);
        }
        else
        {
            End();
            if (selectSingleOnRelease)
            {
                canvas.Selection.Set(clickedNodeId);
            }
        }

        evt.StopPropagation();
    }

    private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
    {
        Cancel();
    }

    /// <summary>드래그를 취소하고 원래 위치로 되돌린다. 진행 중이었으면 true.</summary>
    public bool Cancel()
    {
        if (!isActive)
        {
            return false;
        }

        int loopCount = dragViews.Count;
        for (int i = 0; i < loopCount; i++)
        {
            dragViews[i].SetPosition(startPositions[i]);
        }
        canvas.EdgeLayer.MarkDirtyRepaint();
        End();
        return true;
    }

    private void CollectDragTargets()
    {
        dragIds.Clear();
        dragViews.Clear();
        startPositions.Clear();

        CommandGraph graph = canvas.EditModel.Graph;
        IReadOnlyList<int> selected = canvas.Selection.Ids;
        int loopCount = selected.Count;
        for (int i = 0; i < loopCount; i++)
        {
            CommandGraphNode node = graph.FindNodeOrNull(selected[i]);
            CommandNodeView view = canvas.FindNodeViewOrNull(selected[i]);
            if (node == null || view == null)
            {
                continue;
            }

            dragIds.Add(node.Id);
            dragViews.Add(view);
            startPositions.Add(node.Position);
        }
    }

    private void End()
    {
        isActive = false;
        isDragging = false;
        if (target.HasPointerCapture(pointerId))
        {
            target.ReleasePointer(pointerId);
        }
        pointerId = PointerId.invalidPointerId;
    }
}
