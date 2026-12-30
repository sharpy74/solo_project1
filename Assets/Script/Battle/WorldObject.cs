using System.Collections.Generic;
using UnityEngine;

public abstract class WorldObject : MonoBehaviour
{
    [SerializeField] protected Rigidbody rigidBody;
    public Rigidbody Rigidbody => rigidBody;

    [SerializeField] protected Collider colliderComponent;

    public UnitStatus Status { get; protected set; }

    public virtual void Init(string assetName)
    {
    }

    public virtual void OnStart()
    {
    }

    public virtual void OnUpdate(float deltaTime)
    {
        Status.OnUpdate(deltaTime);
    }

    public virtual void OnFixedUpdate(float fixedDeltaTime)
    {
    }

    public bool IsAlive()
    {
        return Status.IsAlive();
    }

    /// <returns>명중했으면 true. 무적이거나 이미 죽었으면 false 이고, 맞지 않은 것으로 처리한다.</returns>
    public virtual bool OnHit(ref HitParameter hitParameter)
    {
        return false;
    }

    public virtual void OnHeal(int value)
    {
    }

    public virtual bool TryExecuteAction(BaseActionData actionData)
    {
        return false;
    }

    public void RemoveStatusInfluences(RemoveStatusInfluenceType removeStatusInfluenceType)
    {
        Status.RemoveStatusInfluences(removeStatusInfluenceType);
    }

    public virtual void Release()
    {
        RemoveStatusInfluences(RemoveStatusInfluenceType.All);
    }
}
