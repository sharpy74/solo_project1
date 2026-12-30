using UnityEngine;

public abstract class StatusInfluence
{
    protected WorldObject owner;
    public abstract StatusInfluenceType InfluenceType { get; }
    public AddStatusInfluenceType AddStatusInfluenceType { get; private set; }
    public abstract RemoveStatusInfluenceType RemoveStatusInfluenceType { get; }
    public float Duration { get; protected set; }

    public virtual void OnStart(WorldObject unit, WorldObject caster, AddStatusInfluenceData data)
    {
        owner = unit;

        AddStatusInfluenceType = data.addStatusInfluenceType;
        Duration = data.duration;
    }

    protected abstract void OnEnd();

    public virtual void AddInfluence(WorldObject caster, AddStatusInfluenceData data)
    {
        switch (data.addStatusInfluenceType)
        {
            case AddStatusInfluenceType.Independent:
            case AddStatusInfluenceType.Unique:
                Debug.Assert(false);
                break;
            case AddStatusInfluenceType.Stack:
                Duration += data.duration;
                break;
        }
    }

    public virtual void Replace(WorldObject caster, AddStatusInfluenceData data)
    {
        Debug.Assert(data.addStatusInfluenceType == AddStatusInfluenceType.Unique);

        OnEnd();
        OnStart(owner, caster, data);
    }

    public virtual void RemoveInfluence()
    {
        Duration = 0.0f;
    }

    public virtual bool OnUpdate(float deltaTime)
    {
        Duration -= deltaTime;
        if (Duration < 0)
        {
            OnEnd();
            return true;
        }
        return false;
    }
}
