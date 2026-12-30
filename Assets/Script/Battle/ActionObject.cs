using System;
using UnityEngine;

/// <summary>
/// 소환된 공격. 자기 액션을 직접 진행하므로 쓴 유닛이 죽어도 끝까지 이어진다.
/// 생성, 갱신, 풀은 Entitys 가 맡는다.
/// </summary>
public class ActionObject : WorldObject
{
    private BattleUnit owner;
    private BaseActionData actionData;

    private Action<BaseActionData> onActionEnd;

    /// <summary>액션을 갖고 있는지. 끝나면 Entitys 가 풀로 돌려보낸다.</summary>
    public bool IsInUse => actionData != null;

    public void Init()
    {
        onActionEnd = OnActionEnd;
    }

    public void ResetVariables(BattleUnit owner, BaseActionData actionData)
    {
        this.owner = owner;
        Status = owner.Status;
        transform.SetPositionAndRotation(owner.transform.position, owner.transform.rotation);

        this.actionData = actionData;
        actionData.IncreaseRefCount();
    }

    public override void OnUpdate(float deltaTime)
    {
        // 상태는 쓴 유닛의 것이라 base.OnUpdate 로 갱신하지 않는다.
        actionData.OnRunUpdate(deltaTime);
    }

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
    }

    public void Run()
    {
        actionData.SearchActionTarget(this);

        actionData.Execute(this, onActionEnd);
    }

    private void OnActionEnd(BaseActionData actionData)
    {
        BaseActionDataSO afterActionSO = actionData.AfterActionSO;
        if (afterActionSO != null)
        {
            BaseActionData afterAction = ActionDataPool.GetActionData(owner, afterActionSO);
            afterAction.IncreaseRefCount();
            TryExecuteAction(afterAction);
            afterAction.DecreaseRefCount();
        }

        Release();
    }

    public override bool TryExecuteAction(BaseActionData actionData)
    {
        if (actionData.IsSelfExecuted)
        {
            owner.TryExecuteAction(actionData);
            return true;
        }

        if (actionData.IsExecuteAble() && actionData.SearchActionTarget(this))
        {
            Entitys entity = GameManager.Instance.SceneInstance<Battle>().Entity;
            ActionObject actionObject = entity.GetActionObect(owner, actionData);
            actionObject.Run();
            return true;
        }
        return false;
    }

    public override void Release()
    {
        // 상태는 쓴 유닛의 것이라 base.Release 로 정리하지 않는다.
        actionData.Stop();
        actionData.DecreaseRefCount();
        actionData = null;
    }
}
