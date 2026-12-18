using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;

public class GameManager : ManagerWithMono<GameManager>
{
    private List<IManager> managers;
    private List<IUpdateableManager> updateableManagers;

    public GlobalVariables GlobalVariables { get; private set; }

    private SceneInstance sceneInstance;
    private Dictionary<string, System.Type> sceneTypes = new Dictionary<string, System.Type>(8);

    /// <summary>현재 SceneInstance 가 LoadScene 에서 Release 되었는지. 씬 전환 경로 검사용.</summary>
    private bool isSceneReleased;

    public SceneInstance SceneInstance() => sceneInstance;
    public T SceneInstance<T>() where T : SceneInstance => sceneInstance as T;

    public void Awake()
    {
        managers = new List<IManager>(8);
        updateableManagers = new List<IUpdateableManager>(8);

        GlobalVariables = Resources.Load<GlobalVariables>("ScriptableObject/GlobalVariables");

        AddressableBundleLoader.Instance.InitInstance();
        DontDestroyOnLoad(this);

        SceneManager.activeSceneChanged += ActiveSceneChanged;
    }

    /// <summary>
    /// 씬 전환은 이 메서드로 한다.
    /// Single 모드 전환에서는 activeSceneChanged 보다 이전 씬 언로드(오브젝트 파괴)가 먼저 일어나므로,
    /// 언로드 전에 현재 SceneInstance 를 Release 해야 한다.
    /// </summary>
    public void LoadScene(string sceneName)
    {
        if (sceneInstance != null)
        {
            sceneInstance.Release();
        }
        isSceneReleased = true;

        SceneManager.LoadScene(sceneName);
    }

    private void ActiveSceneChanged(Scene current, Scene next)
    {
        // 첫 씬이 아니면 LoadScene 을 거쳐 이전 SceneInstance 가 이미 Release 되었어야 한다.
        Debug.Assert(ReferenceEquals(sceneInstance, null) || isSceneReleased, "씬 전환은 GameManager.LoadScene 을 사용해야 합니다. 이전 SceneInstance 가 Release 되지 않았습니다.");
        isSceneReleased = false;

        System.Type sceneType;
        if (!sceneTypes.TryGetValue(next.name, out sceneType))
        {
            sceneType = System.Type.GetType(next.name);
            Debug.Assert(sceneType != null);

            sceneTypes.Add(next.name, sceneType);
        }
        sceneInstance = new GameObject(next.name, sceneType).GetComponent<SceneInstance>();
        sceneInstance.PreLoad();
    }

    public void RegisterManager(IManager manager)
    {
        Assert.IsFalse(managers.Contains(manager), "No Need Register, Manager Already Contains");

        managers.Add(manager);
    }

    public void UnRegisterManager(IManager manager)
    {
        Assert.IsTrue(managers.Contains(manager), "Manager Not Contains");

        managers.Remove(manager);
    }

    public void RegisterUpdateableManager(IUpdateableManager updateableManager)
    {
        Assert.IsFalse(updateableManagers.Contains(updateableManager), "No Need Register, updateableManager Already Contains : " + updateableManager);

        updateableManagers.Add(updateableManager);
    }

    public void UnRegisterUpdateableManager(IUpdateableManager updateableManager)
    {
        Assert.IsTrue(updateableManagers.Contains(updateableManager), "updateableManager Not Contains");

        updateableManagers.Remove(updateableManager);
    }

    public override void ClearData()
    {
        foreach(IManager manager in managers)
        {
            manager.ClearData();
        }
        managers.Clear();

        foreach (IManager updateableManagers in managers)
        {
            updateableManagers.ClearData();
        }
        updateableManagers.Clear();
    }
}
