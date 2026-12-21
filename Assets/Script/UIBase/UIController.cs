using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>창의 생성, 정렬, 재사용, 차례로 띄우기를 담당한다. 창 하나의 동작은 UIWindowBase 가 담당한다.</summary>
public class UIController : MonoBehaviour, IUIWindowOwner
{
    // 한 층에 동시에 열 수 있는 창의 수. UIWindowLayer 의 값 간격과 같다.
    private const int LayerCapacity = 1000;

    [SerializeField] private Camera cam;
    public Camera Camera => cam;
    [SerializeField] private Transform uiRoot;

    // 열린 순서. 마지막 원소가 가장 위에 있는 창이다.
    private readonly List<UIWindowBase> activeWindows = new List<UIWindowBase>(16);
    private readonly Dictionary<Type, Stack<UIWindowBase>> closedWindows = new Dictionary<Type, Stack<UIWindowBase>>(8);

    private readonly PriorityQueue<UIWindowRequest> waitingRequests = new PriorityQueue<UIWindowRequest>(new UIWindowRequestComparer());
    // 차례로 띄운 창 중 현재 표시 중인 창. 없으면 null(의도된 상태).
    private UIWindowBase sequenceWindow;

    private int nextInstanceID;
    private uint nextSequenceID;

    public void Init()
    {
        enabled = false;
    }

    /// <summary>대기 없이 바로 연다. 같은 층에 열린 창들의 위에 표시된다.</summary>
    /// <param name="layer">null 이면 프리팹의 기본 층.</param>
    /// <returns>프리팹이 로드되지 않았거나 생성에 실패하면 null.</returns>
    public TWindow OpenOrNull<TWindow>(UIWindowLayer? layer = null) where TWindow : UIWindowBase
    {
        TWindow window = PrepareOrNull<TWindow>(layer);
        if (window != null)
        {
            window.OpenAsync().Forget();
        }
        return window;
    }

    /// <inheritdoc cref="OpenOrNull{TWindow}"/>
    public TWindow OpenOrNull<TWindow, TParam>(TParam param, UIWindowLayer? layer = null) where TWindow : UIWindowBase<TParam>
    {
        TWindow window = PrepareOrNull<TWindow>(layer);
        if (window != null)
        {
            window.OpenAsync(param).Forget();
        }
        return window;
    }

    /// <summary>차례로 띄운다. 앞서 차례로 띄운 창이 닫힌 뒤에 열린다.</summary>
    public void Enqueue<TWindow>(AppearPriority priority = AppearPriority.Normal, UIWindowLayer? layer = null) where TWindow : UIWindowBase
    {
        EnqueueRequest(new UIWindowRequest<TWindow>(layer, priority, nextSequenceID++));
    }

    /// <inheritdoc cref="Enqueue{TWindow}"/>
    public void Enqueue<TWindow, TParam>(TParam param, AppearPriority priority = AppearPriority.Normal, UIWindowLayer? layer = null) where TWindow : UIWindowBase<TParam>
    {
        EnqueueRequest(new UIWindowRequest<TWindow, TParam>(param, layer, priority, nextSequenceID++));
    }

    public void RequestClose(UIWindowBase window)
    {
        Debug.Assert(activeWindows.Contains(window), "관리 중이 아닌 창의 닫기 요청");

        // 목록 정리는 닫기 연출이 끝난 뒤 OnWindowClosed 에서 한다.
        window.CloseAsync().Forget();
    }

    /// <summary>모든 창을 해제하고 파기한다. 씬이 언로드되기 전에 호출해야 한다.</summary>
    public void Release()
    {
        enabled = false;
        waitingRequests.Clear();
        sequenceWindow = null;

        int activeCount = activeWindows.Count;
        for (int i = 0; i < activeCount; i++)
        {
            DestroyWindow(activeWindows[i]);
        }
        activeWindows.Clear();

        foreach (Stack<UIWindowBase> windows in closedWindows.Values)
        {
            while (windows.Count > 0)
            {
                UIWindowBase window = windows.Pop();
                DestroyWindow(window);
            }
        }
        closedWindows.Clear();
    }

