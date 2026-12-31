using System;
using System.Collections.Generic;
using UnityEngine;

public abstract class BattleUnit : WorldObject
{
    private const float AnimationFadeTime = 0.08f;

    // 막힌 면에 딱 붙으면 다음 검사에서 겹친 것으로 나오므로 조금 띄운다.
    private const float MoveSkin = 0.02f;
    private const float MinMoveDistance = 0.0001f;
    private const int MaxSlideCount = 3;

    // 넉백 속도가 1초에 줄어드는 비율.
    private const float KnockbackDamping = 5.0f;

    // 옆에 설 자리를 찾는 순서. 바라보는 방향에서 돌린 각도(도)이고, 뒤쪽부터 찾는다.
    private static readonly float[] placeAngles = { 180.0f, 135.0f, -135.0f, 90.0f, -90.0f };

    private static readonly RaycastHit[] moveHits = new RaycastHit[32];

    public abstract BattleUnitType Type { get; }
    public ActionResourceType ResourceType { get; protected set; }
    public int ActionResource { get; protected set; }

    public string AssetName { get; private set; }

    public IBehaviourController BehaviourController { get; private set; }

    protected List<BaseActionData> actionDatas;
    public IReadOnlyList<BaseActionData> ActionDatas => actionDatas;

    /// <summary>직접 실행 중인 액션. 한 번에 하나만 실행하고, 실행 중이 아니면 null 이다(의도된 상태).</summary>
    protected BaseActionData CurrentAction { get; private set; }

    public bool IsActing => CurrentAction != null;

    /// <summary>실행 중인 액션의 판정이 모두 끝나고 뒷동작만 남았는지.</summary>
    public bool IsActionRecovering => IsActing && CurrentAction.IsRecovering;

    /// <summary>실행 중인 액션을 다음 공격으로 이어갈 수 있는지.</summary>
    public bool CanStartNextAction => IsActing && CurrentAction.CanStartNext;

    private Action<BaseActionData> onActionEnd;

    [SerializeField] protected Animator animator;

    private CapsuleCollider moveCollider;
    private int moveBlockMask;
    private Vector3 knockbackVelocity;

    public override void Init(string assetName)
    {
        base.Init(assetName);
        BehaviourController = new BehaviourController();
        onActionEnd = OnActionEnd;

        AssetName = assetName;

        Debug.Assert(rigidBody.isKinematic, "유닛은 Move 로만 움직이므로 Rigidbody 가 Kinematic 이어야 합니다.");
        Debug.Assert(transform.lossyScale == Vector3.one, "이동 검사는 콜라이더의 크기를 그대로 쓰므로 스케일이 1 이어야 합니다.");

        moveCollider = colliderComponent as CapsuleCollider;
        Debug.Assert(moveCollider != null, "유닛의 콜라이더는 CapsuleCollider 여야 합니다.");
        moveBlockMask = LayerMaskCached.MoveBlockMask;
    }

    /// <summary>수치 데이터에 있는 액션을 만든다. Release 에서 반납한다.</summary>
    protected void CreateActionDatas(UnitStat stat)
    {
        actionDatas = CreateActionDatas(stat.ActionDatas);
    }

    private List<BaseActionData> CreateActionDatas(BaseActionDataSO[] actionSOs)
    {
        int count = actionSOs.Length;
        List<BaseActionData> list = new List<BaseActionData>(count);
        for (int i = 0; i < count; i++)
        {
            BaseActionData actionData = ActionDataPool.GetActionData(this, actionSOs[i]);
            actionData.IncreaseRefCount();
            list.Add(actionData);
        }

        return list;
    }

    private static void ReleaseActionDatas(List<BaseActionData> list)
    {
        int count = list.Count;
        for (int i = 0; i < count; i++)
        {
            list[i].DecreaseRefCount();
        }
        list.Clear();
    }

    public virtual bool HasEnoughActionResource(ActionResourceData data)
    {
        if (data.resourceType == ResourceType)
        {
            return ActionResource >= data.actionResource;
        }

        return false;
    }

    /// <returns>쓴 자원.</returns>
    public virtual int UseActionResource(ActionResourceData data)
    {
        Debug.Assert(HasEnoughActionResource(data));

        ActionResource -= data.actionResource;
        return data.actionResource;
    }

    /// <summary>이 유닛의 액션이 한 명에게 명중했다. 소환된 공격도 포함한다.</summary>
    public virtual void OnAttackHit(BaseActionData action)
    {
    }

    /// <summary>가진 액션의 쿨타임을 줄인다.</summary>
    public virtual void UpdateActionDatas(float deltaTime)
    {
        int loopCount = actionDatas.Count;
        for (int i = 0; i < loopCount; i++)
        {
            actionDatas[i].OnUpdate(deltaTime, Status.GetHaste());
        }
    }

