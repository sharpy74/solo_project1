using Cysharp.Threading.Tasks;
using PlayerState;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Player : BattleUnit
{
    [SerializeField] private PlayerStatusStat _stat;
    [SerializeField] private float _hitApplyDotValue;

    // Animator 의 Speed 는 0~1 비율이 아니라 실제 속도(m/s)다. 블렌드 트리의 임계값이 클립의 실제 속도로 되어 있다.
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private const float SpeedDampTime = 0.1f;

    public override BattleUnitType Type => BattleUnitType.Player;


    private Vector3 moveDirection;
    private float moveIntensity;
    public override float AccelerationRatio => moveIntensity;

    /// <summary>전장에 나와 있는지. 교대로 퇴장한 플레이어는 파괴하지 않고 숨겨 둔다.</summary>
    public bool IsOnField => gameObject.activeSelf;

    private Action<BaseActionData> onActionEnd;

    public override void Init(string assetName)
    {
        base.Init(assetName);

        BehaviourController.AddBehaviourState<IdleState>(this)
                           .AddBehaviourState<StunState>(this)
                           .AddBehaviourState<DeadState>(this);
        BehaviourController.SetBehaviourState(UnitState.Idle);

        Status = new PlayerStatus(this, _stat);
        rigidBody.mass = Status.StatusAttributes.Weight;

        onActionEnd = OnActionEnd;
    }

    public override void OnStart()
    {
        base.OnStart();

        {
            BaseActionDataSO[] actionSOs = _stat.ActionDatas;
            int actionDataCount = actionSOs.Length;
            actionDatas = new List<BaseActionData>(actionDataCount);
            for (int i = 0; i < actionDataCount; i++)
            {
                BaseActionData actionData = ActionDataPool.GetActionData(this, actionSOs[i]);
                actionData.IncreaseRefCount();
                actionDatas.Add(actionData);
            }
        }

        {
            BaseActionDataSO[] collisionActionSOs = _stat.CollisionActions;
            int collisionActionsCount = collisionActionSOs.Length;
            collisionActions = new List<BaseActionData>(collisionActionsCount);
            for (int i = 0; i < collisionActionsCount; i++)
            {
                BaseActionData actionData = ActionDataPool.GetActionData(this, collisionActionSOs[i]);
                actionData.IncreaseRefCount();
                collisionActions.Add(actionData);
            }
        }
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

    protected override bool IsHitAble(WorldObject target, out int weightOffset)
    {
        weightOffset = 0;

        float dot = Vector3.Dot(transform.forward, Vector3.Normalize(target.transform.position - transform.position));
        if (dot < _hitApplyDotValue)
        {
            return false;
        }

        //UnitStatusGlobalVariables values = GameManager.Instance.GlobalVariables.UnitStatusGlobalVariables;
        //weightOffset = Status.StatusAttributes.Weight - target.Status.StatusAttributes.Weight;
        //if (weightOffset <= values.ApplyKnockbackValue)
        //{
        //    return false;
        //}
        return true;
    }

    public override void OnHit(ref HitParameter hitParameter)
    {
        base.OnHit(ref hitParameter);

        if (IsAlive())
        {
        }
        else
        {
            BehaviourController.SetBehaviourState(UnitState.Dead);
        }
    }

    public override void UpdateActionDatas(float deltaTime)
    {
        int loopCount = actionDatas.Count;
        for (int i = 0; i < loopCount; i++)
        {
            actionDatas[i].OnUpdate(deltaTime, Status.GetHaste());
        }
    }

    /// <summary>지정한 위치로 전장에 나온다.</summary>
    public void EnterField(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        gameObject.SetActive(true);
    }

    /// <summary>전장에서 퇴장해 대기한다. 체력과 상태이상은 그대로 유지된다.</summary>
    public void ExitField()
    {
        gameObject.SetActive(false);
    }

    public void SetMoveDirection(Vector3 direction, float intensity)
    {
        moveDirection = direction;
        moveIntensity = Mathf.Clamp01(intensity);
    }

    public void MoveWithRotation(float fixedDeltaTime)
    {
        if (moveIntensity <= float.Epsilon)
        {
            rigidBody.linearVelocity = Vector3.zero;
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        Quaternion newRotation = Quaternion.RotateTowards(rigidBody.rotation, targetRotation, Status.StatusAttributes.RotateSpeed * fixedDeltaTime);

        rigidBody.MoveRotation(newRotation);

        Vector3 moveStep = transform.forward * Status.StatusAttributes.MoveSpeed * moveIntensity;
        rigidBody.linearVelocity = moveStep;
    }

    /// <summary>현재 이동 속도에 맞춰 Idle, Walk 애니메이션을 섞는다.</summary>
    public void UpdateMoveAnimation(float deltaTime)
    {
        animator.SetFloat(SpeedHash, Status.StatusAttributes.MoveSpeed * moveIntensity, SpeedDampTime, deltaTime);
    }

    public override bool TryExecuteAction(BaseActionData actionData)
    {
        if (actionData.IsExecuteAble())
        {
            if (actionData.IsSelfExecuted)
            {
                if (actionData.SearchActionTarget())
                {
                    actionData.IncreaseRefCount();
                    actionData.Execute(this, onActionEnd).Forget();
                    return true;
                }
            }
            else
            {
                Entitys entity = GameManager.Instance.SceneInstance<Battle>().Entity;
                ActionObject actionObject = entity.GetActionObect(this, actionData);
                actionObject.Run();
                return true;
            }
        }
        return false;
    }

    private void OnActionEnd(BaseActionData actionData)
    {
        BaseActionDataSO afterActionSO = actionData.AfterActionSO;
        if (afterActionSO != null)
        {
            BaseActionData afterAction = ActionDataPool.GetActionData(this, afterActionSO);
            if (!TryExecuteAction(afterAction))
            {
                afterAction.DecreaseRefCount();
            }
        }
    }

    public override void Release()
    {
        base.Release();

        int actionDataCount = actionDatas.Count;
        for (int i = 0; i < actionDataCount; i++)
        {
            actionDatas[i].DecreaseRefCount();
        }

        int collisionActionsCount = collisionActions.Count;
        for (int i = 0; i < collisionActionsCount; i++)
        {
            collisionActions[i].DecreaseRefCount();
        }
    }
}
