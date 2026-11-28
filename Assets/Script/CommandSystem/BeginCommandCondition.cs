using System;

public enum BeginCommandConditionType
{
    None,
    Once,
}

/// <summary>
/// 그래프 시작 가능 여부 조건. 그래프에 지정하지 않으면(null) 항상 시작할 수 있다.
/// </summary>
[Serializable]
public abstract class BeginCommandCondition
{
    /// <summary>
    /// true 면 진행 정책과 무관하게 그래프 완료 시 완료 기록을 저장한다(SavePoint 위치는 저장하지 않음).
    /// </summary>
    public virtual bool RequiresCompletionRecord => false;

    public abstract bool IsBeginAble(CommandGraphData data);
}

/// <summary>한 번 완료된 그래프는 다시 시작하지 않는다. 완료 기록은 진행 저장소에 저장된다.</summary>
[Serializable]
public sealed class OnceBeginCondition : BeginCommandCondition
{
    public override bool RequiresCompletionRecord => true;

    public override bool IsBeginAble(CommandGraphData data)
    {
        return !CommandSystem.IsCompleted(data.Identifier);
    }
}
