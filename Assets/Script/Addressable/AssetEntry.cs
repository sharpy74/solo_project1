using System;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// 캐시 항목 하나. 주소와 요청한 타입의 조합마다 하나씩 있다.
/// 만들고 해제하는 것은 AddressableBundleLoader 만 한다.
/// </summary>
internal sealed class AssetEntry
{
    public readonly IResourceLocation location;
    public readonly string address;
    public readonly Type assetType;
    public readonly AsyncOperationHandle handle;

    /// <summary>이 항목을 가진 묶음의 수. 0 이 되면 핸들을 해제하며, 그 뒤에는 handle 을 쓸 수 없다.</summary>
    public int useCount;

    /// <summary>같은 주소를 다른 타입으로 로드한 다음 항목. 없으면 null(의도된 상태).</summary>
    public AssetEntry next;

    /// <summary>캐시에서 조회되는지. 로드에 실패하면 가진 묶음이 남아 있어도 false 다.</summary>
    public bool isCached;

    /// <summary>로드가 끝나고 로더의 처리(실패 로그, 캐시 제거)까지 마쳤는지. 묶음은 핸들 대신 이 값으로 완료를 확인한다.</summary>
    public bool isCompleted;

    public bool IsLoaded => handle.IsDone && handle.Status == AsyncOperationStatus.Succeeded;
    public bool IsFailed => handle.IsDone && handle.Status == AsyncOperationStatus.Failed;

    public AssetEntry(IResourceLocation location, Type assetType, AsyncOperationHandle handle)
    {
        this.location = location;
        address = location.PrimaryKey;
        this.assetType = assetType;
        this.handle = handle;
    }
}
