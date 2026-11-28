using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UGUI 창 하나의 베이스.
/// 역할: 창 라이프사이클(Initialize → Open → Close → Release)의 순서와 상태 전이만 책임진다.
///  - 보이기/입력 제어     : UIWindowView
///  - SafeArea 등록/해제    : UIWindowSafeAreaBinder
///  - 열기/닫기 연출       : UIWindowTransition (선택)
///  - 하위 요소 통지        : UIWindowElement
///  - 창 간 중첩/정렬/우선순위 : 범위 밖. IUIWindowOwner 를 구현한 별도 클래스가 담당한다.
///
/// 하위 클래스는 On~ 훅만 override 하고, 공개 메서드(Open/Close)는 override 하지 않는다.
/// </summary>
[RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
public abstract class UIWindowBase : MonoBehaviour, IEquatable<UIWindowBase>
{
    // 필수 참조. 누락 시 UIWindowView 생성자에서 Assert 로 검출한다.
    [Header("Window")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private CanvasGroup canvasGroup;

    // 선택 참조. 비워 두는 것(null)이 의도된 유효 상태이므로 사용처에서 null 체크한다.
    //  - raycaster  : 입력을 받지 않는 창은 생략
    //  - safeArea   : SafeArea 를 적용하지 않는 창은 생략
    //  - transition : 연출 없이 즉시 열고 닫는 창은 생략
    [Header("Optional")]
    [SerializeField] private GraphicRaycaster raycaster;
    [SerializeField] private SafeArea safeArea;
    [SerializeField] private UIWindowTransition transition;

    public int InstanceID { get; private set; }
    public Type WindowType { get; private set; }
    public UIWindowState State { get; private set; } = UIWindowState.Closed;
    public bool IsInitialized { get; private set; }

    /// <summary>열리는 중이거나 열려 있음. (중첩 관리 클래스에서 "활성 창" 판단용)</summary>
    public bool IsOpen => State == UIWindowState.Opening || State == UIWindowState.Opened;
    public int SortingOrder => view.SortingOrder;

    /// <summary>열기 연출까지 완료된 시점.</summary>
    public event Action<UIWindowBase> Opened;
    /// <summary>완전히 닫힌 시점. (풀 반환 등은 이 이벤트를 받은 소유자가 처리)</summary>
    public event Action<UIWindowBase> Closed;

    // 단독 사용 창은 null(의도된 상태). Release 시에도 null 로 비운다.
    private IUIWindowOwner owner;
    private UIWindowView view;
    private UIWindowSafeAreaBinder safeAreaBinder;
    private UIWindowElement[] elements;

    // 지연 생성하고 전환이 취소되면 null 로 비운다(의도된 상태).
    private CancellationTokenSource transitionCts;
    private bool isReleased;

    #region Lifecycle - public

    /// <summary>생성 직후 1회. 창은 닫힌 상태로 초기화된다.</summary>
    /// <param name="owner">닫기 요청을 받을 소유자. 단독 사용이면 null.</param>
    public void Initialize(int instanceID, IUIWindowOwner owner)
    {
        Debug.Assert(IsInitialized == false, $"{name} : Initialize 중복 호출");

        InstanceID = instanceID;
        WindowType = GetType();
        this.owner = owner;

        view = new UIWindowView(canvas, canvasGroup, raycaster);
        safeAreaBinder = new UIWindowSafeAreaBinder(safeArea);
        elements = GetComponentsInChildren<UIWindowElement>(true);

        State = UIWindowState.Closed;
        view.Hide();
        if (transition != null)
        {
            transition.SetClosedImmediate();
        }

        IsInitialized = true;

        OnInitialize();
        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].InitializeElement(this);
        }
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

    /// <summary>창 간 정렬 순서는 외부에서 결정한다.</summary>
    public void SetSortingOrder(int sortingOrder)
    {
        view.SetSortingOrder(sortingOrder);
    }

    /// <summary>파기 직전 1회. 소유자가 Destroy 전에 호출한다. (누락 시 OnDestroy 에서 보정)</summary>
    public void Release()
    {
        if (IsInitialized == false || isReleased)
        {
            return;
        }

        CloseImmediate();
        CancelTransition();

        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].OnWindowRelease();
        }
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

    /// <summary>열기 시작. 화면에 보이기 시작했지만 입력은 막힌 상태. 표시 데이터 갱신 시점.</summary>
    protected virtual void OnOpen() { }

    /// <summary>열기 연출 완료. 입력 가능.</summary>
    protected virtual void OnOpened() { }

    /// <summary>닫기 시작. 입력이 막힌 상태.</summary>
    protected virtual void OnClose() { }

    /// <summary>완전히 닫힘. 외부 이벤트 구독 해제, 진행 중 작업 정리.</summary>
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
        view.Show();
        view.SetInteractable(false);
        safeAreaBinder.Register();

        OnOpen();
        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].OnWindowOpen();
        }

        // 훅 내부에서 Close 가 호출된 경우
        return State == UIWindowState.Opening;
    }

    private void CompleteOpen()
    {
        State = UIWindowState.Opened;
        view.SetInteractable(true);

        OnOpened();
        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].OnWindowOpened();
        }
        Opened?.Invoke(this);
    }

    private bool BeginClose()
    {
        CancelTransition();

        State = UIWindowState.Closing;
        view.SetInteractable(false);

        OnClose();
        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].OnWindowClose();
        }

        // 훅 내부에서 Open 이 호출된 경우
        return State == UIWindowState.Closing;
    }

    private void CompleteClose()
    {
        State = UIWindowState.Closed;
        view.Hide();
        safeAreaBinder.Unregister();

        OnClosed();
        int elementCount = elements.Length;
        for (int i = 0; i < elementCount; i++)
        {
            elements[i].OnWindowClosed();
        }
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

    protected virtual void OnDestroy()
    {
        Release();

        if (transitionCts != null)
        {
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

    public bool Equals(UIWindowBase other) => other is not null && InstanceID == other.InstanceID;
    public override bool Equals(object obj) => Equals(obj as UIWindowBase);
    public override int GetHashCode() => InstanceID;
}
