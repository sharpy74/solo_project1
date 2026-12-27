using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum TitlePhase
{
    Checking,
    Downloading,
    Loading,

    /// <summary>준비에 실패했다. 다시 시도 버튼을 보여준다.</summary>
    Failed,

    /// <summary>준비가 끝났다. 시작 버튼을 보여준다.</summary>
    Ready,
}

/// <summary>
/// 콘텐츠를 준비하는 동안의 진행률을 보여준다. 다운로드는 용량으로, 나머지는 퍼센트로 표시한다.
/// 번들을 받기 전에 보여야 하므로 UIController 로 열지 않고 Title 씬에 직접 둔다.
/// </summary>
public class TitleUI : UIWindowBase
{
    private const string CheckingText = "Checking for updates";
    private const string DownloadingText = "Downloading";
    private const string LoadingText = "Loading";
    private const string FailedText = "Failed to load. Please try again.";

    private const string RetryButtonText = "Retry";
    private const string StartButtonText = "Start";

    // 용량은 0.1MB 단위로 표시한다.
    private const long BytesPerTenthMegabyte = 1024 * 1024 / 10;

    private const long NotShown = -1;

    // 필수 참조
    [Header("Title")]
    [SerializeField] private TextMeshProUGUI phaseText;
    [SerializeField] private TextMeshProUGUI progressText;
    [SerializeField] private GameObject gaugeRoot;
    // 게이지 틀 안에서 오른쪽 앵커를 진행률만큼 옮긴다. 양 끝이 둥근 이미지라 Filled 로 자르면 끝 모양이 찌그러진다.
    [SerializeField] private RectTransform gaugeFill;
    [SerializeField] private Button actionButton;
    [SerializeField] private TextMeshProUGUI actionButtonText;

    public TitlePhase Phase { get; private set; }

    // 지금 글자로 표시 중인 값. 값이 바뀔 때만 글자를 갱신하는 데 쓴다.
    private long shownProgress = NotShown;
    private long shownTotal = NotShown;

    protected override void OnInitialize()
    {
        SetPhase(TitlePhase.Checking);
    }

    /// <summary>진행률에 맞는 단계로 바꾸고 표시한다. 로딩하는 동안 매 프레임 부른다.</summary>
    public void SetProgress(in LoadingProgress progress)
    {
        bool isDownloading = progress.totalBytes > 0;
        TitlePhase phase = isDownloading ? TitlePhase.Downloading : TitlePhase.Loading;
        if (Phase != phase)
        {
            SetPhase(phase);
        }

        SetGauge(progress.ratio);
        if (isDownloading)
        {
            SetDownloadText(progress.receivedBytes, progress.totalBytes);
        }
        else
        {
            SetPercentText(progress.ratio);
        }
    }

    /// <summary>실패나 시작 화면을 보여주고 버튼을 누를 때까지 기다린다.</summary>
    /// <param name="phase">Failed 또는 Ready.</param>
    public async UniTask WaitForAction(TitlePhase phase)
    {
        Debug.Assert(HasAction(phase), $"버튼이 없는 단계. phase: {phase}");

        SetPhase(phase);
        actionButtonText.text = phase == TitlePhase.Failed ? RetryButtonText : StartButtonText;
        await actionButton.OnClickAsync();
    }

    /// <summary>단계를 바꾸고 게이지를 0 으로 되돌린다. 다시 시도할 때도 부른다.</summary>
    public void SetPhase(TitlePhase phase)
    {
        Phase = phase;
        phaseText.text = GetPhaseText(phase);

        shownProgress = NotShown;
        shownTotal = NotShown;
        progressText.text = string.Empty;
        SetGauge(0f);
        gaugeRoot.SetActive(phase == TitlePhase.Downloading || phase == TitlePhase.Loading);
        actionButton.gameObject.SetActive(HasAction(phase));
    }

    private static bool HasAction(TitlePhase phase)
    {
        return phase == TitlePhase.Failed || phase == TitlePhase.Ready;
    }

    private void SetGauge(float ratio)
    {
        gaugeFill.anchorMax = new Vector2(ratio, 1f);
    }

    private void SetDownloadText(long receivedBytes, long totalBytes)
    {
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

    private void SetPercentText(float ratio)
    {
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

            case TitlePhase.Failed:
                return FailedText;

            case TitlePhase.Ready:
                return string.Empty;

            default:
                Debug.Assert(false, $"문구가 없는 단계. phase: {phase}");
                return string.Empty;
        }
    }
}
