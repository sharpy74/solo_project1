using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// 함께 로드하고 함께 해제하는 에셋의 묶음. 씬처럼 수명이 같은 단위로 만든다.
/// 같은 에셋을 다른 묶음도 가지고 있으면, 이 묶음을 해제해도 그 에셋은 남는다.
/// </summary>
public sealed class AssetScope
{
    private readonly AddressableBundleLoader loader;
    private readonly string name;

    // 같은 에셋을 여러 번 요청해도 묶음은 사용 횟수를 1 만 가진다.
    private readonly HashSet<AssetEntry> entries = new HashSet<AssetEntry>();
    private readonly List<AssetLoadOperation> loadingOperations = new List<AssetLoadOperation>(4);

    public string Name => name;
    public bool IsReleased { get; private set; }

    internal AssetScope(AddressableBundleLoader loader, string name)
    {
        this.loader = loader;
        this.name = name;
    }

    /// <summary>
    /// 요청한 에셋을 모두 로드한다. 여러 요청에 겹친 에셋은 하나로 센다.
    /// 하나가 실패해도 나머지는 끝까지 로드하며, 성공한 에셋은 Release 할 때까지 가진다.
    /// 라벨에 에셋이 없는 것은 실패가 아니다. 주소에 에셋이 없으면 실패다.
    /// </summary>
    /// <param name="onProgress">에셋이 하나 끝날 때마다 0~1 의 비율로 부른다. 실패한 에셋도 끝난 것으로 센다.</param>
    public UniTask<AssetLoadStatus> LoadAsync(IReadOnlyList<AssetRequest> requests, Action<float> onProgress = null)
    {
        int count = requests.Count;
        AssetRequest[] copied = new AssetRequest[count];
        for (int i = 0; i < count; i++)
        {
            copied[i] = requests[i];
        }

        return StartLoad(copied, onProgress).Task;
    }

    /// <summary>라벨이 붙은 T 에셋을 모두 로드한다.</summary>
    /// <param name="onLoaded">전부 끝난 뒤 성공한 에셋만 라벨 순서대로 부른다. 취소되면 부르지 않는다.</param>
    public async UniTask<AssetLoadStatus> LoadLabelAsync<T>(string label, Action<T> onLoaded = null) where T : UnityEngine.Object
    {
        AssetLoadOperation operation = StartLoad(new[] { AssetRequest.Label<T>(label) }, null);
        AssetLoadStatus status = await operation.Task;

        if (status == AssetLoadStatus.Canceled || onLoaded == null)
        {
            return status;
        }

        IReadOnlyList<AssetEntry> loadedEntries = operation.Entries;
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
    /// 가진 에셋을 모두 반납한다. 진행 중인 로드는 Canceled 로 끝나고 콜백을 더 부르지 않는다.
    /// 해제한 묶음은 다시 쓸 수 없다.
    /// </summary>
    public void Release()
    {
        Debug.Assert(!IsReleased, $"이미 해제된 묶음입니다. name: {name}");
        IsReleased = true;

        foreach (AssetEntry entry in entries)
        {
            loader.ReleaseEntry(entry);
        }
        entries.Clear();

        // 취소하면 기다리던 코드가 이 자리에서 바로 이어지므로, 반납을 모두 끝낸 뒤에 한다.
        while (loadingOperations.Count > 0)
        {
            int lastIndex = loadingOperations.Count - 1;
            AssetLoadOperation operation = loadingOperations[lastIndex];
            loadingOperations.RemoveAt(lastIndex);
            operation.Cancel();
        }
    }

    internal AssetEntry AcquireEntry(IResourceLocation location, in AssetRequest request)
    {
        AssetEntry entry = loader.AcquireEntry(location, request);
        if (!entries.Add(entry))
        {
            // 이미 이 묶음이 가진 항목이다. 방금 늘린 횟수를 되돌린다.
            loader.ReleaseEntry(entry);
        }

        return entry;
    }

    internal void OnOperationFinished(AssetLoadOperation operation)
    {
        loadingOperations.Remove(operation);
    }

    private AssetLoadOperation StartLoad(AssetRequest[] requests, Action<float> onProgress)
    {
        Debug.Assert(!IsReleased, $"해제된 묶음으로 로드할 수 없습니다. name: {name}");

        AssetLoadOperation operation = new AssetLoadOperation(this, requests, onProgress);
        loadingOperations.Add(operation);
        operation.Start();
        return operation;
    }
}
