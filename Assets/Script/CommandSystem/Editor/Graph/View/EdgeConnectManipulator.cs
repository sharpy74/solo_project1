using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 포트 드래그로 연결한다. 드래그 중에는 연결선 레이어에 임시 연결선을 그린다.
/// - 출력 포트 → 다른 노드의 입력 포트(또는 노드 본체): 연결. 출력 포트당 연결은 1개라 기존 연결은 교체된다(재연결).
/// - 입력 포트 → 다른 노드의 출력 포트: 연결.
/// - 빈 곳에 놓으면 노드 생성 메뉴를 열고, 만든 노드와 자동 연결한다.
/// - 자기 자신과의 연결은 만들지 않는다. 연결 해제는 포트 우클릭 메뉴에서 한다.
/// </summary>
public sealed class EdgeConnectManipulator : PointerManipulator
{
    private const float DRAG_THRESHOLD = 3.0f;

    private readonly CommandGraphCanvas canvas;

    private bool isActive;
    private bool isDragging;
    private int pointerId = PointerId.invalidPointerId;
    private Vector2 startPointer;
    private CommandPortView sourcePort;
    private int sourceNodeId;
    private int sourcePortIndex;
    private bool fromOutput;

    public EdgeConnectManipulator(CommandGraphCanvas canvas)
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

        CommandPortView port = CommandGraphCanvas.FindPortViewOf(evt.target as VisualElement);
        if (port == null)
        {
            return;
        }

        canvas.Focus();
        isActive = true;
        isDragging = false;
        pointerId = evt.pointerId;
        startPointer = evt.position;
        sourcePort = port;
        sourceNodeId = port.Node.NodeId;
        sourcePortIndex = port.PortIndex;
        fromOutput = port.Direction == CommandPortDirection.Output;

        target.CapturePointer(pointerId);
        evt.StopPropagation();
    }

    private void OnPointerMove(PointerMoveEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        if (!isDragging && ((Vector2)evt.position - startPointer).sqrMagnitude < DRAG_THRESHOLD * DRAG_THRESHOLD)
        {
            return;
        }

        isDragging = true;
        CommandEdgeLayer layer = canvas.EdgeLayer;
        if (layer.TryGetConnectorCenter(sourcePort, out Vector2 start))
        {
            layer.SetPreview(start, layer.WorldToLocal(evt.position), fromOutput);
        }
        evt.StopPropagation();
    }

    private void OnPointerUp(PointerUpEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        bool wasDragging = isDragging;
        Vector2 panelPosition = evt.position;
        End();
        evt.StopPropagation();

        if (wasDragging)
        {
            Drop(panelPosition);
        }
    }

    private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
    {
        Cancel();
    }

    /// <summary>연결을 만들지 않고 드래그를 취소한다. 진행 중이었으면 true.</summary>
    public bool Cancel()
    {
        if (!isActive)
        {
            return false;
        }

        End();
        return true;
    }

    /// <summary>놓은 위치의 대상을 찾아 연결하거나, 빈 곳이면 노드 생성 메뉴를 연다.</summary>
    private void Drop(Vector2 panelPosition)
    {
        CommandGraphEditModel model = canvas.EditModel;
        VisualElement picked = canvas.panel.Pick(panelPosition);
        CommandPortView targetPort = CommandGraphCanvas.FindPortViewOf(picked);
        CommandNodeView targetNode = targetPort != null ? targetPort.Node : CommandGraphCanvas.FindNodeViewOf(picked);

        if (targetNode == null)
        {
            OpenCreateMenu(panelPosition);
            return;
        }

        if (targetNode.NodeId == sourceNodeId)
        {
            return;
        }

        if (fromOutput)
        {
            // 입력 포트는 노드당 1개이므로 노드 본체에 놓아도 입력으로 연결한다. 입력이 없는 노드(Start)는 무시한다.
            if (targetNode.HasInputPort && (targetPort == null || targetPort.Direction == CommandPortDirection.Input))
            {
                model.Connect(sourceNodeId, sourcePortIndex, targetNode.NodeId);
            }
        }
        else if (targetPort != null && targetPort.Direction == CommandPortDirection.Output)
        {
            model.Connect(targetNode.NodeId, targetPort.PortIndex, sourceNodeId);
        }
    }

    private void OpenCreateMenu(Vector2 panelPosition)
    {
        Vector2 graphPosition = canvas.CanvasToGraph(canvas.WorldToLocal(panelPosition));
        int anchorNodeId = sourceNodeId;
        int anchorPort = sourcePortIndex;
        bool anchorIsOutput = fromOutput;

        canvas.OpenCreateMenu(panelPosition, (Type type) =>
        {
            CommandGraphEditModel model = canvas.EditModel;
            // 메뉴가 열려 있는 동안 노드가 지워졌으면(Undo 등) 연결 없이 만든다.
            if (model.Graph.FindNodeIndex(anchorNodeId) < 0)
            {
                model.AddNode(type, graphPosition);
                return;
            }

            int id = model.AddNodeConnected(type, graphPosition, anchorNodeId, anchorPort, anchorIsOutput);
            canvas.Selection.Set(id);
        });
    }

    private void End()
    {
        isActive = false;
        isDragging = false;
        canvas.EdgeLayer.ClearPreview();
        if (target.HasPointerCapture(pointerId))
        {
            target.ReleasePointer(pointerId);
        }
        pointerId = PointerId.invalidPointerId;
    }
}
