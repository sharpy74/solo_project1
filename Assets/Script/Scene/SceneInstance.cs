using UnityEngine;

public enum PreLoadCondition
{
    LoadAsset,
    Entitiy,
    Length,
}

public enum PreLoadState
{
    NotReady,
    Ready,
}

public abstract class SceneInstance : MonoBehaviour
{
    public Camera MainCam { get; private set; }
    public Camera UICam { get; private set; }

    public UIController UIController { get; private set; }
    public SafeAreaController SafeAreaController { get; private set; }

    /// <summary>이 씬에서 쓰는 에셋의 묶음. 씬을 나갈 때 해제한다.</summary>
    public AssetScope Assets { get; private set; }

    protected PreSceneLoadProcess loadProcess;

    protected PreLoadState[] preLoadConditions = new PreLoadState[(int)PreLoadCondition.Length];

    /// <summary>모든 PreLoadCondition 이 준비되어 OnStart 가 끝났는지.</summary>
    public bool IsStarted { get; private set; }

    public virtual void PreLoad()
    {
        MainCam = Camera.main;

        UIController = GameObject.Find("UI").GetComponent<UIController>();
        UIController.Init();
        UICam = UIController.Camera;

        SafeAreaController = new SafeAreaController();

        Assets = AssetCache.Instance.CreateScope();

        // 커맨드 시스템의 코루틴 호스트 지정 및 데이터 로드 시작
        CommandSystem.OnEnterScene(this);
    }

    protected virtual void OnStart()
    {
    }

    public void SetPreLoadState(PreLoadCondition condition)
    {
        preLoadConditions[(int)condition] = PreLoadState.Ready;

        int loopCount = (int)PreLoadCondition.Length;
        for (int i = 0; i < loopCount; i++)
        {
            if (preLoadConditions[i] == PreLoadState.NotReady)
            {
                return;
            }
        }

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

        Assets.Release();
    }
}
