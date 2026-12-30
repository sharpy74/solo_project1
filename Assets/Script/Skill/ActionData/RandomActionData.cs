using System.Collections.Generic;
using UnityEngine;

public class RandomActionData : BaseActionData
{
    private List<ActionParameter> _actionParameters = new List<ActionParameter>(8);
    private List<int> _actionWeights = new List<int>(8);

    // 실행할 때마다 하나를 고른다. 실행 중에만 쓴다.
    private ActionParameter selectedParameter;

    protected override float ActEndTime => selectedParameter.EndTime;

    public override ActionDataType ActionDataType => ActionDataType.Random;

    public override void ResetVariables(BattleUnit owner, BaseActionDataSO data)
    {
        base.ResetVariables(owner, data);

        RandomActionDataSO randomAction = data as RandomActionDataSO;
        Debug.Assert(randomAction != null);

        ActionParameterSO[] actionParameters = randomAction.ActionParameters;
        int actionParameterCount = actionParameters.Length;
        for (int i = 0; i < actionParameterCount; i++)
        {
            _actionParameters.Add(ActionParameterPool.GetActionParameter(actionParameters[i]));
        }

        int[] actionWeights = randomAction.ActionWeights;
        int weights = actionWeights.Length;
        for (int i = 0; i < weights; i++)
        {
            _actionWeights.Add(actionWeights[i]);
        }

        Debug.Assert(_actionParameters.Count > 0);
        Debug.Assert(_actionParameters.Count == _actionWeights.Count);
    }

    protected override void StartActions()
    {
        selectedParameter = SelectParameter();
        selectedParameter.Prepare();
        owner.RunAnimation(selectedParameter.AnimationName);
    }

    protected override void UpdateActions(float actionTime)
    {
        selectedParameter.OnUpdate(this, actionTime);
    }

    protected override void NotifyHit(WorldObject attacker, WorldObject target)
    {
        selectedParameter.OnHitTarget(this, attacker, target);
    }

    private ActionParameter SelectParameter()
    {
        int weightCount = _actionWeights.Count;

        int totalWeights = 0;
        for (int i = 0; i < weightCount; i++)
        {
            totalWeights += _actionWeights[i];
        }

        int weight = Random.Range(0, totalWeights);
        for (int i = 0; i < weightCount; i++)
        {
            weight -= _actionWeights[i];
            if (weight < 0)
            {
                return _actionParameters[i];
            }
        }

        Debug.Assert(false, "가중치의 합은 0 보다 커야 합니다.");
        return _actionParameters[0];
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

        _actionWeights.Clear();
        selectedParameter = null;
    }
}
