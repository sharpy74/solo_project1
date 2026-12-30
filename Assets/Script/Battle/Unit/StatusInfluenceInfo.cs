using System.Collections.Generic;
using System.Diagnostics;

public class StatusInfluenceInfo
{
    private WorldObject owner;

    private List<StatusInfluence> _statusInfluences;
    private Entitys entitys;

    public StatusInfluenceInfo(WorldObject owner)
    {
        this.owner = owner;

        _statusInfluences = new List<StatusInfluence>(16);
        entitys = GameManager.Instance.SceneInstance<Battle>().Entity;
    }

    public void OnUpdate(float deltaTime)
    {
        int influenceTypeCount = _statusInfluences.Count;
        for (int i = 0; i < influenceTypeCount;)
        {
            bool isRemoved = _statusInfluences[i].OnUpdate(deltaTime);
            if (isRemoved)
            {
                StatusInfluence statusInfluence = _statusInfluences[i];
                entitys.ReleaseStatusInfluence(statusInfluence);

                _statusInfluences.RemoveAtSwapBack(i);
                --influenceTypeCount;
            }
            else
            {
                ++i;
            }
        }
    }

    /// <returns>무적처럼 피격을 없던 것으로 하는 상태이상이 있으면 true.</returns>
    public bool RunOnHitStatusInfluence(ref HitParameter hitParameter)
    {
        bool isIgnored = false;
        int influenceTypeCount = _statusInfluences.Count;
        for (int i = 0; i < influenceTypeCount; ++i)
        {
            IHitStatusInfluence hitStatusInfluence = _statusInfluences[i] as IHitStatusInfluence;
            if (hitStatusInfluence != null)
            {
                isIgnored |= hitStatusInfluence.RunOnHitAction(ref hitParameter);
            }
        }

        return isIgnored;
    }

    public void ApplyStatusInfluence(WorldObject caster, AddStatusInfluenceData data)
    {
        Debug.Assert(entitys != null);

        switch (data.addStatusInfluenceType)
        {
            case AddStatusInfluenceType.Stack:
                {
                    StatusInfluence preStatusInfluence = FindStatusInfluenceOrNull(data.statusInfluenceType, data.addStatusInfluenceType);
                    if (preStatusInfluence != null)
                    {
                        preStatusInfluence.AddInfluence(caster, data);
                        return;
                    }
                }
                break;

            case AddStatusInfluenceType.Unique:
                {
                    StatusInfluence preStatusInfluence = FindStatusInfluenceOrNull(data.statusInfluenceType, data.addStatusInfluenceType);
                    if (preStatusInfluence != null)
                    {
                        preStatusInfluence.Replace(caster, data);
                        return;
                    }
                }
                break;
        }

        StatusInfluence statusInfluence = entitys.GetStatusInfluence(data.statusInfluenceType);
        statusInfluence.OnStart(owner, caster, data);

        _statusInfluences.Add(statusInfluence);
    }

    public StatusInfluence FindStatusInfluenceOrNull(StatusInfluenceType statusInfluenceType, AddStatusInfluenceType addStatusInfluenceType)
    {
        int influenceTypeCount = _statusInfluences.Count;
        for (int i = 0; i < influenceTypeCount; i++)
        {
            StatusInfluence statusInfluence = _statusInfluences[i];
            if (statusInfluence.InfluenceType == statusInfluenceType && statusInfluence.AddStatusInfluenceType == addStatusInfluenceType)
            {
                return statusInfluence;
            }
        }
        return null;
    }

    public void FindStatusInfluences(StatusInfluenceType statusInfluenceType, AddStatusInfluenceType addStatusInfluenceType, List<StatusInfluence> statusInfluences)
    {
        int influenceTypeCount = _statusInfluences.Count;
        for (int i = 0; i < influenceTypeCount; i++)
        {
            StatusInfluence statusInfluence = _statusInfluences[i];
            if (statusInfluence.InfluenceType == statusInfluenceType && statusInfluence.AddStatusInfluenceType == addStatusInfluenceType)
            {
                statusInfluences.Add(statusInfluence);
            }
        }
    }

    public void RemoveStatusInfluences(RemoveStatusInfluenceType type)
    {
        int influenceTypeCount = _statusInfluences.Count;
        for (int i = 0; i < influenceTypeCount; ++i)
        {
            if ((_statusInfluences[i].RemoveStatusInfluenceType & type) != 0)
            {
                _statusInfluences[i].RemoveInfluence();
            }
        }
    }
}
