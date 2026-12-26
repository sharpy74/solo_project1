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

    /// <summary>콘텐츠를 준비한 뒤 Battle 로 넘어간다. 이것이 끝나야 다음 씬에서 에셋을 로드할 수 있다.</summary>
    private async UniTaskVoid PrepareContentAsync()
    {
        AddressableBundleDownloader downloader = AddressableBundleDownloader.Instance;
        ContentCheckResult result = await downloader.CheckAsync();
        if (!result.isSucceeded || !await downloader.DownloadAsync())
        {
            // 원인은 downloader 가 로그로 남긴다. 실패 안내와 재시도는 TitleUI 를 연결할 때 추가한다.
            return;
        }

        GameManager.Instance.LoadScene("Battle");
    }
}
