using System.Collections.Generic;
using UnityEngine;

public class DefaultActionData : BaseActionData
{
    private List<ActionParameter> _actionParameters = new List<ActionParameter>(8);

    private float actEndTime;
    protected override float ActEndTime => actEndTime;

    public override ActionDataType ActionDataType => ActionDataType.Default;

    public override void ResetVariables(BattleUnit owner, BaseActionDataSO data)
    {
        base.ResetVariables(owner, data);

        DefaultActionDataSO defaultAction = data as DefaultActionDataSO;
        Debug.Assert(defaultAction != null);

        actEndTime = 0.0f;

        ActionParameterSO[] actionParameters = defaultAction.ActionParameters;
        int actionParameterCount = actionParameters.Length;
        for (int i = 0; i < actionParameterCount; i++)
        {
            ActionParameter actionParameter = ActionParameterPool.GetActionParameter(actionParameters[i]);
            _actionParameters.Add(actionParameter);
            actEndTime = Mathf.Max(actEndTime, actionParameter.EndTime);
        }
    }

    protected override void StartActions()
    {
        // 액션의 동작은 하나다. 애니메이션이 정해진 첫 번째 파라미터의 것을 쓴다.
        string animationName = string.Empty;

        int actionParameterCount = _actionParameters.Count;
        for (int i = 0; i < actionParameterCount; i++)
        {
            ActionParameter actionParameter = _actionParameters[i];
            actionParameter.Prepare();

            if (string.IsNullOrEmpty(animationName))
            {
                animationName = actionParameter.AnimationName;
            }
        }

        owner.RunAnimation(animationName);
    }

    protected override void UpdateActions(float actionTime)
    {
        int actionParameterCount = _actionParameters.Count;
        for (int i = 0; i < actionParameterCount; i++)
        {
            _actionParameters[i].OnUpdate(this, actionTime);
        }
    }

    protected override void NotifyHit(WorldObject attacker, WorldObject target)
    {
        int actionParameterCount = _actionParameters.Count;
        for (int i = 0; i < actionParameterCount; i++)
        {
            _actionParameters[i].OnHitTarget(this, attacker, target);
        }
    }

    protected override void Release()
    {
        base.Release();

        int actionParameterCount = _actionParameters.Count;
        for (int i = 0; i < actionParameterCount; i++)
        {
            _actionParameters[i].Release();
        }

        _actionParameters.Clear();
    }
}
