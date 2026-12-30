using System.Collections.Generic;
using UnityEngine;

public class StatusAttributes
{
    public int Hp { get; private set; }
    public int MaxHp { get; private set; }

    public float Atk { get; private set; }
    public float DefT0 { get; private set; }

    /// <summary>크리티컬이 될 확률. 0 ~ 1.</summary>
    public float CriticalRate { get; private set; }

    /// <summary>크리티컬일 때 추가되는 피해 비율. 0.5 면 1.5배.</summary>
    public float CriticalDamage { get; private set; }

    public float HealMultiplier { get; private set; }

    public int StunCount { get; private set; }
    public bool Knockback { get; private set; }

    public float MoveSpeed { get; private set; }
    public float RotateSpeed { get; private set; }

    public ClampValuePair<float, float> haste;
    public float Haste => haste.ClampValue;

    public virtual void ApplyStat(UnitStat stat)
    {
        MaxHp = Hp = stat.Hp;
        Atk = stat.Atk;

        DefT0 = stat.DefT0;

        CriticalRate = stat.CriticalRate;
        CriticalDamage = stat.CriticalDamage;

        HealMultiplier = stat.HealMultiplier;

        Knockback = false;

        MoveSpeed = stat.MoveSpeed;
        RotateSpeed = stat.Rotate;
        haste = new ClampValuePair<float, float>();
        StunCount = 0;
    }

    public bool IsAlive()
    {
        return Hp > 0;
    }

    /// <summary>크리티컬인지 정한다. 공격이 명중할 때마다 부른다.</summary>
    /// <returns>크리티컬이면 추가 피해 비율, 아니면 0.</returns>
    public float RollCriticalDamage()
    {
        return Random.value < CriticalRate ? CriticalDamage : 0.0f;
    }

    public void ApplyDamage(int damage, out int trueDamage)
    {
        Hp -= damage;

        trueDamage = damage;
        if (Hp < 0)
        {
            trueDamage += Hp;
            Hp = 0;
        }
    }

    public void ApplyHeal(int value, out int trueHeal)
    {
        Hp += value;

        trueHeal = value;
        if (Hp > MaxHp)
        {
            trueHeal += MaxHp - Hp;
            Hp = MaxHp;
        }
    }

    public void ChangeMoveSpeed(float value)
    {
        MoveSpeed += value;
    }

    public void IncreaseStunCount()
    {
        ++StunCount;
    }

    public void DecreaseStunCount()
    {
        --StunCount;
    }

    public bool TrySetKnockbackState(bool knockback)
    {
        if (Knockback == knockback)
        {
            return false;
        }

        Knockback = knockback;
        return true;
    }
}
