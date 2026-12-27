using Cysharp.Threading.Tasks;
using UnityEngine;

public class Title : SceneInstance
{
    private TitleUI titleUI;

    // 콘텐츠를 확인하는 동안에는 보여줄 진행률이 없어 null 이다(의도된 상태).
    private LoadingSequence loading;

    public override void PreLoad()
    {
        base.PreLoad();

        titleUI = UIController.GetComponentInChildren<TitleUI>();
        Debug.Assert(titleUI != null, "Title 씬에 TitleUI 가 없습니다.");
        titleUI.Initialize(0, null);
        titleUI.SetSorting(UIWindowLayer.HUD, (int)UIWindowLayer.HUD);
        titleUI.OpenImmediate();

        PrepareContentAsync().Forget();
    }

    protected override void OnStart()
    {
        
    }

    protected override void Update()
    {
        base.Update();

        if (loading != null)
        {
            titleUI.SetProgress(loading.Progress);
        }
    }

    public override void Release()
    {
        // UIController 로 열지 않았으므로 직접 해제한다.
        titleUI.Release();

        base.Release();
    }

    /// <summary>번들을 준비하고 모든 씬에서 쓰는 데이터를 로드한 뒤 Battle 로 넘어간다. 다음 씬은 이것이 끝났다고 보고 바로 쓴다.</summary>
    private async UniTaskVoid PrepareContentAsync()
    {
        ContentCheckResult result = await AddressableBundleDownloader.Instance.CheckAsync();
        if (!result.isSucceeded)
        {
            // TODO: 실패 안내와 재시도를 추가한다. 원인은 실패한 쪽이 로그로 남긴다.
            return;
        }

        loading = new LoadingSequence();
        loading.Add(new ContentDownloadStep(result.downloadBytes));
        loading.Add(new CommandDataStep());

        if (!await loading.RunAsync())
        {
            // TODO: 재시도는 실패한 작업부터 한다. 이미 끝난 다운로드를 다시 확인하면 Assert 가 난다.
            return;
        }

        GameManager.Instance.LoadScene("Battle");
    }
}
