using Cysharp.Threading.Tasks;
using UnityEngine;

public class Battle : SceneInstance
{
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

        assetLoader = new BattleSceneAssetLoader(OnPreLoaded);
        assetLoader.LoadAssets().Forget();

        CommandSystem.OnEnterScene(this);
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
        float deltaTime = Time.deltaTime * GameTime.GameSpeed;

        Team.OnUpdate();
        Entity.OnUpdate(deltaTime);
    }

    protected override void FixedUpdate()
    {
        base.FixedUpdate();
        float fixedDeltaTime = Time.fixedDeltaTime;

        Entity.OnFixedUpdate(fixedDeltaTime);
    }

    public override void Release()
    {
        CommandSystem.OnExitScene();
        Team.Release();

        base.Release();
    }
}
