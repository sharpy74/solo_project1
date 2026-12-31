using UnityEngine;

/// <summary>전투에 필요한 에셋을 정하는 값. 로드할 것이 늘어나면 여기에 추가한다.</summary>
public readonly struct BattleLoadParameter
{
    /// <summary>전투에 나올 플레이어의 주소. 같은 주소가 겹쳐도 에셋은 한 번만 로드한다.</summary>
    public readonly string[] partyAssetNames;

    /// <summary>전투에 나올 적의 주소.</summary>
    public readonly string[] enemyAssetNames;

    public BattleLoadParameter(string[] partyAssetNames, string[] enemyAssetNames)
    {
        this.partyAssetNames = partyAssetNames;
        this.enemyAssetNames = enemyAssetNames;
    }
}

public class BattleSceneAssetLoader : SceneAssetLoader
{
    public const string PartyCombatStatName = "PartyCombatStat";

    public BattleSceneAssetLoader(in BattleLoadParameter parameter)
    {
        requests.Add(AssetRequest.Address<PartyCombatStat>(PartyCombatStatName));
        requests.Add(AssetRequest.Address<GameObject>(nameof(HUD)));

        AddPrefabs(parameter.partyAssetNames);
        AddPrefabs(parameter.enemyAssetNames);
    }

    private void AddPrefabs(string[] assetNames)
    {
        int count = assetNames.Length;
        for (int i = 0; i < count; i++)
        {
            requests.Add(AssetRequest.Address<GameObject>(assetNames[i]));
        }
    }
}
