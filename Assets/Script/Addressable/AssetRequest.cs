using System;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// 로드 요청 하나. 주소 또는 라벨과, 로드할 타입을 가진다.
/// 타입은 GameObject, Sprite 처럼 구체적으로 지정한다. UnityEngine.Object 로 조회하면 에디터와 빌드의 개수가 다르다.
/// </summary>
public readonly struct AssetRequest
{
    internal readonly string key;
    internal readonly bool isLabel;
    internal readonly Type assetType;

    /// <summary>타입을 모르는 쪽에서 assetType 으로 로드를 시작하기 위한 함수. 타입마다 하나를 공유한다.</summary>
    internal readonly Func<IResourceLocation, AsyncOperationHandle> startLoad;

    private AssetRequest(string key, bool isLabel, Type assetType, Func<IResourceLocation, AsyncOperationHandle> startLoad)
    {
        Debug.Assert(!string.IsNullOrEmpty(key), "주소나 라벨이 비어 있습니다.");
        Debug.Assert(assetType != typeof(UnityEngine.Object), $"구체적인 타입으로 요청해야 합니다. key: {key}");

        this.key = key;
        this.isLabel = isLabel;
        this.assetType = assetType;
        this.startLoad = startLoad;
    }

    public static AssetRequest Address<T>(string address) where T : UnityEngine.Object
    {
        return new AssetRequest(address, false, typeof(T), Loader<T>.START_LOAD);
    }

    public static AssetRequest Label<T>(string label) where T : UnityEngine.Object
    {
        return new AssetRequest(label, true, typeof(T), Loader<T>.START_LOAD);
    }

    private static class Loader<T> where T : UnityEngine.Object
    {
        public static readonly Func<IResourceLocation, AsyncOperationHandle> START_LOAD =
            location => Addressables.LoadAssetAsync<T>(location);
    }
}
