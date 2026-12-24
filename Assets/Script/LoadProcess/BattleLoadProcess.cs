using System;
using UnityEngine;

public class BattleLoadProcess : PreSceneLoadProcess
{
    public BattleLoadProcess(AssetScope assets, Action onLoadEndAction) : base(assets, onLoadEndAction)
    {
        requests.Add(AssetRequest.Label<GameObject>("IngamePrefab"));
        requests.Add(AssetRequest.Label<GameObject>("IngameUI"));
        requests.Add(AssetRequest.Label<Sprite>("IngameSprite"));
    }
}
