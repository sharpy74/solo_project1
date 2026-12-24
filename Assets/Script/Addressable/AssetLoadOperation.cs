using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// 묶음의 로드 요청 한 번. 위치를 한 번만 조회해서 그 목록으로 개수도 세고 로드도 한다.
/// 핸들을 await 하면 실패가 예외로 오므로, 완료 콜백으로 남은 수를 세고 결과를 상태로 돌려준다.
/// </summary>
internal sealed class AssetLoadOperation
{
    private readonly AssetScope scope;
    private readonly AssetRequest[] requests;
    private readonly Action<float> onProgress;
    private readonly UniTaskCompletionSource<AssetLoadStatus> completionSource = new UniTaskCompletionSource<AssetLoadStatus>();

    // 요청 순서대로, 겹친 항목은 처음 나온 자리에 한 번만 들어간다.
    private readonly List<AssetEntry> entries = new List<AssetEntry>(16);

    private AsyncOperationHandle<IList<IResourceLocation>>[] locationHandles;
    private int remainingLocationCount;
    private int completedEntryCount;
    private bool hasFailed;
    private bool isFinished;

    public UniTask<AssetLoadStatus> Task => completionSource.Task;
    public IReadOnlyList<AssetEntry> Entries => entries;

    public AssetLoadOperation(AssetScope scope, AssetRequest[] requests, Action<float> onProgress)
    {
        this.scope = scope;
        this.requests = requests;
        this.onProgress = onProgress;
    }

    public void Start()
    {
        int count = requests.Length;
        if (count == 0)
        {
            Finish();
            return;
        }

        remainingLocationCount = count;
        locationHandles = new AsyncOperationHandle<IList<IResourceLocation>>[count];
        for (int i = 0; i < count; i++)
        {
            locationHandles[i] = Addressables.LoadResourceLocationsAsync(requests[i].key, requests[i].assetType);
        }

        // 완료 콜백은 등록하는 자리에서 불리지 않고 나중에 온다.
        for (int i = 0; i < count; i++)
        {
            locationHandles[i].Completed += OnLocationsLoaded;
        }
    }

    /// <summary>묶음이 해제될 때 부른다. 항목은 묶음이 반납하므로 여기서는 조회 핸들만 해제한다.</summary>
    public void Cancel()
    {
        isFinished = true;
        ReleaseLocationHandles();
        completionSource.TrySetResult(AssetLoadStatus.Canceled);
    }

    private void OnLocationsLoaded(AsyncOperationHandle<IList<IResourceLocation>> handle)
    {
        if (isFinished)
        {
            return;
        }

        --remainingLocationCount;
        if (remainingLocationCount == 0)
        {
            LoadEntries();
        }
    }

    private void LoadEntries()
    {
        HashSet<AssetEntry> addedEntries = new HashSet<AssetEntry>();

        int requestCount = requests.Length;
        for (int i = 0; i < requestCount; i++)
        {
            ref readonly AssetRequest request = ref requests[i];
            AsyncOperationHandle<IList<IResourceLocation>> locationHandle = locationHandles[i];

            // 카탈로그를 읽지 못하면 조회 자체가 실패한다.
            if (locationHandle.Status != AsyncOperationStatus.Succeeded)
            {
                hasFailed = true;
                Debug.LogError($"[AssetScope] 에셋 위치를 조회하지 못했습니다. scope: {scope.Name}, key: {request.key}, type: {request.assetType.Name}");
                continue;
            }

            IList<IResourceLocation> locations = locationHandle.Result;
            int locationCount = locations.Count;
            if (!request.isLabel)
            {
                if (locationCount == 0)
                {
                    hasFailed = true;
                    Debug.LogError($"[AssetScope] 주소에 해당하는 에셋이 없습니다. scope: {scope.Name}, address: {request.key}, type: {request.assetType.Name}");
                    continue;
                }

                // 주소는 에셋 하나를 뜻한다. 같은 주소가 여러 개면 Addressables 와 같이 첫 번째를 쓴다.
                locationCount = 1;
            }

            for (int j = 0; j < locationCount; j++)
            {
                AssetEntry entry = scope.AcquireEntry(locations[j], request);
                if (addedEntries.Add(entry))
                {
                    entries.Add(entry);
                }
            }
        }

        ReleaseLocationHandles();

        int entryCount = entries.Count;
        if (entryCount == 0)
        {
            Finish();
            return;
        }

        Action<AsyncOperationHandle> onEntryCompleted = OnEntryCompleted;
        for (int i = 0; i < entryCount; i++)
        {
            entries[i].handle.Completed += onEntryCompleted;
        }
    }

    private void OnEntryCompleted(AsyncOperationHandle handle)
    {
        if (isFinished)
        {
            return;
        }

        // 실패 로그는 로더가 이미 남겼다.
        if (handle.Status == AsyncOperationStatus.Failed)
        {
            hasFailed = true;
        }

        ++completedEntryCount;
        if (completedEntryCount == entries.Count)
        {
            Finish();
        }
        else
        {
            onProgress?.Invoke((float)completedEntryCount / entries.Count);
        }
    }

    private void Finish()
    {
        onProgress?.Invoke(1.0f);

        // 진행률 콜백 안에서 묶음을 해제했으면 이미 Canceled 로 끝났다.
        if (isFinished)
        {
            return;
        }

        isFinished = true;
        scope.OnOperationFinished(this);
        completionSource.TrySetResult(hasFailed ? AssetLoadStatus.Failed : AssetLoadStatus.Succeeded);
    }

    private void ReleaseLocationHandles()
    {
        // 조회를 시작하지 않았거나 이미 해제했으면 null 이다(의도된 상태).
        if (locationHandles == null)
        {
            return;
        }

        int count = locationHandles.Length;
        for (int i = 0; i < count; i++)
        {
            Addressables.Release(locationHandles[i]);
        }
        locationHandles = null;
    }
}
