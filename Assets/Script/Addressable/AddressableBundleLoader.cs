using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Assertions;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

public readonly struct LoadLabelsData
{
    public readonly IReadOnlyList<string> labels;
    public readonly Addressables.MergeMode mergeMode;

    public LoadLabelsData(IReadOnlyList<string> labels, Addressables.MergeMode mergeMode)
    {
        this.labels = labels;
        this.mergeMode = mergeMode;
    }
}

/// <summary>
/// Addressables 로드/해제 캐시 로더.
///
/// 전제
/// - Downloader 시퀀스가 끝난 뒤에만 사용한다. 로드 중 다운로드/네트워크는 가정하지 않는다.
/// - 로드/해제 실패는 fail-fast다. 예외 처리(try/catch)와 실패 콜백은 두지 않는다.
///   실패하면 UniTask/Addressables가 던진 예외가 그대로 로그로 남는다.
/// - 호출 계약 위반(로드하지 않은 키 사용, 타입 불일치 등)은 개발 빌드에서 AssertTrue로 잡고,
///   릴리스 빌드에서는 검사 코드가 제거된다.
///
/// 구현
/// - 로드를 시작하는 즉시 유효한 핸들을 캐시에 등록하므로, 같은 키의 동시 요청은 하나의 핸들을 공유한다.
/// - 라벨 단위 로드는 로드를 먼저 시작해 둔 뒤 순서대로 대기한다(그룹 핸들, 에셋별 람다 없음).
/// </summary>
public class AddressableBundleLoader : Singleton<AddressableBundleLoader>
{
    private readonly Dictionary<string, AsyncOperationHandle> operationHandles =
        new Dictionary<string, AsyncOperationHandle>(256);

    /// <summary>
    /// 라벨 단위 로드에서 동시에 진행할 최대 로드 수. 0 이하이면 제한 없이 한 번에 시작한다.
    /// 에셋 수가 많은 라벨에서 프레임 스파이크가 날 때 값을 줄여서 사용한다.
    /// </summary>
    public int MaxConcurrentLoads { get; set; }

    /// <summary>
    /// 캐시를 비우고 초기 상태로 되돌린다. 여러 번 호출해도 안전하다.
    /// </summary>
    public void InitInstance()
    {
        ReleaseAllAssets();
    }

    /// <summary>
    /// 로드가 끝나 바로 사용할 수 있는 에셋인지 여부. 로드 진행 중이면 false.
    /// </summary>
    public bool IsCachedAsset(string assetName)
    {
        return TryGetCompletedHandle(assetName, out _);
    }

    #region 단일 에셋 로드

    /// <summary>
    /// 이미 로드가 끝난 에셋이면 콜백을 즉시(동기) 호출하고, 아니면 로드 완료 시 호출한다.
    /// 로드 중인 키를 다시 요청하면 기존 로드를 공유한다.
    /// </summary>
    public void LoadAssetAsync<T>(string assetName, Action<T> successAction) where T : UnityEngine.Object
    {
        AsyncOperationHandle handle = GetOrStartLoad<T>(assetName, null);

        if (handle.IsDone)
        {
            successAction?.Invoke(GetResult<T>(assetName, handle));
            return;
        }

        WaitAndInvoke(assetName, handle, successAction).Forget();
    }

    private async UniTaskVoid WaitAndInvoke<T>(string key, AsyncOperationHandle handle, Action<T> successAction) where T : UnityEngine.Object
    {
        await handle.ToUniTask();
        successAction?.Invoke(GetResult<T>(key, handle));
    }

    #endregion

    #region 라벨 단위 로드

    public UniTask LoadSpritesAsync(string labelName, Action<Sprite> onAssetLoadEnd, Action onFinished = null)
    {
        return LoadAssetsAsync<Sprite>(labelName, onAssetLoadEnd, onFinished);
    }

    public UniTask LoadSpritesAsync(LoadLabelsData data, Action<Sprite> onAssetLoadEnd, Action onFinished = null)
    {
        return LoadAssetsAsync<Sprite>(data, onAssetLoadEnd, onFinished);
    }

