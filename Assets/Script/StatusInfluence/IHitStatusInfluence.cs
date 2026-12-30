using UnityEngine;

public interface IHitStatusInfluence
{
    /// <returns>피격 자체를 없던 것으로 하면 true.</returns>
    public bool RunOnHitAction(ref HitParameter hitParameter);
}
