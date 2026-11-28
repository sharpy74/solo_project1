using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 창의 "보이기 / 입력 가능" 상태만 담당한다.
/// GameObject.SetActive 대신 Canvas.enabled 를 토글해 재표시 시 레이아웃/메시 리빌드 비용을 피한다.
/// 알파(페이드)는 전환 연출(UIWindowTransition)의 영역이므로 여기서는 건드리지 않는다.
/// </summary>
public class UIWindowView
{
    private readonly Canvas canvas;
    private readonly CanvasGroup canvasGroup;
    // 선택 참조. 입력을 받지 않는 창은 null(의도된 상태).
    private readonly GraphicRaycaster raycaster;

    public bool IsVisible => canvas.enabled;
    public bool IsInteractable => canvasGroup.interactable;
    public int SortingOrder => canvas.sortingOrder;

    public UIWindowView(Canvas canvas, CanvasGroup canvasGroup, GraphicRaycaster raycaster)
    {
        Debug.Assert(canvas != null);
        Debug.Assert(canvasGroup != null);

        this.canvas = canvas;
        this.canvasGroup = canvasGroup;
        this.raycaster = raycaster;
    }

    public void Show()
    {
        canvas.enabled = true;
        if (raycaster != null)
        {
            raycaster.enabled = true;
        }
    }

    public void Hide()
    {
        SetInteractable(false);
        canvas.enabled = false;
        if (raycaster != null)
        {
            raycaster.enabled = false;
        }
    }

    /// <summary>전환 연출 중에는 false 로 두어 중복 입력을 막는다.</summary>
    public void SetInteractable(bool interactable)
    {
        canvasGroup.interactable = interactable;
        canvasGroup.blocksRaycasts = interactable;
    }

    /// <summary>창 간 정렬 순서는 외부(중첩 관리 클래스)가 결정하고, 창은 값만 적용한다.</summary>
    public void SetSortingOrder(int sortingOrder)
    {
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingOrder;
    }
}
