using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum TitlePhase
{
    Checking,
    Downloading,
    Loading,
}

public class TitleUI : UIWindowBase
{
    private const string CheckingText = "콘텐츠 확인 중";
    private const string DownloadingText = "다운로드 중";
    private const string LoadingText = "불러오는 중";

    // 용량은 0.1MB 단위로 표시한다.
    private const long BytesPerTenthMegabyte = 1024 * 1024 / 10;

    private const long NotShown = -1;

    // 필수 참조
    [Header("Title")]
    [SerializeField] private TextMeshProUGUI phaseText;
    [SerializeField] private TextMeshProUGUI progressText;
    [SerializeField] private GameObject gaugeRoot;
    // Image Type 은 Filled. 스프라이트가 없으면 fillAmount 가 적용되지 않는다.
    [SerializeField] private Image gauge;

    public TitlePhase Phase { get; private set; }

    // 지금 글자로 표시 중인 값. 값이 바뀔 때만 글자를 갱신하는 데 쓴다.
    private long shownProgress = NotShown;
    private long shownTotal = NotShown;

    protected override void OnInitialize()
    {
        SetPhase(TitlePhase.Checking);
    }

    /// <summary>단계를 바꾸고 게이지를 0 으로 되돌린다. 다시 시도할 때도 부른다.</summary>
    public void SetPhase(TitlePhase phase)
    {
        Phase = phase;
        phaseText.text = GetPhaseText(phase);

        shownProgress = NotShown;
        shownTotal = NotShown;
        progressText.text = string.Empty;
        gauge.fillAmount = 0f;
        gaugeRoot.SetActive(phase != TitlePhase.Checking);
    }

    /// <summary>다운로드 진행률을 표시한다. AddressableBundleDownloader.DownloadAsync 의 콜백으로 바로 넘길 수 있다.</summary>
    public void SetDownloadProgress(long receivedBytes, long totalBytes)
    {
        Debug.Assert(Phase == TitlePhase.Downloading, $"다운로드 단계가 아님. phase: {Phase}");
        Debug.Assert(totalBytes > 0, "전체 용량이 0 이하");

        gauge.fillAmount = (float)((double)receivedBytes / totalBytes);

        long received = receivedBytes / BytesPerTenthMegabyte;
        long total = totalBytes / BytesPerTenthMegabyte;
        if (received == shownProgress && total == shownTotal)
        {
            return;
        }

        shownProgress = received;
        shownTotal = total;
        progressText.SetText("{0:1} / {1:1} MB", received * 0.1f, total * 0.1f);
    }

    /// <summary>에셋 로드 진행률을 표시한다. AssetScope.LoadAsync 의 콜백으로 바로 넘길 수 있다.</summary>
    /// <param name="ratio">0 ~ 1.</param>
    public void SetLoadProgress(float ratio)
    {
        Debug.Assert(Phase == TitlePhase.Loading, $"로드 단계가 아님. phase: {Phase}");

        gauge.fillAmount = ratio;

        int percent = Mathf.FloorToInt(ratio * 100f);
        if (percent == shownProgress)
        {
            return;
        }

        shownProgress = percent;
        progressText.SetText("{0}%", percent);
    }

    private static string GetPhaseText(TitlePhase phase)
    {
        switch (phase)
        {
            case TitlePhase.Checking:
                return CheckingText;

            case TitlePhase.Downloading:
                return DownloadingText;

            case TitlePhase.Loading:
                return LoadingText;

            default:
                Debug.Assert(false, $"문구가 없는 단계. phase: {phase}");
                return string.Empty;
        }
    }
}
