using Cysharp.Threading.Tasks;
using UnityEngine;

public class Title : SceneInstance
{
    public override void PreLoad()
    {
        base.PreLoad();
        GameManager.Instance.LoadScene("Battle");
    }

    protected override void OnStart()
    {
        
    }

    private async UniTaskVoid PrepareContentAsync()
    {
        AddressableBundleDownloader downloader = AddressableBundleDownloader.Instance;
        ContentCheckResult result = await downloader.CheckAsync();


    }
}