    /// <summary>대상을 찾아 액션을 실행한다. 직접 실행하는 액션은 대상이 있고 다른 액션을 하고 있지 않을 때만 실행한다.</summary>
    public override bool TryExecuteAction(BaseActionData actionData)
    {
        if (!actionData.IsExecuteAble())
        {
            return false;
        }

        if (!actionData.IsSelfExecuted)
        {
            Entitys entity = GameManager.Instance.SceneInstance<Battle>().Entity;
            ActionObject actionObject = entity.GetActionObect(this, actionData);
            actionObject.Run();
            return true;
        }

        if (IsActing || !CanAct() || !actionData.SearchActionTarget())
        {
            return false;
        }

        BeginAction(actionData);
        return true;
    }

    /// <summary>스턴이나 사망처럼 움직일 수 없는 상태가 아닌지.</summary>
    protected bool CanAct()
    {
        UnitState state = BehaviourController.CurrentUnitState;
        return state == UnitState.Idle || state == UnitState.Action;
    }

    /// <summary>하던 액션을 멈추고 새 액션을 시작한다. 대상은 미리 찾아 둔다.</summary>
    protected void BeginAction(BaseActionData actionData)
    {
        StopCurrentAction();
        BehaviourController.SetBehaviourState(UnitState.Action);

        // 후속 액션처럼 유닛의 목록에 없는 액션도 있으므로 실행하는 동안 갖고 있는다.
        actionData.IncreaseRefCount();
        CurrentAction = actionData;
        actionData.Execute(this, onActionEnd);
    }

    /// <summary>실행 중인 액션에 시간을 넘긴다. 이번 프레임에 시작한 액션도 바로 진행하도록 상태를 갱신한 뒤에 부른다.</summary>
    protected void UpdateCurrentAction(float deltaTime)
    {
        if (IsActing)
        {
            CurrentAction.OnRunUpdate(deltaTime);
        }
    }

    /// <summary>실행 중인 액션을 멈춘다. 후속 액션으로 이어지지 않는다. 상태는 부른 쪽이 바꾼다.</summary>
    public void StopCurrentAction()
    {
        if (!IsActing)
        {
            return;
        }

        BaseActionData actionData = CurrentAction;
        CurrentAction = null;

        actionData.Stop();
        actionData.DecreaseRefCount();
    }

    private void OnActionEnd(BaseActionData actionData)
    {
        CurrentAction = null;

        BaseActionDataSO afterActionSO = actionData.AfterActionSO;
        if (afterActionSO != null)
        {
            BaseActionData afterAction = ActionDataPool.GetActionData(this, afterActionSO);
            afterAction.IncreaseRefCount();
            TryExecuteAction(afterAction);
            afterAction.DecreaseRefCount();
        }
        actionData.DecreaseRefCount();

        if (!IsActing)
        {
            BehaviourController.SetBehaviourState(UnitState.Idle);
        }
    }

    /// <summary>애니메이터의 상태를 재생한다. 같은 상태를 재생하고 있어도 처음부터 다시 시작한다.</summary>
    /// <param name="animationName">애니메이션이 없는 액션은 비어 있다.</param>
    public void RunAnimation(string animationName)
    {
        if (string.IsNullOrEmpty(animationName))
        {
            return;
        }

        animator.CrossFadeInFixedTime(animationName, AnimationFadeTime, 0, 0.0f);
    }

    #region Move
    /// <summary>
    /// 벽과 다른 유닛에 막히면 그 앞에서 멈추고 옆으로 미끄러진다. 높이는 바뀌지 않는다.
    /// Kinematic 은 물리가 막아 주지 않으므로 유닛의 이동은 모두 이 함수를 거친다. FixedUpdate 에서 한 번만 부른다.
    /// </summary>
    /// <param name="displacement">이번에 이동할 거리와 방향.</param>
    public void Move(Vector3 displacement)
    {
        // 숨은 Rigidbody 는 위치를 월드 원점으로 돌려주므로 이동을 계산할 수 없다.
        Debug.Assert(gameObject.activeInHierarchy, "숨은 유닛은 움직일 수 없습니다.");

        displacement.y = 0.0f;

        Vector3 position = rigidBody.position;
        Vector3 remain = displacement;

        for (int i = 0; i < MaxSlideCount; i++)
        {
            float distance = remain.magnitude;
            if (distance <= MinMoveDistance)
            {
                break;
            }

            Vector3 direction = remain / distance;
            if (!TryFindBlock(position, direction, distance, out float moveDistance, out Vector3 normal))
            {
                position += remain;
                break;
            }

            position += direction * moveDistance;

            // 남은 거리에서 막힌 방향만 빼고 옆으로 이어간다.
            remain = direction * (distance - moveDistance);
            remain -= normal * Vector3.Dot(remain, normal);

            // 구석에서 뒤로 밀려나거나 떨지 않게 한다.
            if (Vector3.Dot(remain, displacement) <= 0.0f)
            {
                break;
            }
        }

        rigidBody.MovePosition(position);
    }

