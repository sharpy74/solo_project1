using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 캔버스 줌·팬. 휠은 포인터 위치 기준 줌, 중클릭 드래그 또는 Alt+좌클릭 드래그는 팬.
/// </summary>
public sealed class PanZoomManipulator : PointerManipulator
{
    /// <summary>휠 한 번(한 이벤트)당 배율.</summary>
    private const float ZOOM_STEP = 1.1f;

    private readonly CommandGraphCanvas canvas;
    private bool isPanning;
    private int pointerId = PointerId.invalidPointerId;
    private Vector2 lastPosition;

    public PanZoomManipulator(CommandGraphCanvas canvas)
    {
        Debug.Assert(canvas != null);
        this.canvas = canvas;

        activators.Add(new ManipulatorActivationFilter { button = MouseButton.MiddleMouse });
        activators.Add(new ManipulatorActivationFilter { button = MouseButton.LeftMouse, modifiers = EventModifiers.Alt });
    }

    protected override void RegisterCallbacksOnTarget()
    {
        target.RegisterCallback<WheelEvent>(OnWheel);
        target.RegisterCallback<PointerDownEvent>(OnPointerDown);
        target.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        target.RegisterCallback<PointerUpEvent>(OnPointerUp);
        target.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    protected override void UnregisterCallbacksFromTarget()
    {
        target.UnregisterCallback<WheelEvent>(OnWheel);
        target.UnregisterCallback<PointerDownEvent>(OnPointerDown);
        target.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
        target.UnregisterCallback<PointerUpEvent>(OnPointerUp);
        target.UnregisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    private void OnWheel(WheelEvent evt)
    {
        if (evt.delta.y == 0.0f)
        {
            return;
        }

        // 휠을 아래로(delta > 0) 굴리면 축소한다.
        float factor = evt.delta.y > 0.0f ? 1.0f / ZOOM_STEP : ZOOM_STEP;
        canvas.ZoomAt(canvas.WorldToLocal(evt.mousePosition), factor);
        evt.StopPropagation();
    }

    private void OnPointerDown(PointerDownEvent evt)
    {
        if (isPanning || !CanStartManipulation(evt))
        {
            return;
        }

        isPanning = true;
        pointerId = evt.pointerId;
        lastPosition = evt.position;
        target.CapturePointer(pointerId);
        evt.StopPropagation();
    }

    private void OnPointerMove(PointerMoveEvent evt)
    {
        if (!isPanning || evt.pointerId != pointerId)
        {
            return;
        }

        Vector2 position = evt.position;
        canvas.Pan(position - lastPosition);
        lastPosition = position;
        evt.StopPropagation();
    }

    private void OnPointerUp(PointerUpEvent evt)
    {
        if (!isPanning || evt.pointerId != pointerId)
        {
            return;
        }

        EndPan();
        evt.StopPropagation();
    }

    private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
    {
        // 창 포커스 이동 등으로 캡처를 잃으면 팬을 끝낸다.
        if (isPanning)
        {
            isPanning = false;
            pointerId = PointerId.invalidPointerId;
        }
    }

    private void EndPan()
    {
        isPanning = false;
        if (target.HasPointerCapture(pointerId))
        {
            target.ReleasePointer(pointerId);
        }
        pointerId = PointerId.invalidPointerId;
    }
}
