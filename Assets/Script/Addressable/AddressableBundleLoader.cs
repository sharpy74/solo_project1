using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

/// <summary>
/// 로드한 에셋의 캐시. 로드와 해제는 AssetScope 로 하고, 여기서는 로드된 에셋을 찾거나 인스턴스를 만든다.
/// 캐시 항목마다 가진 묶음의 수를 세어, 마지막 묶음이 해제될 때 에셋을 해제한다.
/// </summary>
public class AddressableBundleLoader : Singleton<AddressableBundleLoader>
{
    // 키는 주소다. 같은 주소를 다른 타입으로 로드한 항목은 AssetEntry.next 로 잇는다.
    private readonly Dictionary<string, AssetEntry> entries = new Dictionary<string, AssetEntry>(256);

    /// <summary>에셋 묶음을 만든다. 만든 쪽이 다 쓴 뒤 Release 를 불러야 한다.</summary>
    public AssetScope CreateScope()
    {
        return new AssetScope(this);
    }

    #region 씬

    public void LoadSceneAsync(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true, Action onFinished = null)
    {
        AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(sceneName, loadSceneMode, activeOnLoad);
        handle.Completed += (AsyncOperationHandle<SceneInstance> result) =>
        {
            Debug.Assert(result.Status == AsyncOperationStatus.Succeeded, $"[AddressableBundleLoader] 씬 로드에 실패했습니다. sceneName: {sceneName}");
            onFinished?.Invoke();
        };
    }

    public void ReleaseScene(SceneInstance scene, Action onFinished = null)
    {
        AsyncOperationHandle<SceneInstance> handle = Addressables.UnloadSceneAsync(scene);

        // 콜백이 없으면 람다/클로저 할당을 만들지 않기 위해 구독하지 않는다.
        if (onFinished != null)
        {
            handle.Completed += (AsyncOperationHandle<SceneInstance> result) => onFinished.Invoke();
        }
    }

    #endregion

    #region 조회 / 인스턴스 생성

    /// <summary>로드가 끝난 에셋 중 T 인 것을 돌려준다. 로드하지 않았거나 로드 중이면 null.</summary>
    public T TryGetLoadedAsset<T>(string address) where T : UnityEngine.Object
    {
        AssetEntry entry = FindLoadedEntryOrNull<T>(address);
        return entry != null ? (T)entry.handle.Result : null;
    }

    /// <summary>
    /// 로드가 끝난 프리팹의 인스턴스를 바로 만든다. 로드되지 않았으면 오류 로그를 남기고 null 을 돌려주며, 새로 로드하지 않는다.
    /// 인스턴스가 에셋을 붙잡고 있으므로 묶음을 먼저 해제해도 안전하다. 없앨 때는 DestroyInstantiateObj 를 쓴다.
    /// </summary>
    public GameObject Instantiate(string address, Transform parent)
    {
        AssetEntry entry = FindLoadedEntryOrNull<GameObject>(address);
        if (entry == null)
        {
            Debug.LogError($"[AddressableBundleLoader] 로드되지 않은 프리팹은 생성할 수 없습니다. address: {address}");
            return null;
        }

        AsyncOperationHandle<GameObject> handle = Addressables.InstantiateAsync(entry.location, parent);
        GameObject instance = handle.WaitForCompletion();
        if (handle.Status != AsyncOperationStatus.Succeeded)
        {
            Debug.LogError($"[AddressableBundleLoader] 인스턴스 생성에 실패했습니다. address: {address}");
            Addressables.Release(handle);
            return null;
        }

        return instance;
    }

    /// <summary>Instantiate 로 만든 오브젝트를 없앤다.</summary>
    public void DestroyInstantiateObj(GameObject obj)
    {
        Debug.Assert(obj != null, "없앨 오브젝트가 null 입니다.");

        Addressables.ReleaseInstance(obj);
    }

    #endregion

    #region 항목 캐시

