using Cysharp.Threading.Tasks;

public class Title : SceneInstance
{
    public override void PreLoad()
    {
        // base.PreLoad 전에는 SceneInstance.Update 가 쓰는 값이 없으므로 준비가 끝날 때까지 끈다.
        enabled = false;

        PrepareContentAsync().Forget();
    }

    /// <summary>
    /// 모든 번들을 받고 검증한 뒤에 씬을 준비한다. 에셋을 로드하는 코드는 모두 이 뒤에 실행되므로 다운로드를 신경 쓰지 않는다.
    /// 용량을 알리거나 다시 시도하는 화면은 아직 없다. 창 프리팹도 번들에 있으므로 그 화면은 Title 씬에 직접 두어야 한다.
    /// </summary>
    private async UniTaskVoid PrepareContentAsync()
    {
        AddressableBundleDownloader downloader = AddressableBundleDownloader.Instance;
        ContentCheckResult result = await downloader.CheckAsync();
        if (!result.isSucceeded || !await downloader.DownloadAsync())
        {
            Debug.LogError("[Title] 콘텐츠를 준비하지 못해 게임을 시작하지 않습니다.");
            return;
        }

        // 여기서 CommandSystem 이 데이터 로드를 시작한다.
        base.PreLoad();
        enabled = true;

        OnStart();
    }

    protected override void OnStart()
    {
        base.OnStart();

        PlayData.InsertAdvanceData(new CreateInAdvanceData("Player", 1, ObjectType.BattleUnit));
        PlayData.InsertAdvanceData(new CreateInAdvanceData("Golem_1", 32, ObjectType.BattleUnit));
        PlayData.InsertAdvanceData(new CreateInAdvanceData("ActionObject", 64, ObjectType.ActionObject));

        GameManager.Instance.LoadScene("Battle");
    }
}
