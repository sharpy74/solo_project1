using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.Pool;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// 함께 로드하고 함께 해제하는 에셋의 묶음. 씬처럼 수명이 같은 단위로 만든다.
/// 같은 에셋을 다른 묶음도 가지고 있으면, 이 묶음을 해제해도 그 에셋은 남는다.
/// </summary>
public sealed class AssetScope
{
    private readonly AddressableBundleLoader loader;

    // 같은 에셋을 여러 번 요청해도 묶음은 사용 횟수를 1 만 가진다.
    private readonly HashSet<AssetEntry> entries = new HashSet<AssetEntry>();

    public bool IsReleased { get; private set; }

    internal AssetScope(AddressableBundleLoader loader)
    {
        this.loader = loader;
    }

    /// <summary>
    /// 요청한 에셋을 모두 로드한다. 여러 요청에 겹친 에셋은 하나로 센다.
    /// 하나가 실패해도 나머지는 끝까지 로드하며, 성공한 에셋은 Release 할 때까지 가진다.
    /// 라벨에 에셋이 없는 것은 실패가 아니다. 주소에 에셋이 없으면 실패다.
    /// </summary>
    /// <param name="requests">로드가 끝날 때까지 내용을 바꾸지 않는다.</param>
    /// <param name="onProgress">끝난 에셋이 늘어난 프레임마다 0~1 의 비율로 부른다. 실패한 에셋도 끝난 것으로 센다.</param>
    public async UniTask<AssetLoadStatus> LoadAsync(IReadOnlyList<AssetRequest> requests, Action<float> onProgress = null)
    {
        using PooledObject<List<AssetEntry>> pooledEntries = ListPool<AssetEntry>.Get(out List<AssetEntry> loadEntries);

        return await LoadEntriesAsync(requests, loadEntries, onProgress);
    }

    /// <summary>라벨이 붙은 T 에셋을 모두 로드한다.</summary>
    /// <param name="onLoaded">전부 끝난 뒤 성공한 에셋만 라벨 순서대로 부른다. 취소되면 부르지 않는다.</param>
    public async UniTask<AssetLoadStatus> LoadLabelAsync<T>(string label, Action<T> onLoaded = null) where T : UnityEngine.Object
    {
        using PooledObject<List<AssetRequest>> pooledRequests = ListPool<AssetRequest>.Get(out List<AssetRequest> requests);
        using PooledObject<List<AssetEntry>> pooledEntries = ListPool<AssetEntry>.Get(out List<AssetEntry> loadedEntries);

        requests.Add(AssetRequest.Label<T>(label));
        AssetLoadStatus status = await LoadEntriesAsync(requests, loadedEntries, null);

        if (status == AssetLoadStatus.Canceled || onLoaded == null)
        {
            return status;
        }

        int count = loadedEntries.Count;
        for (int i = 0; i < count; i++)
        {
            AssetEntry entry = loadedEntries[i];
            if (entry.IsLoaded)
            {
                onLoaded((T)entry.handle.Result);

                // 콜백 안에서 묶음을 해제하면 남은 핸들은 쓸 수 없다.
                if (IsReleased)
                {
                    return AssetLoadStatus.Canceled;
                }
            }
        }

        return status;
    }

    /// <summary>
    /// 가진 에셋을 모두 반납한다. 진행 중인 로드는 콜백을 더 부르지 않고 다음 프레임에 Canceled 로 끝난다.
    /// 해제한 묶음은 다시 쓸 수 없다.
    /// </summary>
    public void Release()
    {
        Debug.Assert(!IsReleased, "이미 해제된 묶음입니다.");
        IsReleased = true;

        foreach (AssetEntry entry in entries)
        {
            loader.ReleaseEntry(entry);
        }
        entries.Clear();
    }

