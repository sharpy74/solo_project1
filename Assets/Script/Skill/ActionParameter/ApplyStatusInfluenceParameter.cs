using System.Collections.Generic;
using UnityEngine;

public class ApplyStatusInfluenceParameter : ActionParameter
{
    private AddStatusInfluenceData addStatusInfluenceData;
    private StatusApplyTarget applyTarget;

    public override ActionParameterType ActionParameterType => ActionParameterType.ApplyStatusInfluence;

    public override void ResetVariables(ActionParameterSO data)
    {
        base.ResetVariables(data);

        ApplyStatusInfluenceParameterSO applyStatusInfluence = data as ApplyStatusInfluenceParameterSO;
        Debug.Assert(applyStatusInfluence != null);

        addStatusInfluenceData = new AddStatusInfluenceData(applyStatusInfluence);
        applyTarget = applyStatusInfluence.ApplyTarget;
    }

    protected override void OnStart(BaseActionData action)
    {
        switch (applyTarget)
        {
            case StatusApplyTarget.SearchResult:
                {
                    IReadOnlyList<WorldObject> targets = action.Targets;
                    int loopCount = targets.Count;
                    for (int i = 0; i < loopCount; i++)
                    {
                        targets[i].Status.ApplyStatusInfluence(action.Caster, addStatusInfluenceData);
                    }
                }
                break;
            case StatusApplyTarget.Caster:
                {
                    action.Caster.Status.ApplyStatusInfluence(action.Caster, addStatusInfluenceData);
                }
                break;
        }
    }

    public override void OnHitTarget(BaseActionData action, WorldObject attacker, WorldObject target)
    {
        if (applyTarget == StatusApplyTarget.HitTarget)
        {
            target.Status.ApplyStatusInfluence(attacker, addStatusInfluenceData);
        }
    }
}
