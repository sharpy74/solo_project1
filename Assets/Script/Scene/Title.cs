using Cysharp.Threading.Tasks;
using UnityEngine;

public class Title : SceneInstance
{
    private TitleUI titleUI;

    // 콘텐츠를 확인하거나 버튼을 기다리는 동안에는 보여줄 진행률이 없어 null 이다(의도된 상태).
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
        // 이미 준비를 마쳤으면 전투 로딩에 실패해 돌아온 것이다. 바로 넘어가면 실패를 끝없이 반복하므로 시작 버튼을 기다린다.
        bool isReturned = AddressableBundleDownloader.Instance.State == ContentState.Ready;

        while (!await TryPrepareAsync())
        {
            loading = null;
            await titleUI.WaitForAction(TitlePhase.Failed);
        }

        if (isReturned)
        {
            loading = null;
            await titleUI.WaitForAction(TitlePhase.Ready);
        }

        GameManager.Instance.LoadScene("Battle");
    }

    /// <summary>아직 끝나지 않은 준비만 한다. 끝난 다운로드와 데이터 로드는 다시 부를 수 없다.</summary>
    /// <returns>하나라도 실패하면 false. 다시 부르면 실패한 것부터 한다.</returns>
    private async UniTask<bool> TryPrepareAsync()
    {
        AddressableBundleDownloader downloader = AddressableBundleDownloader.Instance;
        bool needsDownload = downloader.State != ContentState.Ready;
        bool needsData = !CommandSystem.IsDataLoaded;
        if (!needsDownload && !needsData)
        {
            return true;
        }

        LoadingSequence sequence = new LoadingSequence();
        if (needsDownload)
        {
            titleUI.SetPhase(TitlePhase.Checking);
            ContentCheckResult result = await downloader.CheckAsync();
            if (!result.isSucceeded)
            {
                return false;
            }

            sequence.Add(new ContentDownloadStep(result.downloadBytes));
        }
        if (needsData)
        {
            sequence.Add(new CommandDataStep());
        }

        loading = sequence;
        return await loading.RunAsync();
    }
}