    /// <summary>이동하는 방향에서 가장 먼저 막히는 곳을 찾는다.</summary>
    /// <param name="moveDistance">막히기 전까지 갈 수 있는 거리.</param>
    /// <param name="normal">막은 면이 바라보는 수평 방향.</param>
    private bool TryFindBlock(Vector3 position, Vector3 direction, float distance, out float moveDistance, out Vector3 normal)
    {
        moveDistance = distance;
        normal = Vector3.zero;

        Vector3 center = position + rigidBody.rotation * moveCollider.center;
        Vector3 halfAxis = Vector3.up * Mathf.Max(0.0f, moveCollider.height * 0.5f - moveCollider.radius);

        int count = Physics.CapsuleCastNonAlloc(center - halfAxis, center + halfAxis, moveCollider.radius, direction, moveHits,
                                                distance + MoveSkin, moveBlockMask, QueryTriggerInteraction.Ignore);

        bool isBlocked = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = moveHits[i];
            if (hit.collider == moveCollider)
            {
                continue;
            }

            float hitDistance = Mathf.Max(0.0f, hit.distance - MoveSkin);
            Vector3 hitNormal = hit.normal;

            // 처음부터 겹쳐 있으면 거리가 0 이고 면의 방향을 알 수 없어 따로 구한다.
            if (hit.distance <= 0.0f && !TryGetSeparateDirection(position, hit.collider, out hitNormal))
            {
                continue;
            }

            hitNormal.y = 0.0f;
            hitNormal.Normalize();

            // 멀어지는 이동은 막지 않는다. 겹쳤을 때 빠져나올 수 있다.
            if (Vector3.Dot(direction, hitNormal) >= 0.0f)
            {
                continue;
            }

            if (!isBlocked || hitDistance < moveDistance)
            {
                isBlocked = true;
                moveDistance = Mathf.Min(hitDistance, distance);
                normal = hitNormal;
            }
        }

        return isBlocked;
    }

    /// <summary>같은 크기의 유닛이 겹치지 않고 설 수 있는 자리를 뒤쪽부터 찾는다. 모두 막혀 있으면 가장 멀리 떨어질 수 있는 자리를 쓴다.</summary>
    /// <param name="distance">이 유닛에서 떨어질 거리(m).</param>
    public Vector3 FindPlaceBehind(float distance)
    {
        Vector3 position = rigidBody.position;
        Vector3 farthestPlace = position;
        float farthestDistance = 0.0f;

        int count = placeAngles.Length;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Quaternion.AngleAxis(placeAngles[i], Vector3.up) * transform.forward;
            bool isBlocked = TryFindBlock(position, direction, distance, out float moveDistance, out _);
            Vector3 place = position + direction * moveDistance;
            if (!isBlocked)
            {
                return place;
            }

            if (moveDistance > farthestDistance)
            {
                farthestDistance = moveDistance;
                farthestPlace = place;
            }
        }

        return farthestPlace;
    }

    /// <summary>겹친 물체에서 빠져나오는 방향을 구한다.</summary>
    /// <returns>닿기만 하고 겹치지 않았으면 false.</returns>
    private bool TryGetSeparateDirection(Vector3 position, Collider other, out Vector3 direction)
    {
        return Physics.ComputePenetration(moveCollider, position, rigidBody.rotation,
                                          other, other.transform.position, other.transform.rotation,
                                          out direction, out _);
    }

    /// <summary>넉백으로 밀려나는 처음 속도를 정한다. 0 이면 멈춘다.</summary>
    public void SetKnockbackVelocity(Vector3 velocity)
    {
        knockbackVelocity = velocity;
    }

    /// <summary>넉백 속도를 줄이면서 밀려난다. 넉백 중이 아니면 움직이지 않는다.</summary>
    public void MoveByKnockback(float fixedDeltaTime)
    {
        knockbackVelocity *= Mathf.Max(0.0f, 1.0f - KnockbackDamping * fixedDeltaTime);
        Move(knockbackVelocity * fixedDeltaTime);
    }
    #endregion

    public override bool OnHit(ref HitParameter hitParameter)
    {
        if (!IsAlive() || Status.RunOnHitStatusInfluence(ref hitParameter))
        {
            return false;
        }

        int damage = hitParameter.GetDamage(Status.StatusAttributes.DefT0);
        Status.StatusAttributes.ApplyDamage(damage, out int trueDamage);
        Debug.Log($"onDamage: {trueDamage}");
        //TODO: Display damage font(trueDamage)

        if (!IsAlive())
        {
            BehaviourController.SetBehaviourState(UnitState.Dead);
        }

        return true;
    }

    public override void OnHeal(int value)
    {
        base.OnHeal(value);

        float heal = value * Status.StatusAttributes.HealMultiplier;
        if (heal <= 0.0f)
        {
            return;
        }

        Status.StatusAttributes.ApplyHeal(Mathf.CeilToInt(heal), out int trueHeal);
        //TODO: Display heal font(trueDamage)
    }

    public override void Release()
    {
        base.Release();

        StopCurrentAction();
        ReleaseActionDatas(actionDatas);
    }
}
