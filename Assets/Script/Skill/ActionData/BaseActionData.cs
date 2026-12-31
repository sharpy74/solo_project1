using System;
using System.Collections.Generic;
using UnityEngine;

public readonly struct ActionResourceData
{
    public readonly float coolTime;
    public readonly ActionResourceType resourceType;
    public readonly int actionResource;

    public ActionResourceData(float coolTime, ActionResourceType resourceType, int actionResource)
    {
        this.coolTime = coolTime;
        this.resourceType = resourceType;
        this.actionResource = actionResource;
    }

    public ActionResourceData(BaseActionDataSO data) : this(data.CoolTime, data.ActionResourceType, data.ActionResource) { }
}

/// <summary>
/// 액션 하나의 실행 상태. 실행하는 쪽(BattleUnit, ActionObject)이 Execute 로 시작하고 매 프레임 OnRunUpdate 로 시간을 넘긴다.
/// 언제 판정하고 언제 끝나는지는 액션이 정한다.
/// 시간의 기준은 runDelay 가 지난 시점이다.
/// </summary>
public abstract class BaseActionData
{
    public abstract ActionDataType ActionDataType { get; }

    protected BattleUnit owner;
    private ActionResourceData resourceData;
    private float damagePerResource;

    // 마지막으로 실행할 때 쓴 자원. 액션이 끝난 뒤에 맞는 공격도 쓰므로 다음에 실행할 때까지 남긴다.
    private int usedResource;

    private SearchMethod searchMethod;
    private readonly List<WorldObject> searchResult = new List<WorldObject>(8);

    private bool searchIgnoreCaster;
    private readonly HashSet<int> searchIngoreTarget = new HashSet<int>();

    private float coolTime;
    public float CooltimeRatio => coolTime / resourceData.coolTime;

    private float runDelay;
    private float duration;
    private float nextActionTime;

    // 실행 중에만 쓴다.
    private float elapsedTime;
    private bool isActionStarted;
    private Action<BaseActionData> onComplete;

    public bool IsRunning { get; private set; }

    /// <summary>판정이 모두 끝나고 뒷동작만 남았는지.</summary>
    public bool IsRecovering => IsRunning && isActionStarted && elapsedTime - runDelay >= ActEndTime;

    /// <summary>끝나기를 기다리지 않고 다음 공격으로 이어갈 수 있는지. 시점은 데이터로 정한다.</summary>
    public bool CanStartNext => IsRunning && isActionStarted && elapsedTime - runDelay >= nextActionTime;

    /// <summary>마지막 파라미터가 끝나는 시간.</summary>
    protected abstract float ActEndTime { get; }

    /// <summary>액션을 쓴 오브젝트. 실행 중에만 쓴다.</summary>
    public WorldObject Caster { get; private set; }

    /// <summary>찾은 대상. 대상이 없어도 실행되는 액션은 비어 있을 수 있다.</summary>
    public IReadOnlyList<WorldObject> Targets => searchResult;

    /// <summary>대상을 찾는 거리.</summary>
    public float SearchRange { get; private set; }

    /// <summary>한 명을 맞힐 때마다 오르는 파티 콤보.</summary>
    public int ComboGain { get; private set; }

    public bool IsSelfExecuted { get; private set; }
    public string IconName { get; private set; }
    public BaseActionDataSO AfterActionSO { get; private set; }

    private int refCount;

    public virtual void ResetVariables(BattleUnit owner, BaseActionDataSO data)
    {
        Debug.Assert(refCount == 0, "아직 쓰고 있는 액션입니다.");

        Entitys entitys = GameManager.Instance.SceneInstance<Battle>().Entity;
        Debug.Assert(entitys != null);

        this.owner = owner;
        resourceData = new ActionResourceData(data);
        damagePerResource = data.DamagePerResource;
        usedResource = 0;
        ComboGain = data.ComboGain;

        searchMethod = entitys.GetSearchMethod(data.SearchMethodType, data.SearchMethod);
        searchIgnoreCaster = data.SearchIgnoreCaster;
        SearchRange = data.SearchMethod.range;

        IsSelfExecuted = data.IsSelfExecuted;

        coolTime = resourceData.coolTime;

        runDelay = data.RunDelay;
        duration = data.Duration;
        nextActionTime = data.NextActionTime;

        IconName = data.IconName;
        AfterActionSO = data.AfterActionSO;
    }

