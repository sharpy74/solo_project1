using UnityEngine;

/// <summary>전투에 필요한 에셋을 정하는 값. 로드할 것이 늘어나면 여기에 추가한다.</summary>
public readonly struct BattleLoadParameter
{
    /// <summary>전투에 나올 플레이어의 주소. 같은 주소가 겹쳐도 에셋은 한 번만 로드한다.</summary>
    public readonly string[] partyAssetNames;

    public BattleLoadParameter(string[] partyAssetNames)
    {
        this.partyAssetNames = partyAssetNames;
    }
}

public class BattleSceneAssetLoader : SceneAssetLoader
{
    public BattleSceneAssetLoader(in BattleLoadParameter parameter)
    {
        string[] partyAssetNames = parameter.partyAssetNames;
        int count = partyAssetNames.Length;
        for (int i = 0; i < count; i++)
        {
            requests.Add(AssetRequest.Address<GameObject>(partyAssetNames[i]));
        }
    }
}
