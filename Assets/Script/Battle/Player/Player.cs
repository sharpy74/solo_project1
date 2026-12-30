using PlayerState;
using UnityEngine;

public class Player : BattleUnit
{
    [SerializeField] private PlayerStatusStat _stat;

    // Animator 의 Speed 는 0~1 비율이 아니라 실제 속도(m/s)다. 블렌드 트리의 임계값이 클립의 실제 속도로 되어 있다.
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private const float SpeedDampTime = 0.1f;
    private const string LocomotionStateName = "Locomotion";

    public override BattleUnitType Type => BattleUnitType.Player;


    private Vector3 moveDirection;
    private float moveIntensity;

    public bool HasMoveInput => moveIntensity > float.Epsilon;

    /// <summary>전장에 나와 있는지. 교대로 퇴장한 플레이어는 파괴하지 않고 숨겨 둔다.</summary>
    public bool IsOnField => gameObject.activeSelf;

    private PlayerAttack attack;

    /// <summary>지정한 공격 대상. 죽거나 멀어지면 다음 공격에서 새로 찾는다. 대상이 없으면 null 이다(의도된 상태).</summary>
    public WorldObject AttackTarget { get; private set; }

    // 공격하는 동안 바라볼 방향.
    private Vector3 attackDirection;

    public override void Init(string assetName)
    {
        base.Init(assetName);

        BehaviourController.AddBehaviourState<IdleState>(this)
                           .AddBehaviourState<ActionState>(this)
                           .AddBehaviourState<StunState>(this)
                           .AddBehaviourState<DeadState>(this);
        BehaviourController.SetBehaviourState(UnitState.Idle);

        Status = new PlayerStatus(this, _stat);
    }

    public override void OnStart()
    {
        base.OnStart();

        CreateActionDatas(_stat);
        attack = new PlayerAttack(this, _stat);
    }

    public override void OnUpdate(float deltaTime)
    {
        base.OnUpdate(deltaTime);

        if (!IsOnField)
        {
            // 대기 중에도 상태이상 시간과 쿨타임은 흐른다. 이동과 애니메이션은 갱신하지 않는다.
            UpdateActionDatas(deltaTime);
            return;
        }

        BehaviourController.OnUpdate(deltaTime);
        UpdateCurrentAction(deltaTime);
    }

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
        base.OnFixedUpdate(fixedDeltaTime);

        if (!IsOnField)
        {
            return;
        }

        BehaviourController.OnFixedUpdate(fixedDeltaTime);
    }

    public override void UpdateActionDatas(float deltaTime)
    {
        base.UpdateActionDatas(deltaTime);
        attack.UpdateCoolTime(deltaTime, Status.GetHaste());
    }

    /// <summary>지정한 위치로 전장에 나온다.</summary>
    public void EnterField(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        gameObject.SetActive(true);
    }

    /// <summary>전장에서 퇴장해 대기한다. 하던 공격은 멈추고, 체력과 상태이상은 그대로 유지된다.</summary>
    public void ExitField()
    {
        ResetAttack();
        if (IsActing)
        {
            BehaviourController.SetBehaviourState(UnitState.Idle);
        }

        gameObject.SetActive(false);
    }

    public void SetMoveDirection(Vector3 direction, float intensity)
    {
        moveDirection = direction;
        moveIntensity = Mathf.Clamp01(intensity);
    }

    public void MoveWithRotation(float fixedDeltaTime)
    {
        if (!HasMoveInput)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        Quaternion newRotation = Quaternion.RotateTowards(rigidBody.rotation, targetRotation, Status.StatusAttributes.RotateSpeed * fixedDeltaTime);

        rigidBody.MoveRotation(newRotation);

        Move(transform.forward * (Status.StatusAttributes.MoveSpeed * moveIntensity * fixedDeltaTime));
    }

    /// <summary>현재 이동 속도에 맞춰 Idle, Walk 애니메이션을 섞는다.</summary>
    public void UpdateMoveAnimation(float deltaTime)
    {
        animator.SetFloat(SpeedHash, Status.StatusAttributes.MoveSpeed * moveIntensity, SpeedDampTime, deltaTime);
    }

    #region Attack
    /// <summary>공격 키를 눌렀다. 공격 중이면 기억했다가 이어갈 수 있을 때 쓴다.</summary>
    public void PressAttack()
    {
        if (CanAct())
        {
            attack.Press();
        }
    }

    /// <summary>공격 키를 뗐다.</summary>
    public void ReleaseAttack()
    {
        attack.ReleaseHold();
    }

    public void UpdateAttack(float deltaTime)
    {
        attack.OnUpdate(deltaTime);
    }

    /// <summary>기억한 공격 입력과 연타 순서를 버린다.</summary>
    public void ResetAttack()
    {
        attack.Reset();
    }

    /// <summary>대상을 정하고 공격을 시작한다. 하던 공격은 끊는다. 대상이 없으면 바라보던 방향으로 제자리에서 공격한다.</summary>
    /// <returns>쿨타임이거나 자원이 모자라면 false. 하던 공격은 계속한다.</returns>
    public bool TryAttack(BaseActionData attackAction)
    {
        // 약공격이 하나뿐이면 같은 공격이 이어진다. 실행 중인 액션은 다시 시작할 수 없으므로 먼저 멈춘다.
        if (attackAction.IsRunning)
        {
            StopCurrentAction();
        }

        if (!attackAction.IsExecuteAble())
        {
            if (!IsActing)
            {
                BehaviourController.SetBehaviourState(UnitState.Idle);
            }
            return false;
        }

        SelectAttackTarget(attackAction);
        attackDirection = transform.forward;
        BeginAction(attackAction);
        return true;
    }

    /// <summary>지정한 대상이 살아 있고 탐색 거리 안에 있으면 그대로 쓰고, 아니면 가장 가까운 적을 새로 지정한다.</summary>
    private void SelectAttackTarget(BaseActionData attackAction)
    {
        if (AttackTarget != null && AttackTarget.IsAlive())
        {
            float range = attackAction.SearchRange;
            if ((AttackTarget.transform.position - transform.position).sqrMagnitude <= range * range)
            {
                attackAction.SetTarget(AttackTarget);
                return;
            }
        }

        AttackTarget = attackAction.SearchActionTarget() ? attackAction.Targets[0] : null;
    }

    /// <summary>판정이 끝날 때까지 대상을 바라보며 빠르게 붙는다. 대상이 없으면 제자리에 선다.</summary>
    public void ApproachAttackTarget(float fixedDeltaTime)
    {
        if (IsActionRecovering)
        {
            return;
        }

        if (AttackTarget != null && AttackTarget.IsAlive())
        {
            Vector3 toTarget = AttackTarget.transform.position - rigidBody.position;
            toTarget.y = 0.0f;

            float distance = toTarget.magnitude;
            if (distance > float.Epsilon)
            {
                attackDirection = toTarget / distance;
            }

            float remainDistance = distance - _stat.AttackApproachDistance;
            if (remainDistance > 0.0f)
            {
                // 한 번에 멈출 거리를 지나치지 않게 한다.
                Move(attackDirection * Mathf.Min(_stat.AttackApproachSpeed * fixedDeltaTime, remainDistance));
            }
        }

        rigidBody.MoveRotation(Quaternion.LookRotation(attackDirection, Vector3.up));
    }

    /// <summary>공격이 중간에 끊겼을 때 이동 애니메이션으로 돌아간다.</summary>
    public void RunLocomotionAnimation()
    {
        RunAnimation(LocomotionStateName);
    }
    #endregion

    public override void Release()
    {
        base.Release();

        attack.Release();
    }
}
