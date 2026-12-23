using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 빈 곳 좌클릭 드래그로 사각 선택. 겹치는 노드를 선택한다.
/// - 수정키 없음: 새로 선택 / Shift: 기존 선택에 추가 / Ctrl(Cmd): 겹친 노드만 토글
/// - 끌지 않고 클릭만 하면(수정키 없음) 선택을 해제한다.
/// </summary>
public sealed class RectSelectManipulator : PointerManipulator
{
    public const string USS_CLASS = "command-rect-select";

    private const float DRAG_THRESHOLD = 3.0f;

    private readonly CommandGraphCanvas canvas;
    private readonly VisualElement marquee;
    private readonly List<int> baseSelection = new List<int>(16);
    private readonly List<int> result = new List<int>(16);

    private bool isActive;
    private bool isDragging;
    private bool additive;
    private bool toggle;
    private int pointerId = PointerId.invalidPointerId;
    private Vector2 startPoint;

    public RectSelectManipulator(CommandGraphCanvas canvas)
    {
        Debug.Assert(canvas != null);
        this.canvas = canvas;

        marquee = new VisualElement { pickingMode = PickingMode.Ignore };
        marquee.AddToClassList(USS_CLASS);
        marquee.style.display = DisplayStyle.None;
    }

    protected override void RegisterCallbacksOnTarget()
    {
        target.Add(marquee);
        target.RegisterCallback<PointerDownEvent>(OnPointerDown);
        target.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        target.RegisterCallback<PointerUpEvent>(OnPointerUp);
        target.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    protected override void UnregisterCallbacksFromTarget()
    {
        marquee.RemoveFromHierarchy();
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

        // 노드·포트 위에서 시작한 경우는 다른 조작기가 처리한다.
        if (CommandGraphCanvas.FindNodeViewOf(evt.target as VisualElement) != null)
        {
            return;
        }

        canvas.Focus();
        isActive = true;
        isDragging = false;
        additive = evt.shiftKey;
        toggle = !additive && evt.actionKey;
        pointerId = evt.pointerId;
        startPoint = canvas.WorldToLocal(evt.position);

        baseSelection.Clear();
        IReadOnlyList<int> selected = canvas.Selection.Ids;
        for (int i = 0; i < selected.Count; i++)
        {
            baseSelection.Add(selected[i]);
        }

        target.CapturePointer(pointerId);
        evt.StopPropagation();
    }

    private void OnPointerMove(PointerMoveEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        Vector2 point = canvas.WorldToLocal(evt.position);
        if (!isDragging && (point - startPoint).sqrMagnitude < DRAG_THRESHOLD * DRAG_THRESHOLD)
        {
            return;
        }

        isDragging = true;
        Rect rect = MakeRect(startPoint, point);
        marquee.style.display = DisplayStyle.Flex;
        marquee.style.left = rect.x;
        marquee.style.top = rect.y;
        marquee.style.width = rect.width;
        marquee.style.height = rect.height;

        ApplySelection(rect);
        evt.StopPropagation();
    }

    private void OnPointerUp(PointerUpEvent evt)
    {
        if (!isActive || evt.pointerId != pointerId)
        {
            return;
        }

        bool wasDragging = isDragging;
        End();

        if (!wasDragging && !additive && !toggle)
        {
            canvas.Selection.Clear();
        }
        evt.StopPropagation();
    }

    private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
    {
        Cancel();
    }

    /// <summary>사각 선택을 끝낸다. 지금까지 고른 선택은 남긴다. 진행 중이었으면 true.</summary>
    public bool Cancel()
    {
        if (!isActive)
        {
            return false;
        }

        End();
        return true;
    }

    /// <summary>캔버스 좌표 사각형과 겹치는 노드로 선택을 만든다.</summary>
    private void ApplySelection(Rect rect)
    {
        result.Clear();
        if (additive || toggle)
        {
            result.AddRange(baseSelection);
        }

        IReadOnlyList<CommandNodeView> views = canvas.NodeViews;
        int viewCount = views.Count;
        for (int i = 0; i < viewCount; i++)
        {
            CommandNodeView view = views[i];
            if (!rect.Overlaps(canvas.GetNodeCanvasRect(view)))
            {
                continue;
            }

            int id = view.NodeId;
            if (toggle && result.Contains(id))
            {
                result.Remove(id);
            }
            else if (!result.Contains(id))
            {
                result.Add(id);
            }
        }

        canvas.Selection.SetRange(result);
    }

    private void End()
    {
        isActive = false;
        isDragging = false;
        marquee.style.display = DisplayStyle.None;
        if (target.HasPointerCapture(pointerId))
        {
            target.ReleasePointer(pointerId);
        }
        pointerId = PointerId.invalidPointerId;
    }

    private static Rect MakeRect(Vector2 a, Vector2 b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }
}
