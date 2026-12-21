using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UGUI 창 하나의 베이스.
/// 역할: 창 라이프사이클(Initialize → Open → Close → Release)의 순서와 상태 전이, 보이기/입력 제어, SafeArea 등록/해제를 책임진다.
///  - 열기/닫기 연출       : UIWindowTransition (선택)
///  - 창 간 중첩/정렬/우선순위 : 범위 밖. IUIWindowOwner 를 구현한 별도 클래스가 담당한다.
///
/// 하위 클래스는 On~ 훅만 override 하고, 공개 메서드(Open/Close)는 override 하지 않는다.
/// </summary>
[RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
public abstract class UIWindowBase : MonoBehaviour
{
    // 필수 참조. 누락 시 Initialize 에서 Assert 로 검출한다.
    [Header("Window")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private SafeArea safeArea;
    // 프리팹마다 정하는 기본 층. 여는 쪽이 층을 지정하지 않으면 이 값을 쓴다.
    [SerializeField] private UIWindowLayer defaultLayer = UIWindowLayer.Popup;

    // 선택 참조. 비워 두는 것(null)이 의도된 유효 상태이므로 사용처에서 null 체크한다.
    //  - raycaster  : 입력을 받지 않는 창은 생략
    //  - transition : 연출 없이 즉시 열고 닫는 창은 생략
    [Header("Optional")]
    [SerializeField] private GraphicRaycaster raycaster;
    [SerializeField] private UIWindowTransition transition;

    public int InstanceID { get; private set; }
    public Type WindowType { get; private set; }
    public UIWindowState State { get; private set; } = UIWindowState.Closed;
    public bool IsInitialized { get; private set; }

    /// <summary>열리는 중이거나 열려 있음. (중첩 관리 클래스에서 "활성 창" 판단용)</summary>
    public bool IsOpen => State == UIWindowState.Opening || State == UIWindowState.Opened;
    public int SortingOrder => canvas.sortingOrder;
    public UIWindowLayer DefaultLayer => defaultLayer;
    /// <summary>현재 열린 층. 열 때마다 UIController 가 정한다.</summary>
    public UIWindowLayer Layer { get; private set; }

    /// <summary>열기 연출까지 완료된 시점.</summary>
    public event Action<UIWindowBase> Opened;
    /// <summary>완전히 닫힌 시점. (풀 반환 등은 이 이벤트를 받은 소유자가 처리)</summary>
    public event Action<UIWindowBase> Closed;

    // 단독 사용 창은 null(의도된 상태). Release 시에도 null 로 비운다.
    private IUIWindowOwner owner;

    // 지연 생성하고 전환이 취소되면 null 로 비운다(의도된 상태).
    private CancellationTokenSource transitionCts;
    private bool isReleased;

    #region Lifecycle - public

    /// <summary>생성 직후 1회. 창은 닫힌 상태로 초기화된다.</summary>
    /// <param name="owner">닫기 요청을 받을 소유자. 단독 사용이면 null.</param>
    public void Initialize(int instanceID, IUIWindowOwner owner)
    {
        Debug.Assert(IsInitialized == false, $"{name} : Initialize 중복 호출");
        Debug.Assert(canvas != null, $"{name} : Canvas 미지정");
        Debug.Assert(canvasGroup != null, $"{name} : CanvasGroup 미지정");
        Debug.Assert(safeArea != null, $"{name} : SafeArea 미지정");
        Debug.Assert(canvas.isActiveAndEnabled, $"{name} : Canvas 가 꺼져 있으면 정렬 순서가 적용되지 않음");

        InstanceID = instanceID;
        WindowType = GetType();
        this.owner = owner;

        State = UIWindowState.Closed;
        Hide();
        if (transition != null)
        {
            transition.SetClosedImmediate();
        }

        IsInitialized = true;

        OnInitialize();
    }

    /// <summary>연출을 포함해 연다.</summary>
    /// <returns>이 호출로 열기가 완료되면 true. 도중 취소(Close 요청 등)되거나 이미 여는 중이면 false.</returns>
    public async UniTask<bool> OpenAsync()
    {
        if (State == UIWindowState.Opened)
        {
            return true;
        }
        if (State == UIWindowState.Opening || BeginOpen() == false)
        {
            return false;
        }

        if (transition != null)
        {
            bool isCanceled = await transition.PlayOpen(GetTransitionToken()).SuppressCancellationThrow();
            if (isCanceled)
            {
                return false;
            }
        }

        CompleteOpen();
        return true;
    }

    /// <summary>연출 없이 즉시 연다. 진행 중인 전환은 취소된다.</summary>
    public void OpenImmediate()
    {
        if (State == UIWindowState.Opened)
        {
            return;
        }

        if (State == UIWindowState.Opening)
        {
            CancelTransition();
        }
        else if (BeginOpen() == false)
        {
            return;
        }

        if (transition != null)
        {
            transition.SetOpenedImmediate();
        }
        CompleteOpen();
    }

    /// <summary>연출을 포함해 닫는다. 소유자가 있는 창은 RequestClose 를 사용한다.</summary>
    /// <returns>이 호출로 닫기가 완료되면 true. 도중 취소(Open 요청 등)되거나 이미 닫는 중이면 false.</returns>
    public async UniTask<bool> CloseAsync()
    {
        if (State == UIWindowState.Closed)
        {
            return true;
        }
        if (State == UIWindowState.Closing || BeginClose() == false)
        {
            return false;
        }

        if (transition != null)
        {
            bool isCanceled = await transition.PlayClose(GetTransitionToken()).SuppressCancellationThrow();
            if (isCanceled)
            {
                return false;
            }
        }

        CompleteClose();
        return true;
    }

    /// <summary>연출 없이 즉시 닫는다. 씬 전환/일괄 정리용.</summary>
    public void CloseImmediate()
    {
        if (State == UIWindowState.Closed)
        {
            return;
        }

        if (State == UIWindowState.Closing)
        {
            CancelTransition();
        }
        else if (BeginClose() == false)
        {
            return;
        }

        if (transition != null)
        {
            transition.SetClosedImmediate();
        }
        CompleteClose();
    }

    /// <summary>
    /// 창 내부(닫기 버튼, 뒤로가기 등)에서 호출하는 닫기 요청.
    /// 소유자가 있으면 소유자에게 위임하고, 없으면 스스로 닫는다.
    /// </summary>
    public void RequestClose()
    {
        if (IsOpen == false)
        {
            return;
        }

        if (owner != null)
        {
            owner.RequestClose(this);
        }
        else
        {
            CloseAsync().Forget();
        }
    }

    /// <summary>창 간 층과 정렬 순서는 외부(UIController)가 결정하고, 창은 값만 적용한다.</summary>
    public void SetSorting(UIWindowLayer layer, int sortingOrder)
    {
        Layer = layer;
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingOrder;
    }

    /// <summary>파기 직전 1회. 창을 사용하는 쪽이 Destroy(씬 전환 포함) 전에 직접 호출해야 한다. OnDestroy 에서는 호출하지 않는다.</summary>
    public void Release()
    {
        if (IsInitialized == false || isReleased)
        {
            return;
        }

        CloseImmediate();
        CancelTransition();

        OnRelease();

        Opened = null;
        Closed = null;
        owner = null;
        isReleased = true;
    }

    #endregion

    #region Lifecycle - hooks (하위 클래스 구현)

    /// <summary>생성 후 1회. 버튼 리스너 등록, 하위 참조 캐싱.</summary>
    protected virtual void OnInitialize() { }

    /// <summary>열기 시작. 화면에 보이기 시작하는 시점. 표시 데이터 갱신, 외부 이벤트 구독 시점. (구독 해제는 OnClose)</summary>
    protected virtual void OnOpen() { }

    /// <summary>열기 연출 완료.</summary>
    protected virtual void OnOpened() { }

    /// <summary>닫기 시작. OnOpen 과 항상 짝이 맞으므로 외부 이벤트 구독은 여기서 해제한다.</summary>
    protected virtual void OnClose() { }

    /// <summary>완전히 닫힘. 닫는 도중 다시 열리면 호출되지 않으므로 OnOpen 과 짝을 이루는 정리는 OnClose 에서 한다.</summary>
    protected virtual void OnClosed() { }

    /// <summary>파기 직전 1회.</summary>
    protected virtual void OnRelease() { }

    #endregion

    #region State transition - private

    private bool BeginOpen()
    {
        Debug.Assert(IsInitialized && isReleased == false, $"{name} : 초기화되지 않았거나 해제된 창");

        CancelTransition();

        State = UIWindowState.Opening;
        Show();
        safeArea.OnVisible();

        OnOpen();

        // 훅 내부에서 Close 가 호출된 경우
        return State == UIWindowState.Opening;
    }

    private void CompleteOpen()
    {
        State = UIWindowState.Opened;

        OnOpened();
        Opened?.Invoke(this);
    }

    private bool BeginClose()
    {
        CancelTransition();

        State = UIWindowState.Closing;
        // 닫는 도중 다시 열려도 BeginOpen 의 등록과 짝이 맞도록 닫기 시작 시점에 해제한다.
        // 창은 SceneInstance 가 살아 있는 동안 닫혀야 한다. (씬 전환 시에는 SceneInstance.Release 전에 창을 정리할 것)
        Debug.Assert(GameManager.Instance.SceneInstance() != null, "SceneInstance 해제 이후 SafeArea 해제 시도");
        safeArea.OnInvisible();

        OnClose();

        // 훅 내부에서 Open 이 호출된 경우
        return State == UIWindowState.Closing;
    }

    private void CompleteClose()
    {
        State = UIWindowState.Closed;
        Hide();

        OnClosed();
        Closed?.Invoke(this);
    }

    // 전환이 끊기지 않는 한 같은 CTS 를 재사용해 매 Open/Close 마다 할당하지 않는다.
    private CancellationToken GetTransitionToken()
    {
        if (transitionCts == null)
        {
            transitionCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        }
        return transitionCts.Token;
    }

    private void CancelTransition()
    {
        if (transitionCts == null)
        {
            return;
        }

        // 연출 중이 아닐 때는 취소할 대상이 없으므로 CTS 를 유지한다.
        if (State != UIWindowState.Opening && State != UIWindowState.Closing)
        {
            return;
        }

        transitionCts.Cancel();
        transitionCts.Dispose();
        transitionCts = null;
    }

    #endregion

    #region View - private

    // Canvas 는 끄지 않고 루트 CanvasGroup 의 alpha 로 숨긴다. alpha 가 0 이면 드로우콜에서 제외된다.
    //  - 꺼진 Canvas 에서는 overrideSorting 설정이 무시되어 열기 전에 지정한 정렬 순서가 사라진다.
    //  - Canvas 를 다시 켜면 하위 Graphic 전체의 머티리얼이 갱신되어 열고 닫는 비용이 커진다.
    // 연출 중에도 창 내부 입력은 막지 않는다. (interactable 을 끄면 Button 등이 Disabled Color 로 바뀌어 보인다)
    // 연출 중에 실행되면 안 되는 처리는 State 가 Opened 인지 확인한다.
    // 페이드 연출이 같은 CanvasGroup 을 써도 PlayOpen 이 시작 즉시 자신의 값을 덮어쓰므로 충돌하지 않는다.
    private void Show()
    {
        canvasGroup.alpha = 1f;
        // 연출 중에도 터치가 뒤쪽 UI 로 통과하지 않도록 보이는 동안은 계속 막는다.
        canvasGroup.blocksRaycasts = true;
        if (raycaster != null)
        {
            raycaster.enabled = true;
        }
    }

    private void Hide()
    {
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        if (raycaster != null)
        {
            raycaster.enabled = false;
        }
    }

    #endregion

    // 호출 시점을 보장할 수 없으므로 창 정리(Release)는 하지 않고, 진행 중인 연출의 취소와 CTS 해제만 한다.
    protected virtual void OnDestroy()
    {
        if (transitionCts != null)
        {
            transitionCts.Cancel();
            transitionCts.Dispose();
            transitionCts = null;
        }
    }

    protected virtual void Reset()
    {
        canvas = GetComponent<Canvas>();
        canvasGroup = GetComponent<CanvasGroup>();
        raycaster = GetComponent<GraphicRaycaster>();
        safeArea = GetComponentInChildren<SafeArea>(true);
        transition = GetComponent<UIWindowTransition>();
    }
}
