using Cysharp.Threading.Tasks;
using UnityEngine;

public class Battle : SceneInstance
{
    // 두 번째 캐릭터가 생길 때까지 Raon 을 두 명 쓴다. 순서가 교대 순서다.
    // TODO: 파티 편성이 생기면 편성 데이터로 바꾼다.
    private static readonly string[] partyAssetNames = { "Raon", "Raon" };

    public Entitys Entity { get; private set; }
    public BattleTeam Team { get; private set; }
    private Transform entityRoot;

    public override void PreLoad()
    {
        base.PreLoad();

        entityRoot = GameObject.Find("BattleObjects").transform;
        Debug.Assert(entityRoot != null);
        Entity = new Entitys(entityRoot);

        Team = new BattleTeam(MainCam.GetComponent<BattleCamera>());

        CommandSystem.OnEnterScene(this);

        assetLoader = new BattleSceneAssetLoader(new BattleLoadParameter(partyAssetNames));
        LoadAsync().Forget();
    }

    /// <summary>로딩을 모두 끝낸 뒤 전투를 시작한다. 하나라도 실패하면 시작하지 않는다.</summary>
    private async UniTaskVoid LoadAsync()
    {
        LoadingSequence loading = new LoadingSequence();
        loading.Add(new AssetLoadStep(assetLoader));

        LoadingUI loadingUI = UIController.OpenOrNull<LoadingUI, LoadingSequence>(loading);
        Debug.Assert(loadingUI != null);

        // 생성할 때의 끊김이 보이지 않도록 로딩 화면이 닫히기 전에 만든다.
        if (!await loading.RunAsync() || !TryCreateTeam())
        {
            // 그 자리에서 다시 로드해도 대부분 실패하므로 Title 로 보낸다. Title 은 바로 돌아오지 않고 시작 버튼을 기다린다.
            // TODO: 팝업 관리 구조가 생기면 안내 창을 보여준 뒤 보낸다.
            GameManager.Instance.LoadScene("Title");
            return;
        }

        await loadingUI.WaitUntilFull();
        loadingUI.RequestClose();

        OnPreLoaded();
    }

    /// <summary>파티의 플레이어를 모두 만들어 팀에 등록하고, 첫 번째를 전장에 내보낸다.</summary>
    /// <returns>하나라도 생성하지 못하면 false. 이미 만든 플레이어는 Release 에서 정리한다.</returns>
    private bool TryCreateTeam()
    {
        int count = partyAssetNames.Length;
        for (int i = 0; i < count; i++)
        {
            Player player = Entity.CreatePlayerOrNull(partyAssetNames[i]);
            if (player == null)
            {
                return false;
            }

            Team.AddMember(player);
        }

        // TODO: 스테이지 데이터가 생기면 스테이지의 시작 위치로 바꾼다.
        Team.Deploy(entityRoot.position, entityRoot.rotation);
        return true;
    }

    protected override void OnPreLoaded()
    {
        base.OnPreLoaded();

        CommandSystem.NotifySceneStarted();
    }

    protected override void OnStart()
    {
        GameTime.SetGameSpeed(1.0f);
    }

    protected override void Update()
    {
        base.Update();

        // 로딩에 실패했을 때 뜨는 팝업도 닫을 수 있도록 전투 시작 전에도 받는다.
        if (BackInput.WasPressedThisFrame)
        {
            OnBackPressed();
        }

        if (!IsStarted)
        {
            return;
        }

        float deltaTime = Time.deltaTime * GameTime.GameSpeed;

        Team.OnUpdate();
        Entity.OnUpdate(deltaTime);
    }

    /// <summary>뒤로 가기를 눌렀다. 맨 위 창에만 전달하고, 무엇을 할지는 그 창이 정한다.</summary>
    private void OnBackPressed()
    {
        UIWindowBase topWindow = UIController.FindTopWindowOrNull();
        if (topWindow != null)
        {
            topWindow.OnBack();
        }
    }

    protected override void FixedUpdate()
    {
        base.FixedUpdate();

        if (!IsStarted)
        {
            return;
        }

        float fixedDeltaTime = Time.fixedDeltaTime;

        Entity.OnFixedUpdate(fixedDeltaTime);
    }

    public override void Release()
    {
        CommandSystem.OnExitScene();

        // 팀이 입력과 카메라 연결을 끊은 뒤에 유닛을 파괴한다.
        Team.Release();
        Entity.Release();

        base.Release();
    }
}
