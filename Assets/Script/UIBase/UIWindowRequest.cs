using System.Collections.Generic;

/// <summary>차례로 띄울 창의 요청. 창 인스턴스가 아니라 "무엇을 어떤 데이터로 띄울지"를 보관한다.</summary>

public enum AppearPriority
{
    VeryHigh,
    High,
    Normal,
    Low,
    VeryLow,
}

public abstract class UIWindowRequest
{
    public AppearPriority Priority { get; }
    // null 이면 프리팹의 기본 층을 쓴다.
    public UIWindowLayer? Layer { get; }
    public uint SequenceID { get; }

    protected UIWindowRequest(UIWindowLayer? layer, AppearPriority priority, uint sequenceID)
    {
        Layer = layer;
        Priority = priority;
        SequenceID = sequenceID;
    }

    public abstract UIWindowBase OpenOrNull(UIController controller);
}

public sealed class UIWindowRequest<TWindow> : UIWindowRequest where TWindow : UIWindowBase
{
    public UIWindowRequest(UIWindowLayer? layer, AppearPriority priority, uint sequenceID) : base(layer, priority, sequenceID) { }

    public override UIWindowBase OpenOrNull(UIController controller) => controller.OpenOrNull<TWindow>(Layer);
}

public sealed class UIWindowRequest<TWindow, TParam> : UIWindowRequest where TWindow : UIWindowBase<TParam>
{
    private readonly TParam param;

    public UIWindowRequest(TParam param, UIWindowLayer? layer, AppearPriority priority, uint sequenceID) : base(layer, priority, sequenceID)
    {
        this.param = param;
    }

    public override UIWindowBase OpenOrNull(UIController controller) => controller.OpenOrNull<TWindow, TParam>(param, Layer);
}

/// <summary>우선순위가 높은 요청부터, 같으면 먼저 들어온 요청부터 꺼낸다.</summary>
public class UIWindowRequestComparer : IComparer<UIWindowRequest>
{
    public int Compare(UIWindowRequest x, UIWindowRequest y)
    {
        int result = ((int)x.Priority).CompareTo((int)y.Priority);
        return result != 0 ? result : x.SequenceID.CompareTo(y.SequenceID);
    }
}
