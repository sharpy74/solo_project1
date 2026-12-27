using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;

public class Initial : SceneInstance
{
    public override void PreLoad()
    {
        LoadAsync().Forget();
    }

    protected override void OnStart()
    {
    }

    protected override void Update()
    {
    }

    public override void Release()
    {
    }

    private async UniTaskVoid LoadAsync()
    {
        await Addressables.InitializeAsync(false).Task;

        assetLoader = new InitialSceneAssetLoader();
        if (await assetLoader.LoadAssets() != AssetLoadStatus.Succeeded)
        {
            return;
        }

        GameManager.Instance.LoadScene("Title");
    }
}
