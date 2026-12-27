using System;
using Cysharp.Threading.Tasks;

/// <summary>번들을 받고 검증한다. CheckAsync 가 성공한 뒤에 쓴다. 받을 것이 없어도 검증하려면 실행해야 한다.</summary>
public sealed class ContentDownloadStep : ByteLoadingStep
{
    private readonly Action<long, long> onProgress;

    private long receivedBytes;
    private long totalBytes;

    public override long ReceivedBytes => receivedBytes;
    public override long TotalBytes => totalBytes;

    /// <param name="downloadBytes">CheckAsync 가 구한 받아야 할 용량. 다운로드가 시작되기 전에 보여준다.</param>
    public ContentDownloadStep(long downloadBytes)
    {
        totalBytes = downloadBytes;
        onProgress = OnProgress;
    }

    public override UniTask<bool> RunAsync()
    {
        return AddressableBundleDownloader.Instance.DownloadAsync(onProgress);
    }

    private void OnProgress(long receivedBytes, long totalBytes)
    {
        this.receivedBytes = receivedBytes;
        this.totalBytes = totalBytes;
    }
}