    /// <summary>
    /// 라벨에 속한 T 타입 에셋을 모두 로드한다. onAssetLoadEnd는 로드가 끝난 순서가 아니라 라벨 내 순서대로 호출된다.
    /// </summary>
    public UniTask LoadAssetsAsync<T>(string labelName, Action<T> onAssetLoadEnd, Action onFinished = null) where T : UnityEngine.Object
    {
        return LoadAssetsCoreAsync(RequestLocations(labelName, typeof(T)), onAssetLoadEnd, onFinished);
    }

    public UniTask LoadAssetsAsync<T>(LoadLabelsData data, Action<T> onAssetLoadEnd, Action onFinished = null) where T : UnityEngine.Object
    {
        return LoadAssetsCoreAsync(RequestLocations(data, typeof(T)), onAssetLoadEnd, onFinished);
    }

    private async UniTask LoadAssetsCoreAsync<T>(AsyncOperationHandle<IList<IResourceLocation>> locationsHandle,
        Action<T> onAssetLoadEnd, Action onFinished) where T : UnityEngine.Object
    {
        IList<IResourceLocation> locations = await locationsHandle.ToUniTask();

        int count = locations.Count;
        var ops = new AsyncOperationHandle[count];
        int window = MaxConcurrentLoads > 0 ? MaxConcurrentLoads : count;
        int started = 0;

        for (int i = 0; i < count; i++)
        {
            // 현재 대기 위치보다 window 개수만큼 앞서서 로드를 시작해 둔다.
            while (started < count && started - i < window)
            {
                IResourceLocation location = locations[started];
                ops[started] = GetOrStartLoad<T>(location.PrimaryKey, location);
                started++;
            }

            // 이미 끝난 핸들이면 즉시 완료되고, 실패한 핸들이면 예외가 던져진다(fail-fast).
            await ops[i].ToUniTask();

            onAssetLoadEnd?.Invoke(GetResult<T>(locations[i].PrimaryKey, ops[i]));
        }

        // 위치 조회 핸들은 사용이 끝난 뒤, 콜백 호출 전에 해제한다. locations는 이 아래에서 사용하지 않는다.
        ReleaseHandle(locationsHandle);

        onFinished?.Invoke();
    }

    /// <param name="type">null이면 타입 필터 없이 센다. 실제 로드와 같은 기준으로 세려면 typeof(T)를 넘긴다.</param>
    public async UniTask<int> GetResourceLocationCount(string labelName, Type type = null)
    {
        AsyncOperationHandle<IList<IResourceLocation>> locationsHandle = RequestLocations(labelName, type);

        IList<IResourceLocation> locations = await locationsHandle.ToUniTask();
        int count = locations.Count;

        ReleaseHandle(locationsHandle);
        return count;
    }

    public async UniTask<int> GetResourceLocationCount(IReadOnlyList<string> labelNames, Addressables.MergeMode mergeMode, Type type = null)
    {
        AsyncOperationHandle<IList<IResourceLocation>> locationsHandle = RequestLocations(new LoadLabelsData(labelNames, mergeMode), type);

        IList<IResourceLocation> locations = await locationsHandle.ToUniTask();
        int count = locations.Count;

        ReleaseHandle(locationsHandle);
        return count;
    }

    private static AsyncOperationHandle<IList<IResourceLocation>> RequestLocations(string labelName, Type type)
    {
        return Addressables.LoadResourceLocationsAsync(labelName, type);
    }

    private static AsyncOperationHandle<IList<IResourceLocation>> RequestLocations(LoadLabelsData data, Type type)
    {
        return Addressables.LoadResourceLocationsAsync(data.labels, data.mergeMode, type);
    }

    #endregion

    #region 씬

