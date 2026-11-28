using Cysharp.Threading.Tasks;

/// <summary>
/// 열 때 데이터를 받는 창의 베이스.
/// 기존 UIController.Show 의 prevAction(Action&lt;T&gt;) 람다 대신 타입이 정해진 파라미터를 넘긴다.
/// TParam 은 readonly struct 를 권장한다. (클로저/박싱 할당 없음)
/// </summary>
public abstract class UIWindowBase<TParam> : UIWindowBase
{
    protected TParam Param { get; private set; }

    public UniTask<bool> OpenAsync(TParam param)
    {
        SetParam(param);
        return OpenAsync();
    }

    public void OpenImmediate(TParam param)
    {
        SetParam(param);
        OpenImmediate();
    }

    /// <summary>열린 상태에서도 호출 가능. 열려 있으면 OnParamChanged 에서 화면을 즉시 갱신한다.</summary>
    public void SetParam(TParam param)
    {
        Param = param;
        OnParamChanged();
    }

    /// <summary>Param 이 바뀐 직후. 열기 전 호출이면 이어서 OnOpen 이 호출된다.</summary>
    protected virtual void OnParamChanged() { }
}