    /// <summary>
    /// 위치를 한 번만 조회해서 그 목록으로 개수도 세고 로드도 한다.
    /// 핸들을 await 하면 실패가 예외로 오므로, 매 프레임 끝난 수를 확인하고 결과를 상태로 돌려준다.
    /// </summary>
    /// <param name="loadEntries">로드한 항목을 요청 순서대로 담을 빈 목록. 겹친 항목은 처음 나온 자리에 한 번만 들어간다.</param>
    private async UniTask<AssetLoadStatus> LoadEntriesAsync(IReadOnlyList<AssetRequest> requests, List<AssetEntry> loadEntries, Action<float> onProgress)
    {
        Debug.Assert(!IsReleased, "해제된 묶음으로 로드할 수 없습니다.");

        bool hasFailed = false;
        using PooledObject<HashSet<AssetEntry>> pooledSet = HashSetPool<AssetEntry>.Get(out HashSet<AssetEntry> addedEntries);

        int requestCount = requests.Count;
        for (int i = 0; i < requestCount; i++)
        {
            AssetRequest request = requests[i];

            // Addressables 초기화가 끝난 뒤에는 조회가 바로 끝난다.
            AsyncOperationHandle<IList<IResourceLocation>> locationHandle = Addressables.LoadResourceLocationsAsync(request.key, request.assetType);
            while (!locationHandle.IsDone && !IsReleased)
            {
                await UniTask.Yield();
            }

            if (IsReleased)
            {
                Addressables.Release(locationHandle);
                return AssetLoadStatus.Canceled;
            }

            if (!TryAcquireEntries(request, locationHandle, addedEntries, loadEntries))
            {
                hasFailed = true;
            }
            Addressables.Release(locationHandle);
        }

        int totalCount = loadEntries.Count;
        int completedCount = 0;
        while (completedCount < totalCount)
        {
            await UniTask.Yield();

            // 해제했으면 항목의 핸들을 더 볼 수 없으므로 가장 먼저 확인한다.
            if (IsReleased)
            {
                return AssetLoadStatus.Canceled;
            }

            int count = 0;
            for (int i = 0; i < totalCount; i++)
            {
                if (loadEntries[i].isCompleted)
                {
                    ++count;
                }
            }

            if (count != completedCount)
            {
                completedCount = count;
                if (completedCount < totalCount)
                {
                    onProgress?.Invoke((float)completedCount / totalCount);
                }
            }
        }

        // 마지막 진행률 콜백에서 묶음을 해제할 수 있으므로 핸들은 그 전에 확인한다. 실패 로그는 로더가 이미 남겼다.
        for (int i = 0; i < totalCount; i++)
        {
            if (loadEntries[i].IsFailed)
            {
                hasFailed = true;
                break;
            }
        }

        onProgress?.Invoke(1.0f);
        if (IsReleased)
        {
            return AssetLoadStatus.Canceled;
        }

        return hasFailed ? AssetLoadStatus.Failed : AssetLoadStatus.Succeeded;
    }

    /// <summary>조회한 위치의 항목을 묶음에 넣고 로드를 시작한다.</summary>
    /// <returns>조회에 실패했거나 주소에 해당하는 에셋이 없으면 false.</returns>
    private bool TryAcquireEntries(in AssetRequest request, AsyncOperationHandle<IList<IResourceLocation>> locationHandle,
        HashSet<AssetEntry> addedEntries, List<AssetEntry> loadEntries)
    {
        // 카탈로그를 읽지 못하면 조회 자체가 실패한다.
        if (locationHandle.Status != AsyncOperationStatus.Succeeded)
        {
            Debug.LogError($"[AssetScope] 에셋 위치를 조회하지 못했습니다. key: {request.key}, type: {request.assetType.Name}");
            return false;
        }

        IList<IResourceLocation> locations = locationHandle.Result;
        int locationCount = locations.Count;
        if (!request.isLabel)
        {
            if (locationCount == 0)
            {
                Debug.LogError($"[AssetScope] 주소에 해당하는 에셋이 없습니다. address: {request.key}, type: {request.assetType.Name}");
                return false;
            }

            // 주소는 에셋 하나를 뜻한다. 같은 주소가 여러 개면 Addressables 와 같이 첫 번째를 쓴다.
            locationCount = 1;
        }

        for (int i = 0; i < locationCount; i++)
        {
            AssetEntry entry = loader.AcquireEntry(locations[i], request);
            if (!entries.Add(entry))
            {
                // 이미 이 묶음이 가진 항목이다. 방금 늘린 횟수를 되돌린다.
                loader.ReleaseEntry(entry);
            }

            if (addedEntries.Add(entry))
            {
                loadEntries.Add(entry);
            }
        }

        return true;
    }
}
