using Cysharp.Threading.Tasks;
using UnityEngine;

public class Title : SceneInstance
{
    public override void PreLoad()
    {
        base.PreLoad();
        PrepareContentAsync().Forget();
    }

    protected override void OnStart()
    {
        
    }

    /// <summary>번들을 준비하고 모든 씬에서 쓰는 데이터를 로드한 뒤 Battle 로 넘어간다. 다음 씬은 이것이 끝났다고 보고 바로 쓴다.</summary>
    private async UniTaskVoid PrepareContentAsync()
    {
        AddressableBundleDownloader downloader = AddressableBundleDownloader.Instance;
        ContentCheckResult result = await downloader.CheckAsync();
        if (!result.isSucceeded || !await downloader.DownloadAsync())
        {
            // 원인은 downloader 가 로그로 남긴다. 실패 안내와 재시도는 TitleUI 를 연결할 때 추가한다.
            return;
        }

        if (!await CommandSystem.LoadGraphDatasAsync())
        {
            // 다시 시도할 때는 여기부터 한다. 이미 준비된 번들을 CheckAsync 로 다시 확인할 수 없다.
            return;
        }

        GameManager.Instance.LoadScene("Battle");
    }
}