    /// <summary>
    /// 항목의 사용 횟수를 1 늘려 돌려준다. 캐시에 없으면 로드를 시작한다.
    /// 부른 쪽은 다 쓴 뒤 ReleaseEntry 를 한 번 불러야 한다. 로드에 실패한 항목도 같다.
    /// </summary>
    internal AssetEntry AcquireEntry(IResourceLocation location, in AssetRequest request)
    {
        string address = location.PrimaryKey;
        AssetEntry entry = FindEntryOrNull(address, request.assetType);

        // 실패가 확정됐지만 완료 콜백이 아직 오지 않은 항목은 나눠 쓰지 않고 새로 로드한다.
        if (entry != null && entry.IsFailed)
        {
            RemoveFromCache(entry);
            entry = null;
        }

        if (entry == null)
        {
            entry = new AssetEntry(location, request.assetType, request.startLoad(location));
            AddToCache(entry);

            // 이미 끝난 핸들이어도 콜백은 이 자리에서 불리지 않고 나중에 온다.
            AssetEntry loadingEntry = entry;
            entry.handle.Completed += _ => OnEntryCompleted(loadingEntry);
        }

        ++entry.useCount;
        return entry;
    }

    /// <summary>사용 횟수를 1 줄이고, 0 이 되면 캐시에서 빼고 핸들을 해제한다. 로드 중이어도 부를 수 있다.</summary>
    internal void ReleaseEntry(AssetEntry entry)
    {
        Debug.Assert(entry.useCount > 0, $"이미 해제된 항목입니다. address: {entry.address}");

        --entry.useCount;
        if (entry.useCount > 0)
        {
            return;
        }

        if (entry.isCached)
        {
            RemoveFromCache(entry);
        }

        // 로드 중인 작업은 Addressables 가 끝날 때까지 스스로 붙잡고 있으므로 바로 해제해도 된다.
        Addressables.Release(entry.handle);
    }

    private AssetEntry FindLoadedEntryOrNull<T>(string address) where T : UnityEngine.Object
    {
        entries.TryGetValue(address, out AssetEntry entry);
        while (entry != null)
        {
            if (entry.IsLoaded && entry.handle.Result is T)
            {
                return entry;
            }
            entry = entry.next;
        }

        return null;
    }

    private void OnEntryCompleted(AssetEntry entry)
    {
        // 로드 중에 모두 해제된 항목이다. 결과를 기다리는 곳이 없다.
        if (entry.useCount == 0)
        {
            return;
        }

        if (entry.IsFailed)
        {
            Debug.LogError($"[AddressableBundleLoader] 에셋 로드에 실패했습니다. address: {entry.address}, type: {entry.assetType.Name}");

            // 다음 요청이 새로 로드하도록 캐시에서 뺀다. 핸들은 가진 묶음이 모두 해제할 때 해제된다.
            if (entry.isCached)
            {
                RemoveFromCache(entry);
            }
        }

        entry.isCompleted = true;
    }

    private AssetEntry FindEntryOrNull(string address, Type assetType)
    {
        entries.TryGetValue(address, out AssetEntry entry);
        while (entry != null && entry.assetType != assetType)
        {
            entry = entry.next;
        }

        return entry;
    }

    private void AddToCache(AssetEntry entry)
    {
        entries.TryGetValue(entry.address, out entry.next);
        entries[entry.address] = entry;
        entry.isCached = true;
    }

    private void RemoveFromCache(AssetEntry entry)
    {
        AssetEntry head = entries[entry.address];
        if (ReferenceEquals(head, entry))
        {
            if (entry.next == null)
            {
                entries.Remove(entry.address);
            }
            else
            {
                entries[entry.address] = entry.next;
            }
        }
        else
        {
            AssetEntry previous = head;
            while (!ReferenceEquals(previous.next, entry))
            {
                previous = previous.next;
            }
            previous.next = entry.next;
        }

        entry.next = null;
        entry.isCached = false;
    }

    #endregion
}