using UnityEngine;

/// <summary>
/// 게임을 켜자마자 필요하고 끝날 때까지 쓰는 에셋. 번들을 받기 전에 로드하므로 앱에 포함된 그룹(로컬)에 있어야 한다.
/// </summary>
public class InitialSceneAssetLoader : SceneAssetLoader
{
    public InitialSceneAssetLoader()
    {
        requests.Add(AssetRequest.Address<GameObject>(nameof(LoadingUI)));
    }
}
