using System;
using UnityEngine;

public class BattleSceneAssetLoader : SceneAssetLoader
{
    // 파티 편성이 생기면 편성 데이터를 참조해서 로딩하는 것으로 변경
    private const string playerAssetName = "Raon";

    public BattleSceneAssetLoader(Action onLoadEndAction) : base(onLoadEndAction)
    {
        requests.Add(AssetRequest.Address<GameObject>(playerAssetName));
    }
}
