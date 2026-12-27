using Cysharp.Threading.Tasks;

/// <summary>씬이 쓸 에셋을 로드한다. 해제는 SceneInstance 가 한다.</summary>
public sealed class AssetLoadStep : PercentLoadingStep
{
    private readonly SceneAssetLoader assetLoader;

    public override float Ratio => assetLoader.Percent;

    public AssetLoadStep(SceneAssetLoader assetLoader)
    {
        this.assetLoader = assetLoader;
    }

    public override async UniTask<bool> RunAsync()
    {
        AssetLoadStatus status = await assetLoader.LoadAssets();
        Debug.Assert(status != AssetLoadStatus.Canceled, "로딩 중에는 씬을 나갈 수 없습니다.");

        return status == AssetLoadStatus.Succeeded;
    }
}
