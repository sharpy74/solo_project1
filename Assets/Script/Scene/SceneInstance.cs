using UnityEngine;

public abstract class SceneInstance : MonoBehaviour
{
    public Camera MainCam { get; private set; }
    public Camera UICam { get; private set; }

    public UIController UIController { get; private set; }
    public SafeAreaController SafeAreaController { get; private set; }

    /// <summary>씬을 시작하기 전에 에셋을 로드한다. 미리 로드할 에셋이 없는 씬은 만들지 않으므로 null 일 수 있다.</summary>
    protected SceneAssetLoader assetLoader;

    /// <summary>씬 시작 준비가 끝나 OnStart 까지 실행했는지.</summary>
    public bool IsStarted { get; private set; }

    public virtual void PreLoad()
    {
        MainCam = Camera.main;

        UIController = GameObject.Find("UI").GetComponent<UIController>();
        UIController.Init();
        UICam = UIController.Camera;

        SafeAreaController = new SafeAreaController();

        // 커맨드 시스템의 코루틴 호스트 지정 및 데이터 로드 시작
        CommandSystem.OnEnterScene(this);
    }

    protected abstract void OnStart();

    protected virtual void OnPreLoaded()
    {
        OnStart();

        IsStarted = true;
        CommandSystem.NotifySceneStarted();
    }

    protected virtual void Update()
    {
        SafeAreaController.OnUpdate();
    }

    protected virtual void FixedUpdate()
    {
    }

    public virtual void Release()
    {
        CommandSystem.OnExitScene();

        UIController.Release();

        if (assetLoader != null)
        {
            assetLoader.Release();
        }
    }
}
