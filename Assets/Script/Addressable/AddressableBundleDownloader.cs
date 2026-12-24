using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.Networking;
using UnityEngine.Pool;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.ResourceManagement.Util;

public enum ContentState
{
    /// <summary>아직 확인을 시작하지 않았다.</summary>
    NotStarted,

    /// <summary>확인하거나 다운로드하는 중이다. 이때만 번들을 다운로드할 수 있다.</summary>
    Preparing,

    /// <summary>모든 번들이 카탈로그와 같은 버전으로 준비됐다. 로드할 수 있다.</summary>
    Ready,

    /// <summary>확인이나 다운로드에 실패했다. CheckAsync 부터 다시 시도할 수 있다.</summary>
    Failed,
}

public readonly struct ContentCheckResult
{
    public readonly bool isSucceeded;

    /// <summary>받아야 할 용량. 0 이어도 DownloadAsync 를 불러 검증을 마쳐야 한다.</summary>
    public readonly long downloadBytes;

    public ContentCheckResult(bool isSucceeded, long downloadBytes)
    {
        this.isSucceeded = isSucceeded;
        this.downloadBytes = downloadBytes;
    }
}

/// <summary>
/// 게임을 시작할 때 원격 카탈로그를 갱신하고 모든 번들을 받아 검증한다.
/// CheckAsync → DownloadAsync 순서로 부르며, Ready 가 된 뒤에는 번들을 다운로드하지 않는다.
/// 모든 그룹이 로컬이면 받을 것이 없어 바로 Ready 가 된다.
/// Ready 가 되면 Addressables.WebRequestOverride 를 바꾸므로, 인증 헤더 등은 그 전에만 넣을 수 있다.
/// </summary>
public sealed class AddressableBundleDownloader : Singleton<AddressableBundleDownloader>
{
    private readonly List<IResourceLocation> bundleLocations = new List<IResourceLocation>(64);

    public ContentState State { get; private set; }

    /// <summary>카탈로그를 갱신하고 받아야 할 용량을 구한다. Addressables 를 쓰는 다른 코드보다 먼저 부른다.</summary>
    public async UniTask<ContentCheckResult> CheckAsync()
    {
        Debug.Assert(State == ContentState.NotStarted || State == ContentState.Failed, $"이미 준비를 시작했습니다. state: {State}");
        State = ContentState.Preparing;
        bundleLocations.Clear();

        if (!await InitializeAsync() || !await UpdateCatalogsAsync())
        {
            State = ContentState.Failed;
            return new ContentCheckResult(false, 0);
        }

        CollectBundleLocations();
        return new ContentCheckResult(true, GetRequiredBytes());
    }

    /// <summary>
    /// 모든 번들을 받고 검증한다. 이미 캐시에 있는 번들도 CRC 를 확인하며, 손상됐으면 다시 받는다.
    /// 실패하면 CheckAsync 부터 다시 부른다. 그때까지 받은 번들은 다시 받지 않는다.
    /// </summary>
    /// <param name="onProgress">받은 바이트와 전체 바이트. 받을 것이 없으면 부르지 않는다.</param>
    public async UniTask<bool> DownloadAsync(Action<long, long> onProgress = null)
    {
        Debug.Assert(State == ContentState.Preparing, $"CheckAsync 가 성공한 뒤에 불러야 합니다. state: {State}");

        if (bundleLocations.Count > 0)
        {
            AsyncOperationHandle handle = Addressables.DownloadDependenciesAsync(bundleLocations, false);
            long reportedBytes = -1;
            while (true)
            {
                DownloadStatus status = handle.GetDownloadStatus();
                if (status.TotalBytes > 0 && status.DownloadedBytes != reportedBytes)
                {
                    reportedBytes = status.DownloadedBytes;
                    onProgress?.Invoke(status.DownloadedBytes, status.TotalBytes);
                }

                if (handle.IsDone)
                {
                    break;
                }
                await UniTask.Yield();
            }

            bool isSucceeded = handle.Status == AsyncOperationStatus.Succeeded;
            Addressables.Release(handle);
            if (!isSucceeded)
            {
                Debug.LogError("[AddressableBundleDownloader] 번들을 모두 받지 못했습니다.");
                State = ContentState.Failed;
                return false;
            }
        }

        // 캐시는 번들의 해시를 버전으로 쓴다. 받을 용량이 0 이면 모든 번들이 카탈로그의 해시와 같은 버전이다.
        long requiredBytes = GetRequiredBytes();
        if (requiredBytes > 0)
        {
            Debug.LogError($"[AddressableBundleDownloader] 다운로드 후에도 캐시에 없는 번들이 있습니다. 저장 공간을 확인하세요. bytes: {requiredBytes}");
            State = ContentState.Failed;
            return false;
        }

        Addressables.WebRequestOverride = BlockRemoteRequest;
        State = ContentState.Ready;
        return true;
    }

