using EnemyState;
using UnityEngine;
using UnityEngine.AI;

public readonly struct NavMeshAgentProperty
{
    public readonly float speed;
    public readonly float rotateSpeed;

    public NavMeshAgentProperty(float speed, float rotateSpeed)
    {
        this.speed = speed;
        this.rotateSpeed = rotateSpeed;
    }
}

public class Enemy : BattleUnit
{
    [SerializeField] private EnemyStatusStat stat;

    [SerializeField] private NavMeshAgent agent;

    [Tooltip("맞은 순간 밝아지는 모델. 비워 두면 깜빡이지 않는다.")]
    [SerializeField] private Renderer[] _hitFlashRenderers = System.Array.Empty<Renderer>();
    private HitFlash hitFlash;

    /// <summary>쫓아가는 대상. 정해지지 않았으면 null 이고 제자리에 서 있는다(의도된 상태).</summary>
    public WorldObject Target { get; private set; }
    public bool HasTarget => Target != null;

    public override void Init(string assetName)
    {
        base.Init(assetName);

        BehaviourController.AddBehaviourState<IdleState>(this)
                           .AddBehaviourState<ActionState>(this)
                           .AddBehaviourState<StunState>(this)
                           .AddBehaviourState<DeadState>(this);
        BehaviourController.SetBehaviourState(UnitState.Idle);

        Status = new EnemyStatus(this, stat);
        hitFlash = new HitFlash(_hitFlashRenderers);

        agent.updatePosition = false;
        agent.updateRotation = true;
    }

    public override void OnStart()
    {
        base.OnStart();

        CreateActionDatas(stat);

        ResetAgentProperty(new NavMeshAgentProperty(Status.StatusAttributes.MoveSpeed, 
                                                    Status.StatusAttributes.RotateSpeed));

        //agent.SetDestination(Target.transform.position);
    }

    public override BattleUnitType Type => BattleUnitType.Enemy;

    public override void OnUpdate(float deltaTime)
    {
        base.OnUpdate(deltaTime);
        hitFlash.OnUpdate(deltaTime);
        BehaviourController.OnUpdate(deltaTime);
        UpdateCurrentAction(deltaTime);
    }

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
        base.OnFixedUpdate(fixedDeltaTime);
        BehaviourController.OnFixedUpdate(fixedDeltaTime);
    }

    public void SetEnableAgent(bool isEnable)
    {
        agent.enabled = isEnable;
    }

    /// <summary>목표를 향해 걷는다. FixedUpdate 에서 부른다.</summary>
    public void ChaseTarget(float fixedDeltaTime)
    {
        agent.SetDestination(Target.transform.position);
        agent.nextPosition = rigidBody.position;

        Move(transform.forward * (Status.StatusAttributes.MoveSpeed * fixedDeltaTime));
    }

    public override bool OnHit(ref HitParameter hitParameter)
    {
        if (!base.OnHit(ref hitParameter))
        {
            return false;
        }

        hitFlash.Play();
        return true;
    }

    public override void UpdateActionDatas(float deltaTime)
    {
        base.UpdateActionDatas(deltaTime);

        int loopCount = actionDatas.Count;
        for (int i = 0; i < loopCount; i++)
        {
            if (TryExecuteAction(actionDatas[i]))
            {
                break;
            }
        }
    }

    public void ResetAgentProperty(NavMeshAgentProperty property)
    {
        agent.speed = property.speed;
        agent.angularSpeed = property.rotateSpeed;
    }
}
