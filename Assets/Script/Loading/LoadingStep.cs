using Cysharp.Threading.Tasks;

/// <summary>
/// 로딩 작업 하나. LoadingSequence 가 차례로 실행한다.
/// 직접 상속하지 않고, 보여줄 단위에 맞게 PercentLoadingStep 이나 ByteLoadingStep 을 상속한다.
/// </summary>
public abstract class LoadingStep
{
    public abstract LoadingProgress Progress { get; }

    /// <summary>한 번만 부른다.</summary>
    /// <returns>실패하면 false. 원인은 실패한 쪽이 로그로 남긴다.</returns>
    public abstract UniTask<bool> RunAsync();
}

/// <summary>비율로 보여주는 작업.</summary>
public abstract class PercentLoadingStep : LoadingStep
{
    public sealed override LoadingProgress Progress => new LoadingProgress(Ratio);

    /// <summary>0 ~ 1. 줄어들지 않아야 하고, 성공하면 1 로 끝나야 한다. 로딩 화면이 1 이 될 때까지 기다린다.</summary>
    public abstract float Ratio { get; }
}

/// <summary>용량으로 보여주는 작업.</summary>
public abstract class ByteLoadingStep : LoadingStep
{
    public sealed override LoadingProgress Progress => new LoadingProgress(ReceivedBytes, TotalBytes);

    public abstract long ReceivedBytes { get; }

    /// <summary>받아야 할 용량. 받을 것이 없으면 0 이다.</summary>
    public abstract long TotalBytes { get; }
}
