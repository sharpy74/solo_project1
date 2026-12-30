using UnityEngine;

/// <summary>공격 한 번의 값. 피해는 맞는 쪽의 방어력을 받아 계산한다.</summary>
public readonly struct HitParameter
{
    public readonly float atk;
    public readonly float damageMultiplier;

    /// <summary>크리티컬이면 추가 피해 비율, 아니면 0.</summary>
    public readonly float criticalDamage;

    public HitParameter(float atk, float damageMultiplier, float criticalDamage)
    {
        this.atk = atk;
        this.damageMultiplier = damageMultiplier;
        this.criticalDamage = criticalDamage;
    }

    /// <param name="def">맞는 쪽의 방어력.</param>
    /// <returns>최소 1.</returns>
    public int GetDamage(float def)
    {
        float value = atk * damageMultiplier * (1.0f + criticalDamage);
        value -= def;

        return Mathf.Max(1, Mathf.RoundToInt(value));
    }
}
