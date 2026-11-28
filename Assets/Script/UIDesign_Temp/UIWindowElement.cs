using UnityEngine;

/// <summary>
/// 창 내부 하위 요소(버튼 그룹, 리스트, 게이지 등)가 창 라이프사이클을 전달받기 위한 베이스.
/// 창이 Initialize 시점에 자식에서 한 번만 수집해 캐싱하므로 런타임 GetComponent 비용이 없다.
/// 요소는 자체 Update 대신 창의 상태 변화에 맞춰 갱신/정리한다.
/// </summary>
public abstract class UIWindowElement : MonoBehaviour
{
    protected UIWindowBase Window { get; private set; }

    internal void InitializeElement(UIWindowBase window)
    {
        Debug.Assert(window != null);

        Window = window;
        OnWindowInitialize();
    }

    /// <summary>창이 처음 생성될 때 1회.</summary>
    protected internal virtual void OnWindowInitialize() { }

    /// <summary>열기 연출 시작 직전. 표시할 데이터를 갱신하는 시점.</summary>
    protected internal virtual void OnWindowOpen() { }

    /// <summary>열기 연출 완료. 입력 가능 상태.</summary>
    protected internal virtual void OnWindowOpened() { }

    /// <summary>닫기 연출 시작 직전. 입력은 이미 막힌 상태.</summary>
    protected internal virtual void OnWindowClose() { }

    /// <summary>완전히 닫힘. 이벤트 구독 해제 등 정리 시점.</summary>
    protected internal virtual void OnWindowClosed() { }

    /// <summary>창이 파기될 때 1회.</summary>
    protected internal virtual void OnWindowRelease() { }
}
