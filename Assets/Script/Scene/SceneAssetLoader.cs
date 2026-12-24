using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

/// <summary>
/// 씬을 시작하기 전에 필요한 에셋을 로드한다. 씬마다 상속해서 생성자에서 requests 를 채운다.
/// 에셋 묶음을 직접 만들어 갖고 있으며, 씬을 나갈 때 SceneInstance 가 Release 를 불러 해제한다.
/// </summary>
public abstract class SceneAssetLoader
{
    protected readonly List<AssetRequest> requests = new List<AssetRequest>(8);

    private readonly AssetScope assets;
    private readonly Action onLoadEndAction;

    public float Percent { get; private set; }

    /// <param name="onLoadEndAction">모두 성공했을 때만 부른다.</param>
    protected SceneAssetLoader(Action onLoadEndAction)
    {
        Debug.Assert(onLoadEndAction != null);

        assets = AssetCache.Instance.CreateScope();
        this.onLoadEndAction = onLoadEndAction;
    }

    public async UniTaskVoid LoadAssets()
    {
        AssetLoadStatus status = await assets.LoadAsync(requests, percent => Percent = percent);

        switch (status)
        {
            case AssetLoadStatus.Succeeded:
                onLoadEndAction.Invoke();
                break;

            case AssetLoadStatus.Failed:
                // 어떤 에셋이 실패했는지는 앞에서 하나씩 로그로 남겼다. 씬을 시작하지 않고 여기서 멈춘다.
                Debug.LogError($"[{GetType().Name}] 에셋 로드에 실패해 씬을 시작하지 않습니다.");
                break;

            case AssetLoadStatus.Canceled:
                // 로드 중에 씬을 나갔다. 이전 씬의 오브젝트를 건드리지 않는다.
                break;
        }
    }

    public void Release()
    {
        assets.Release();
    }
}
