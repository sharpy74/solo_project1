using System;
using UnityEngine;

public class BattleSceneAssetLoader : SceneAssetLoader
{
    public BattleSceneAssetLoader(Action onLoadEndAction) : base(onLoadEndAction)
    {
    }
}
