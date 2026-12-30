using System.Collections.Generic;
using UnityEngine;

public abstract class ActionParameter
{
    public abstract ActionParameterType ActionParameterType { get; }

    public int ParameterUniqueID { get; private set; }
    public float RunDelay { get; private set; }
    public float Duration { get; private set; }
    public string AnimationName { get; private set; }

    /// <summary>끝나는 시간. 액션이 시작한 시점이 0 이다.</summary>
    public float EndTime => RunDelay + Duration;

    private bool isStarted;
    private bool isEnded;

    public virtual void ResetVariables(ActionParameterSO data)
    {
        ParameterUniqueID = data.ParameterUniqueID;
        RunDelay = data.RunDelay;

        Duration = data.ActionDuration;

        AnimationName = data.AnimationName;
    }

    /// <summary>액션이 시작될 때마다 실행 상태를 처음으로 되돌린다.</summary>
    public void Prepare()
    {
        isStarted = false;
        isEnded = false;
    }

    /// <summary>RunDelay 부터 EndTime 까지 실행한다. 한 프레임이 길어 구간을 건너뛰어도 한 번은 실행한다.</summary>
    public void OnUpdate(BaseActionData action, float actionTime)
    {
        if (isEnded || actionTime < RunDelay)
        {
            return;
        }

        if (!isStarted)
        {
            isStarted = true;
            OnStart(action);
        }
        OnRun(action);

        if (actionTime >= EndTime)
        {
            isEnded = true;
        }
    }

    /// <summary>구간이 시작될 때 한 번 부른다.</summary>
    protected virtual void OnStart(BaseActionData action)
    {
    }

    /// <summary>구간 동안 매 프레임 부른다.</summary>
    protected virtual void OnRun(BaseActionData action)
    {
    }

    /// <summary>같은 액션의 타격이 명중했을 때 부른다.</summary>
    /// <param name="attacker">실제로 때린 오브젝트. 시전자가 아니라 투사체일 수 있다.</param>
    public virtual void OnHitTarget(BaseActionData action, WorldObject attacker, WorldObject target)
    {
    }

    public virtual void Release()
    {
        ActionParameterPool.Release(this);
    }
}

public static class ActionParameterPool
{
    private static List<ActionParameter>[] _actionParameters;

    public static void Init()
    {
        int loopCount = (int)ActionParameterType.Length;
        _actionParameters = new List<ActionParameter>[loopCount];

        for (int i = 0; i < loopCount; i++)
        {
            _actionParameters[i] = new List<ActionParameter>(32);
        }
    }

    public static ActionParameter GetActionParameter(ActionParameterSO data)
    {
        List<ActionParameter> list = _actionParameters[(int)data.ActionParameterType];

        ActionParameter actionParameter = null;
        if (list.Count > 0)
        {
            int index = list.Count - 1;
            actionParameter = list[index];
            list.RemoveAt(index);
        }
        else
        {
            actionParameter = CreateActionParameter(data.ActionParameterType);
        }
        actionParameter.ResetVariables(data);
        Debug.Assert(actionParameter != null);
        return actionParameter;
    }

    private static ActionParameter CreateActionParameter(ActionParameterType type)
    {
        switch (type)
        {
            case ActionParameterType.Projectile:
                return new ProjectileParameter();

            case ActionParameterType.ApplyStatusInfluence:
                return new ApplyStatusInfluenceParameter();

            case ActionParameterType.MeleeHit:
                return new MeleeHitParameter();
        }

        return null;
    }

    public static void Release(ActionParameter actionParameter)
    {
        ActionParameterType type = actionParameter.ActionParameterType;
        List<ActionParameter> list = _actionParameters[(int)type];
        list.Add(actionParameter);
    }

    //TODO: Pool Release 기능 필요
}