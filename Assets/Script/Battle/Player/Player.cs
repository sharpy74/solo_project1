using PlayerState;
using UnityEngine;

public class Player : BattleUnit
{
    /// <summary>전장에 있는지. 게임 오브젝트를 켜고 끄는 것과 함께 바꾼다.</summary>
    private enum FieldState
    {
        /// <summary>전장에 있다.</summary>
        OnField,

        /// <summary>교대했지만 하던 동작이 남아 전장에 있다. 끝나면 퇴장한다.</summary>
        Leaving,

        /// <summary>퇴장해 대기한다. 파괴하지 않고 숨겨 둔다.</summary>
        OffField,
    }

    [SerializeField] private PlayerStatusStat _stat;

    // Animator 의 Speed 는 0~1 비율이 아니라 실제 속도(m/s)다. 블렌드 트리의 임계값이 클립의 실제 속도로 되어 있다.
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private const float SpeedDampTime = 0.1f;
    private const string LocomotionStateName = "Locomotion";

    public override BattleUnitType Type => BattleUnitType.Player;


    private Vector3 moveDirection;
    private float moveIntensity;

    public bool HasMoveInput => moveIntensity > float.Epsilon;

    // 켜진 채로 만들어지고, 팀에 등록될 때 퇴장한다.
    private FieldState fieldState = FieldState.OnField;

    /// <summary>전장에 나와 있는지. 퇴장할 예정이어도 하던 동작을 하는 동안은 true 다.</summary>
    public bool IsOnField => fieldState != FieldState.OffField;

    // 하던 동작이 없어 퇴장할 수 있는지. 공격, 스턴, 넉백 중이면 끝날 때까지 기다린다.
    private bool CanExitField => BehaviourController.CurrentUnitState == UnitState.Idle || BehaviourController.CurrentUnitState == UnitState.Dead;

    private PlayerAttack attack;

    // 파티가 함께 쓴다. 팀에 등록될 때 받는다.
    private PartyCombatState combatState;

    /// <summary>스킬을 쓰는 데 필요한 최소 콤보.</summary>
    public int SkillCombo => _stat.Skill.ActionResource;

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

        // 퇴장한 팀원도 갱신한다. 대기 상태이므로 상태이상 시간과 쿨타임만 흐른다.
        BehaviourController.OnUpdate(deltaTime);
        UpdateCurrentAction(deltaTime);
    }

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
        base.OnFixedUpdate(fixedDeltaTime);

        BehaviourController.OnFixedUpdate(fixedDeltaTime);
    }

    public override void UpdateActionDatas(float deltaTime)
    {
        base.UpdateActionDatas(deltaTime);
        attack.UpdateCoolTime(deltaTime, Status.GetHaste());
    }

    /// <summary>파티의 전투 상태를 연결한다. 전투를 시작하기 전에 한 번 부른다.</summary>
    public void JoinParty(PartyCombatState combatState)
    {
        Debug.Assert(combatState != null);
        this.combatState = combatState;
    }

    /// <summary>지정한 위치로 전장에 나온다.</summary>
    public void EnterField(Vector3 position, Quaternion rotation)
    {
        Debug.Assert(!IsOnField, "이미 전장에 있습니다.");

        transform.SetPositionAndRotation(position, rotation);
        fieldState = FieldState.OnField;
        gameObject.SetActive(true);
    }

    /// <summary>전장에서 퇴장해 대기한다. 체력과 상태이상은 그대로 유지된다. 대기 상태이거나 쓰러졌을 때만 부른다.</summary>
    public void ExitField()
    {
        Debug.Assert(CanExitField, "하던 동작이 끝난 뒤에 퇴장해야 합니다.");

        fieldState = FieldState.OffField;
        gameObject.SetActive(false);
    }

    /// <summary>퇴장시킨다. 하던 동작이 있으면 예약해 두고, 대기 상태가 되거나 쓰러질 때 퇴장한다.</summary>
    public void RequestExitField()
    {
        if (CanExitField)
        {
            ExitField();
            return;
        }

        fieldState = FieldState.Leaving;
    }

    /// <summary>예약한 퇴장을 취소한다. 퇴장하기 전에 다시 조작하게 되었을 때 부른다.</summary>
    public void CancelExitField()
    {
        Debug.Assert(fieldState == FieldState.Leaving, "퇴장을 예약한 팀원이 아닙니다.");

        fieldState = FieldState.OnField;
    }

    /// <summary>예약되어 있으면 퇴장한다. 퇴장할 수 있는 상태가 시작될 때 그 상태가 부른다.</summary>
    public void ExitFieldIfReserved()
    {
        if (fieldState == FieldState.Leaving)
        {
            ExitField();
        }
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

    /// <summary>스킬 키를 눌렀다. 공격 중이면 기억했다가 이어갈 수 있을 때 쓴다.</summary>
    public void PressSkill()
    {
        if (CanAct())
        {
            attack.PressSkill();
        }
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

        BeginAttack(attackAction, FindAttackTargetOrNull(attackAction));
        return true;
    }

    /// <summary>콤보가 충분하고 탐색 거리 안에 대상이 있으면 스킬을 시작한다. 하던 공격은 끊는다.</summary>
    /// <returns>조건이 안 되면 false. 콤보를 쓰지 않고, 하던 공격은 지정한 대상 그대로 계속한다.</returns>
    public bool TrySkill(BaseActionData skill)
    {
        if (!skill.IsExecuteAble())
        {
            return false;
        }

        WorldObject target = FindAttackTargetOrNull(skill);
        if (target == null)
        {
            return false;
        }

        BeginAttack(skill, target);
        return true;
    }

    /// <param name="target">공격할 대상. 없으면 null 이고 제자리에서 공격한다(의도된 상태).</param>
    private void BeginAttack(BaseActionData attackAction, WorldObject target)
    {
        AttackTarget = target;
        attackDirection = transform.forward;
        BeginAction(attackAction);
    }

    /// <summary>지정한 대상이 살아 있고 탐색 거리 안에 있으면 그대로 쓰고, 아니면 가장 가까운 적을 찾는다.</summary>
    /// <returns>탐색 거리 안에 적이 없으면 null.</returns>
    private WorldObject FindAttackTargetOrNull(BaseActionData attackAction)
    {
        if (AttackTarget != null && AttackTarget.IsAlive())
        {
            float range = attackAction.SearchRange;
            if ((AttackTarget.transform.position - transform.position).sqrMagnitude <= range * range)
            {
                attackAction.SetTarget(AttackTarget);
                return AttackTarget;
            }
        }

        return attackAction.SearchActionTarget() ? attackAction.Targets[0] : null;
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

    #region Combo
    public override bool HasEnoughActionResource(ActionResourceData data)
    {
        if (data.resourceType == ActionResourceType.Combo)
        {
            return combatState.Combo >= data.actionResource;
        }

        return base.HasEnoughActionResource(data);
    }

    public override int UseActionResource(ActionResourceData data)
    {
        if (data.resourceType == ActionResourceType.Combo)
        {
            Debug.Assert(HasEnoughActionResource(data));
            return combatState.ConsumeCombo();
        }

        return base.UseActionResource(data);
    }

    public override void OnAttackHit(BaseActionData action)
    {
        if (action.ComboGain > 0)
        {
            combatState.AddCombo(action.ComboGain);
        }
    }

    public override bool OnHit(ref HitParameter hitParameter)
    {
        if (!base.OnHit(ref hitParameter))
        {
            return false;
        }

        combatState.ReduceComboByHit();
        return true;
    }
    #endregion

    public override void Release()
    {
        base.Release();

        attack.Release();
    }
}