    public void LoadSceneAsync(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true, Action onFinished = null)
    {
        AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(sceneName, loadSceneMode, activeOnLoad);
        handle.Completed += (AsyncOperationHandle<SceneInstance> result) =>
        {
            AssertTrue(result.Status == AsyncOperationStatus.Succeeded, "씬 로드에 실패했습니다.", sceneName);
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

    public T TryGetLoadedAsset<T>(string assetName) where T : UnityEngine.Object
    {
        return TryGetCompletedHandle(assetName, out AsyncOperationHandle handle) ? handle.Result as T : null;
    }

    /// <summary>
    /// 로드가 끝난 에셋만 동기 생성한다. 로드되지 않은 키를 넘기면 개발 빌드에서 Assert가 발생한다.
    /// (릴리스에서는 검사가 없으므로 이 경우 메인 스레드에서 동기 로드가 일어난다.)
    /// Addressables가 인스턴스를 추적하므로, 인스턴스가 살아 있는 동안 ReleaseLoadedAsset을 먼저 호출해도
    /// 에셋이 언로드되지 않는다. 해제는 DestroyInstantiateObj를 사용한다.
    /// </summary>
    public GameObject Instantiate(string key, Transform parentTrans)
    {
        AssertTrue(IsCachedAsset(key), "로드가 완료되지 않은 에셋을 Instantiate 했습니다.", key);

        AsyncOperationHandle<GameObject> handle = Addressables.InstantiateAsync(key, parentTrans);
        GameObject result = handle.WaitForCompletion();

        AssertTrue(handle.Status == AsyncOperationStatus.Succeeded, "Instantiate에 실패했습니다.", key);
        return result;
    }

    /// <summary>
    /// 캐시된 프리팹을 UnityEngine.Object.Instantiate로 직접 생성한다. 자주 생성/반환하는 오브젝트(풀링 등)용.
    /// 주의: Addressables가 인스턴스를 추적하지 않으므로, 이 오브젝트가 살아 있는 동안
    /// 해당 에셋을 ReleaseLoadedAsset/ReleaseAllAssets로 해제하면 참조 리소스가 언로드될 수 있다.
    /// 해제는 UnityEngine.Object.Destroy(또는 풀 반환)를 사용하고, DestroyInstantiateObj를 쓰지 않는다.
    /// </summary>
    public GameObject InstantiateFromCache(string key, Transform parentTrans)
    {
        GameObject prefab = TryGetLoadedAsset<GameObject>(key);
        AssertTrue(prefab != null, "로드되지 않았거나 GameObject가 아닌 에셋을 InstantiateFromCache 했습니다.", key);

        return UnityEngine.Object.Instantiate(prefab, parentTrans);
    }

    /// <summary>
    /// 로드가 끝난 에셋만 비동기 생성한다. 로드되지 않은 키를 넘기면 개발 빌드에서 Assert가 발생한다.
    /// </summary>
    public void InstantiateAsync(string key, Transform parentTrans, Action<string, GameObject> successAction)
    {
        AssertTrue(IsCachedAsset(key), "로드가 완료되지 않은 에셋을 InstantiateAsync 했습니다.", key);

        InstantiateRoutine(key, parentTrans, successAction).Forget();
    }

    private async UniTaskVoid InstantiateRoutine(string key, Transform parentTrans, Action<string, GameObject> successAction)
    {
        GameObject result = await Addressables.InstantiateAsync(key, parentTrans).ToUniTask();
        successAction?.Invoke(key, result);
    }

    /// <summary>
    /// Instantiate/InstantiateAsync로 만든 오브젝트를 해제한다.
    /// InstantiateFromCache로 만든 오브젝트에는 사용하지 말고 UnityEngine.Object.Destroy(또는 풀 반환)를 사용한다.
    /// </summary>
    public void DestroyInstantiateObj(GameObject obj)
    {
        Assert.IsNotNull(obj);

        Addressables.ReleaseInstance(obj);
    }

    #endregion

    #region 해제

    public void ReleaseLoadedAsset(string assetName)
    {
        // 라벨 해제처럼 로드되지 않은 키가 섞여 들어오는 것은 정상 흐름이므로 가드를 유지한다.
        if (operationHandles.Remove(assetName, out AsyncOperationHandle handle))
        {
            ReleaseHandle(handle);
        }
    }

    public UniTask ReleaseLoadedAssetByLabel(string label)
    {
        return ReleaseByLocationsAsync(RequestLocations(label, null));
    }

    public UniTask ReleaseLoadedAssetByLabel(LoadLabelsData data)
    {
        return ReleaseByLocationsAsync(RequestLocations(data, null));
    }

    private async UniTask ReleaseByLocationsAsync(AsyncOperationHandle<IList<IResourceLocation>> locationsHandle)
    {
        IList<IResourceLocation> locations = await locationsHandle.ToUniTask();

        for (int i = 0; i < locations.Count; i++)
        {
            ReleaseLoadedAsset(locations[i].PrimaryKey);
        }

        ReleaseHandle(locationsHandle);
    }

    public void ReleaseAllAssets()
    {
        foreach (KeyValuePair<string, AsyncOperationHandle> pair in operationHandles)
        {
            ReleaseHandle(pair.Value);
        }

        operationHandles.Clear();
    }

    public void ClearData()
    {
        ReleaseAllAssets();
    }

    #endregion

    #region 내부 핸들 관리

    /// <summary>
    /// 캐시에 핸들이 있으면(진행 중이거나 완료) 그것을 돌려주고, 없으면 로드를 시작해 즉시 캐시에 등록한다.
    /// location이 null이면 key로, 아니면 location으로 로드한다(같은 키에 타입이 여러 개일 때 location이 정확하다).
    /// </summary>
    private AsyncOperationHandle GetOrStartLoad<T>(string key, IResourceLocation location) where T : UnityEngine.Object
    {
        if (operationHandles.TryGetValue(key, out AsyncOperationHandle cached))
        {
            AssertTrue(cached.IsValid(), "캐시에 이미 해제된 핸들이 남아 있습니다.", key);
            return cached;
        }

        AsyncOperationHandle<T> handle = location != null
            ? Addressables.LoadAssetAsync<T>(location)
            : Addressables.LoadAssetAsync<T>(key);

        operationHandles.Add(key, handle);
        return handle;
    }

    /// <summary>
    /// 로드가 끝난 핸들의 결과를 T로 돌려준다. 실패했거나 타입이 다르면 개발 빌드에서 Assert가 발생한다.
    /// (같은 키를 다른 타입으로 이미 로드한 경우 타입 불일치가 된다.)
    /// </summary>
    private static T GetResult<T>(string key, AsyncOperationHandle handle) where T : UnityEngine.Object
    {
        AssertTrue(handle.Status == AsyncOperationStatus.Succeeded, "에셋 로드에 실패했습니다.", key);

        T asset = handle.Result as T;
        AssertTrue(asset != null, "캐시된 에셋 타입이 요청 타입과 다릅니다.", key);
        return asset;
    }

    private bool TryGetCompletedHandle(string assetName, out AsyncOperationHandle handle)
    {
        return operationHandles.TryGetValue(assetName, out handle)
            && handle.IsDone
            && handle.Status == AsyncOperationStatus.Succeeded;
    }

    private static void ReleaseHandle(AsyncOperationHandle handle)
    {
        AssertTrue(handle.IsValid(), "이미 해제되었거나 유효하지 않은 핸들을 해제하려고 했습니다.");

        Addressables.Release(handle);
    }

    /// <summary>
    /// 개발 빌드(UNITY_ASSERTIONS)에서만 호출되는 Assert. 릴리스에서는 호출과 인자 평가가 모두 제거된다.
    /// 메시지 문자열은 조건이 깨졌을 때만 만들기 때문에 개발 빌드에서도 통과 시 할당이 없다.
    /// 인자에는 부작용이 있는 식을 넣지 않는다.
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_ASSERTIONS")]
    private static void AssertTrue(bool condition, string message, string key = null)
    {
        if (!condition)
        {
            string LogTag = "[AddressableBundleLoader]";
            Assert.IsTrue(false, key == null ? $"{LogTag} {message}" : $"{LogTag} {message} (key: {key})");
        }
    }

#endregion
}