    public bool IsExecuteAble()
    {
        if (IsRunning)
        {
            return false;
        }

        if (!owner.HasEnoughActionResource(resourceData))
        {
            return false;
        }

        return coolTime <= 0.0f;
    }

    /// <summary>쿨타임을 줄인다. 액션을 가진 유닛이 매 프레임 부른다.</summary>
    public void OnUpdate(float deltaTime, float hasteValue)
    {
        if (IsRunning)
        {
            return;
        }

        float speedMultiplier = 1.0f + hasteValue;
        coolTime -= deltaTime * speedMultiplier;
    }

    public bool SearchActionTarget()
    {
        return SearchActionTarget(owner);
    }

    public bool SearchActionTarget(WorldObject caster)
    {
        return SearchActionTarget(searchMethod, caster);
    }

    public bool SearchActionTarget(SearchMethod customeSearchMethod, WorldObject caster)
    {
        Debug.Assert(caster != null);

        searchResult.Clear();
        searchIngoreTarget.Clear();
        if (searchIgnoreCaster)
        {
            searchIngoreTarget.Add(caster.GetInstanceID());
        }

        customeSearchMethod.Run(caster, searchIngoreTarget, searchResult);
        return searchResult.Count > 0;
    }

    /// <summary>탐색하지 않고 이미 정해진 대상을 쓴다.</summary>
    public void SetTarget(WorldObject target)
    {
        searchResult.Clear();
        searchResult.Add(target);
    }

    /// <summary>실행을 시작한다. 대상은 미리 찾아 둔다.</summary>
    /// <param name="onComplete">끝까지 실행했을 때만 부른다. Stop 으로 멈추면 부르지 않는다.</param>
    public void Execute(WorldObject caster, Action<BaseActionData> onComplete = null)
    {
        Debug.Assert(IsExecuteAble());

        Caster = caster;
        this.onComplete = onComplete;
        elapsedTime = 0.0f;
        isActionStarted = false;
        IsRunning = true;

        usedResource = owner.UseActionResource(resourceData);
    }

    /// <summary>실행 중인 액션의 시간을 진행한다. 실행한 쪽이 매 프레임 부른다.</summary>
    public void OnRunUpdate(float deltaTime)
    {
        Debug.Assert(IsRunning);

        // 판정하는 도중에 실행한 쪽이 액션을 멈추고 놓을 수 있다. 진행이 끝나기 전에 풀로 돌아가지 않게 한다.
        IncreaseRefCount();
        Progress(deltaTime);
        DecreaseRefCount();
    }

    private void Progress(float deltaTime)
    {
        elapsedTime += deltaTime;

        float actionTime = elapsedTime - runDelay;
        if (actionTime < 0.0f)
        {
            return;
        }

        if (!isActionStarted)
        {
            isActionStarted = true;
            StartActions();
        }
        UpdateActions(actionTime);

        // 판정하는 동안 시전자가 멈추게 되었을 수 있다.
        if (IsRunning && actionTime >= Mathf.Max(duration, ActEndTime))
        {
            Action<BaseActionData> callback = onComplete;
            Stop();
            callback?.Invoke(this);
        }
    }

    /// <summary>실행할 파라미터를 준비하고 애니메이션을 재생한다.</summary>
    protected abstract void StartActions();

    protected abstract void UpdateActions(float actionTime);

