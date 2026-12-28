using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

/// <summary>
/// 씬을 준비하는 동안 화면을 덮고 진행률을 퍼센트로 보여준다.
/// 다운로드는 Title 에서 모두 끝나므로 용량은 표시하지 않는다.
/// </summary>
public class LoadingUI : UIWindowBase<LoadingSequence>
{
    private const int NotShown = -1;

    // 필수 참조
    [Header("Loading")]
    // 게이지 틀 안에서 오른쪽 앵커를 진행률만큼 옮긴다. 양 끝이 둥근 이미지라 Filled 로 자르면 끝 모양이 찌그러진다.
    [SerializeField] private RectTransform gaugeFill;
    [SerializeField] private TextMeshProUGUI progressText;
    // 1초에 채울 수 있는 비율. 에셋이 적으면 진행률이 한 번에 뛰므로 부드럽게 따라가게 한다.
    [SerializeField] private float fillSpeed = 3f;

    private float shownRatio;
    private int shownPercent;

    // 로딩이 끝나면 씬이 닫는다.
    public override bool CanClose => false;

    protected override void OnOpen()
    {
        shownPercent = NotShown;
        SetRatio(0f);
    }

    /// <summary>게이지가 끝까지 찰 때까지 기다린다. 로딩이 성공한 뒤에 부른다.</summary>
    public async UniTask WaitUntilFull()
    {
        while (shownRatio < 1f)
        {
            await UniTask.Yield();
        }
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }

        float ratio = Param.Progress.ratio;

        // 다음 작업으로 넘어가면 진행률이 0 부터 다시 시작하므로 게이지도 바로 되돌린다.
        SetRatio(ratio < shownRatio ? ratio : Mathf.MoveTowards(shownRatio, ratio, fillSpeed * Time.unscaledDeltaTime));
    }

    private void SetRatio(float ratio)
    {
        shownRatio = ratio;
        gaugeFill.anchorMax = new Vector2(ratio, 1f);

        int percent = Mathf.FloorToInt(ratio * 100f);
        if (percent == shownPercent)
        {
            return;
        }

        shownPercent = percent;
        progressText.SetText("{0}%", percent);
    }
}