    private void DestroyWindow(UIWindowBase window)
    {
        // 파기할 창이 보관함에 다시 들어가지 않도록 먼저 구독을 해제한다.
        window.Closed -= OnWindowClosed;
        window.Release();
        AddressableBundleLoader.Instance.DestroyInstantiateObj(window.gameObject);
    }

    private void EnqueueRequest(UIWindowRequest request)
    {
        waitingRequests.Enqueue(request);
        if (sequenceWindow == null)
        {
            enabled = true;
        }
    }

    // 대기 요청이 있고 차례로 띄운 창이 없을 때만 켜진다.
    // 같은 프레임에 들어온 요청을 모아 우선순위대로 열기 위해 Update 에서 처리한다.
    private void Update()
    {
        enabled = false;

        while (waitingRequests.TryDequeue(out UIWindowRequest request))
        {
            sequenceWindow = request.OpenOrNull(this);
            // 생성에 실패한 요청은 버리고 다음 요청을 진행한다.
            if (sequenceWindow != null)
            {
                return;
            }
        }
    }

    private TWindow PrepareOrNull<TWindow>(UIWindowLayer? layer) where TWindow : UIWindowBase
    {
        UIWindowBase window;
        if (closedWindows.TryGetValue(typeof(TWindow), out Stack<UIWindowBase> windows) && windows.Count > 0)
        {
            window = windows.Pop();
        }
        else
        {
            window = CreateOrNull(typeof(TWindow));
            if (window == null)
            {
                return null;
            }
        }

        UIWindowLayer targetLayer = layer ?? window.DefaultLayer;
        window.SetSorting(targetLayer, GetNextSortingOrder(targetLayer));
        activeWindows.Add(window);

        return (TWindow)window;
    }

    // 같은 층에 열린 창 중 가장 높은 값 + 1. 없으면 그 층의 시작 값이다.
    private int GetNextSortingOrder(UIWindowLayer layer)
    {
        int sortingOrder = (int)layer;
        int activeCount = activeWindows.Count;
        for (int i = 0; i < activeCount; i++)
        {
            UIWindowBase window = activeWindows[i];
            if (window.Layer == layer && window.SortingOrder >= sortingOrder)
            {
                sortingOrder = window.SortingOrder + 1;
            }
        }

        Debug.Assert(sortingOrder < (int)layer + LayerCapacity, $"{layer} 층에 열린 창이 {LayerCapacity} 개를 넘어 다음 층과 겹침");
        return sortingOrder;
    }

    private UIWindowBase CreateOrNull(Type type)
    {
        // 런타임에 실패할 수 있는 에셋 로드 결과이므로 Assert 가 아니라 명시적으로 처리한다.
        GameObject instance = AddressableBundleLoader.Instance.Instantiate(type.Name, uiRoot);
        if (instance == null)
        {
            Debug.LogError($"창 생성 실패 : {type.Name}");
            return null;
        }

        UIWindowBase window = instance.GetComponent<UIWindowBase>();
        Debug.Assert(window != null && window.GetType() == type, $"{type.Name} 프리팹 루트에 {type.Name} 컴포넌트가 없음");

        window.Initialize(nextInstanceID++, this);
        window.Closed += OnWindowClosed;
        return window;
    }

    private void OnWindowClosed(UIWindowBase window)
    {
        bool removed = activeWindows.Remove(window);
        Debug.Assert(removed, "열린 목록에 없는 창이 닫힘. UIController 를 거치지 않고 창을 열었는지 확인");

        if (closedWindows.TryGetValue(window.WindowType, out Stack<UIWindowBase> windows) == false)
        {
            windows = new Stack<UIWindowBase>(4);
            closedWindows.Add(window.WindowType, windows);
        }
        windows.Push(window);

        if (ReferenceEquals(sequenceWindow, window))
        {
            sequenceWindow = null;
            enabled = waitingRequests.Count > 0;
        }
    }
}
