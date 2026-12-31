using System;
using UnityEngine;

/// <summary>파티가 함께 쓰는 전투 상태. PlayerTeam 이 하나만 가지므로 교대해도 유지된다.</summary>
public class PartyCombatState
{
    private readonly PartyCombatStat stat;

    private float comboRemainTime;

    public int Combo { get; private set; }

    /// <summary>콤보가 바뀌었다. 바뀐 뒤의 콤보를 넘긴다.</summary>
    public event Action<int> ComboChanged;

    public PartyCombatState(PartyCombatStat stat)
    {
        Debug.Assert(stat != null);
        this.stat = stat;
    }

    /// <summary>콤보를 올리고 유지 시간을 처음으로 되돌린다.</summary>
    public void AddCombo(int value)
    {
        Debug.Assert(value > 0, "올리는 콤보는 0 보다 커야 합니다.");

        comboRemainTime = stat.ComboKeepTime;
        SetCombo(Mathf.Min(Combo + value, stat.MaxCombo));
    }

    /// <summary>파티의 캐릭터가 맞았다. 유지 시간은 바뀌지 않는다.</summary>
    public void ReduceComboByHit()
    {
        // 실수로 계산해 올리면 오차 때문에 1 이 더 줄 수 있어 정수로 계산한다.
        int loss = (Combo * stat.ComboLossPercent + 99) / 100;
        SetCombo(Combo - loss);
    }

    /// <summary>콤보를 모두 쓴다.</summary>
    /// <returns>쓴 콤보.</returns>
    public int ConsumeCombo()
    {
        int consumed = Combo;
        SetCombo(0);
        return consumed;
    }

    public void OnUpdate(float deltaTime)
    {
        if (Combo == 0)
        {
            return;
        }

        comboRemainTime -= deltaTime;
        if (comboRemainTime <= 0.0f)
        {
            SetCombo(0);
        }
    }

    private void SetCombo(int combo)
    {
        if (Combo == combo)
        {
            return;
        }

        Combo = combo;
        ComboChanged?.Invoke(combo);
    }
}