    private static async UniTask<bool> InitializeAsync()
    {
        // 다른 곳이 먼저 초기화했으면 같은 핸들을 받으므로 여기서 해제하지 않는다.
        // 핸들을 바로 await 하면 실패가 예외로 나온다. Task 는 실패해도 예외 없이 끝난다.
        await Addressables.InitializeAsync(false).Task;

        // 초기화에 실패해도 라벨 조회는 빈 목록으로 성공한다. 카탈로그가 등록됐는지 여기서 확인해야 한다.
        if (!Addressables.ResourceLocators.Any())
        {
            Debug.LogError("[AddressableBundleDownloader] Addressables 초기화에 실패했습니다.");
            return false;
        }

        return true;
    }

    /// <summary>서버의 카탈로그 해시를 비교해 바뀐 카탈로그만 갱신한다. 원격 카탈로그를 쓰지 않으면 할 일이 없어 성공한다.</summary>
    private static async UniTask<bool> UpdateCatalogsAsync()
    {
        AsyncOperationHandle<List<string>> checkHandle = Addressables.CheckForCatalogUpdates(false);
        List<string> catalogIDs = await checkHandle.Task;
        bool isSucceeded = checkHandle.Status == AsyncOperationStatus.Succeeded;
        Addressables.Release(checkHandle);
        if (!isSucceeded)
        {
            Debug.LogError("[AddressableBundleDownloader] 서버의 카탈로그를 확인하지 못했습니다.");
            return false;
        }

        if (catalogIDs.Count == 0)
        {
            return true;
        }

        AsyncOperationHandle<List<IResourceLocator>> updateHandle = Addressables.UpdateCatalogs(catalogIDs, false);
        await updateHandle.Task;
        isSucceeded = updateHandle.Status == AsyncOperationStatus.Succeeded;
        Addressables.Release(updateHandle);
        if (!isSucceeded)
        {
            Debug.LogError("[AddressableBundleDownloader] 카탈로그를 갱신하지 못했습니다.");
        }

        return isSucceeded;
    }

    /// <summary>
    /// 원격 주소를 지워 서버에 요청하지 못하게 한다. 캐시에 없거나 손상된 번들을 로드하면 다시 받지 않고 실패한다.
    /// 정상인 캐시는 주소가 아니라 번들 이름과 해시로 찾으므로 그대로 읽힌다.
    /// </summary>
    private static void BlockRemoteRequest(UnityWebRequest request)
    {
        if (ResourceManagerConfig.IsPathRemote(request.url))
        {
            request.url = string.Empty;
        }
    }

    /// <summary>카탈로그에 있는 모든 번들의 위치를 모은다. 여러 라벨이 함께 쓰는 번들도 한 번만 들어간다.</summary>
    private void CollectBundleLocations()
    {
        using PooledObject<HashSet<string>> pooledIDs = HashSetPool<string>.Get(out HashSet<string> bundleIDs);

        foreach (IResourceLocator locator in Addressables.ResourceLocators)
        {
            foreach (IResourceLocation location in locator.AllLocations)
            {
                if (location.ResourceType == typeof(IAssetBundleResource) && bundleIDs.Add(location.InternalId))
                {
                    bundleLocations.Add(location);
                }
            }
        }
    }

    private long GetRequiredBytes()
    {
        long bytes = 0;
        int count = bundleLocations.Count;
        for (int i = 0; i < count; i++)
        {
            // 로컬 번들이거나 같은 버전이 캐시에 있으면 0 이다.
            IResourceLocation location = bundleLocations[i];
            if (location.Data is ILocationSizeData sizeData)
            {
                bytes += sizeData.ComputeSize(location, Addressables.ResourceManager);
            }
        }

        return bytes;
    }
}
