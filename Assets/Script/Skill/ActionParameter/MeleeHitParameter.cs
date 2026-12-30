using System.Collections.Generic;
using UnityEngine;

/// <summary>판정 구간(RunDelay ~ EndTime) 동안 시전자의 정면에 있는 대상을 때린다. 한 구간에서 같은 대상은 한 번만 맞는다.</summary>
public class MeleeHitParameter : ActionParameter
{
    private float damageMultiplier;
    private float hitThresholdAngle;
    private float hitRange;
    private LayerMask hitLayer;
    private bool isAreaHit;

    // 이번 구간에서 이미 판정한 대상.
    private readonly HashSet<int> hitTargetIDs = new HashSet<int>();
    private readonly List<WorldObject> candidates = new List<WorldObject>(16);

    public override ActionParameterType ActionParameterType => ActionParameterType.MeleeHit;

    public override void ResetVariables(ActionParameterSO data)
    {
        base.ResetVariables(data);
        MeleeHitParameterSO meleeHitParameter = data as MeleeHitParameterSO;
        Debug.Assert(meleeHitParameter != null);

        damageMultiplier = meleeHitParameter.DamageMultiplier;
        hitThresholdAngle = meleeHitParameter.HitThresholdAngle;
        hitRange = meleeHitParameter.HitRange;
        hitLayer = meleeHitParameter.HitLayer;
        isAreaHit = meleeHitParameter.IsAreaHit;
    }

    protected override void OnStart(BaseActionData action)
    {
        hitTargetIDs.Clear();
    }

    protected override void OnRun(BaseActionData action)
    {
        // 단일 타격은 한 명을 때리면 끝난다.
        if (!isAreaHit && hitTargetIDs.Count > 0)
        {
            return;
        }

        WorldObject caster = action.Caster;
        FindCandidates(caster);

        if (isAreaHit)
        {
            int count = candidates.Count;
            for (int i = 0; i < count; i++)
            {
                Hit(action, candidates[i]);
            }
        }
        else if (candidates.Count > 0)
        {
            Hit(action, SelectSingleTarget(action));
        }

        candidates.Clear();
    }

    /// <summary>판정 범위와 각도 안에 있고 아직 맞지 않은 대상을 candidates 에 담는다.</summary>
    private void FindCandidates(WorldObject caster)
    {
        candidates.Clear();
        SearchMethodFuncs.SearchWorldObjects(caster.transform.position, hitLayer, hitRange, hitTargetIDs, candidates);

        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            Vector3 direction = candidates[i].transform.position - caster.transform.position;
            direction.y = 0.0f;

            if (Vector3.Angle(caster.transform.forward, direction) > hitThresholdAngle)
            {
                candidates.RemoveAt(i);
            }
        }
    }

    /// <summary>액션이 지정한 대상이 범위 안에 있으면 그 대상, 없으면 가장 가까운 대상.</summary>
    private WorldObject SelectSingleTarget(BaseActionData action)
    {
        IReadOnlyList<WorldObject> targets = action.Targets;
        if (targets.Count > 0 && candidates.Contains(targets[0]))
        {
            return targets[0];
        }

        Vector3 position = action.Caster.transform.position;
        WorldObject nearest = candidates[0];
        float nearestSqrDistance = (nearest.transform.position - position).sqrMagnitude;

        int count = candidates.Count;
        for (int i = 1; i < count; i++)
        {
            float sqrDistance = (candidates[i].transform.position - position).sqrMagnitude;
            if (sqrDistance < nearestSqrDistance)
            {
                nearest = candidates[i];
                nearestSqrDistance = sqrDistance;
            }
        }

        return nearest;
    }

    private void Hit(BaseActionData action, WorldObject target)
    {
        hitTargetIDs.Add(target.GetInstanceID());
        action.TryHit(action.Caster, target, damageMultiplier);
    }
}