    /// <summary>대상을 때리고, 명중하면 명중한 대상에게만 거는 효과를 실행한다. 액션이 끝난 뒤에 맞는 공격은 그때까지 참조 카운트를 갖고 있어야 한다.</summary>
    /// <param name="attacker">실제로 때린 오브젝트. 근접 공격이면 시전자, 투사체면 투사체다. 넉백은 이 위치에서 멀어지는 쪽으로 민다.</param>
    /// <param name="damageMultiplier">타격의 피해 계수. 여기에 쓴 자원만큼 늘어나는 피해를 곱한다.</param>
    /// <returns>명중했으면 true. 무적이거나 이미 죽었으면 false.</returns>
    public bool TryHit(WorldObject attacker, WorldObject target, float damageMultiplier)
    {
        StatusAttributes attributes = attacker.Status.StatusAttributes;
        float resourceMultiplier = 1.0f + damagePerResource * usedResource;
        HitParameter hitParameter = new HitParameter(attributes.Atk, damageMultiplier * resourceMultiplier, attributes.RollCriticalDamage());
        if (!target.OnHit(ref hitParameter))
        {
            return false;
        }

        owner.OnAttackHit(this);
        NotifyHit(attacker, target);
        return true;
    }

    /// <summary>타격이 명중한 것을 파라미터에 알린다.</summary>
    protected abstract void NotifyHit(WorldObject attacker, WorldObject target);

    /// <summary>실행을 멈추고 쿨타임을 시작한다. 완료 콜백은 부르지 않는다. 실행 중이 아니면 아무 일도 하지 않는다.</summary>
    public void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        coolTime = resourceData.coolTime;
        onComplete = null;
        searchResult.Clear();
    }

    /// <summary>가진 쪽이 부르고, 다 쓰면 DecreaseRefCount 를 부른다.</summary>
    public void IncreaseRefCount()
    {
        ++refCount;
    }

    public void DecreaseRefCount()
    {
        Debug.Assert(refCount > 0, "참조 카운트를 올린 것보다 많이 내렸습니다.");

        if (--refCount == 0)
        {
            Release();
            ActionDataPool.Release(this);
        }
    }

    protected virtual void Release()
    {
        Debug.Assert(!IsRunning, "실행 중인 액션은 풀로 돌려보낼 수 없습니다.");

        Entitys entitys = GameManager.Instance.SceneInstance<Battle>().Entity;
        Debug.Assert(entitys != null);

        entitys.ReleaseSearchMethod(searchMethod);
    }
}

public static class ActionDataPool
{
    private static List<BaseActionData>[] actionDatas;

    public static void Init()
    {
        int loopCount = (int)ActionDataType.Length;
        actionDatas = new List<BaseActionData>[loopCount];

        for (int i = 0; i < loopCount; i++)
        {
            actionDatas[i] = new List<BaseActionData>(32);
        }
    }

    public static BaseActionData GetActionData(BattleUnit owner, BaseActionDataSO data)
    {
        List<BaseActionData> list = actionDatas[(int)data.ActionType];

        BaseActionData actionData = null;
        if (list.Count > 0)
        {
            int index = list.Count - 1;
            actionData = list[index];
            list.RemoveAt(index);
        }
        else
        {
            actionData = CreateActionData(data.ActionType);
        }
        actionData.ResetVariables(owner, data);
        Debug.Assert(actionData != null);
        return actionData;
    }

    private static BaseActionData CreateActionData(ActionDataType type)
    {
        switch (type)
        {
            case ActionDataType.Default:
                return new DefaultActionData();

            case ActionDataType.Random:
                return new RandomActionData();
        }

        return null;
    }

    public static void Release(BaseActionData actionData)
    {
        ActionDataType type = actionData.ActionDataType;
        List<BaseActionData> list = actionDatas[(int)type];
        list.Add(actionData);
    }

    public static void Clear()
    {
        int loopCount = (int)ActionDataType.Length;
        for (int i = 0; i < loopCount; i++)
        {
            actionDatas[i].Clear();
        }
    }
}
