/// <summary>로딩 화면에 보여줄 값. totalBytes 가 0 보다 크면 용량으로, 아니면 퍼센트로 보여준다.</summary>
public readonly struct LoadingProgress
{
    /// <summary>게이지에 쓰는 0 ~ 1.</summary>
    public readonly float ratio;

    /// <summary>받은 용량.</summary>
    public readonly long receivedBytes;

    /// <summary>받아야 할 용량. 용량으로 보여주는 작업이 아니거나 받을 것이 없으면 0 이다.</summary>
    public readonly long totalBytes;

    public LoadingProgress(float ratio)
    {
        this.ratio = ratio;
        receivedBytes = 0;
        totalBytes = 0;
    }

    public LoadingProgress(long receivedBytes, long totalBytes)
    {
        ratio = totalBytes > 0 ? (float)((double)receivedBytes / totalBytes) : 0f;
        this.receivedBytes = receivedBytes;
        this.totalBytes = totalBytes;
    }
}
