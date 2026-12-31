using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 공격 입력을 약공격 연타, 강공격, 스킬로 바꾼다. 실제 실행은 Player 가 한다.
/// 누르는 즉시 약공격을 시작하고, HeavyHoldTime 넘게 누르고 있으면 타격 전에 강공격으로 바꾼다.
/// </summary>
public class PlayerAttack
{
    private enum AttackInput
    {
        None,
        Attack,
        Skill,
    }

    private readonly Player player;
    private readonly PlayerStatusStat stat;

    private readonly List<BaseActionData> lightAttacks;
    private readonly BaseActionData heavyAttack;
    private readonly BaseActionData skill;

    // 다음에 나갈 약공격.
    private int comboIndex;
    private float comboRemainTime;

    // 공격 중에 누른 입력. 마지막에 누른 하나만 기억한다.
    private AttackInput bufferedInput;

    private bool isHeld;
    private float heldTime;

    // 지금 약공격을 시작한 입력을 아직 떼지 않았는지. 계속 누르면 강공격으로 바뀐다.
    private bool canTurnHeavy;

    public PlayerAttack(Player player, PlayerStatusStat stat)
    {
        this.player = player;
        this.stat = stat;

        BaseActionDataSO[] lightAttackSOs = stat.LightAttacks;
        int count = lightAttackSOs.Length;
        Debug.Assert(count > 0, "약공격이 없습니다.");

        lightAttacks = new List<BaseActionData>(count);
        for (int i = 0; i < count; i++)
        {
            AssertHitAfterHoldTime(lightAttackSOs[i]);
            lightAttacks.Add(CreateAttack(lightAttackSOs[i]));
        }

        Debug.Assert(stat.HeavyAttack != null, "강공격이 없습니다.");
        heavyAttack = CreateAttack(stat.HeavyAttack);

        Debug.Assert(stat.Skill != null, "스킬이 없습니다.");
        skill = CreateAttack(stat.Skill);
    }

    /// <summary>강공격으로 바뀌기 전에 약공격이 먼저 맞으면 둘 다 맞게 되므로 데이터를 확인한다.</summary>
    [System.Diagnostics.Conditional("UNITY_ASSERTIONS")]
    private void AssertHitAfterHoldTime(BaseActionDataSO actionSO)
    {
        ActionParameterSO[] parameters = actionSO.ActionParameters;
        int count = parameters.Length;
        for (int i = 0; i < count; i++)
        {
            Debug.Assert(actionSO.RunDelay + parameters[i].RunDelay > stat.HeavyHoldTime, $"약공격의 판정은 HeavyHoldTime 보다 늦게 시작해야 합니다. action: {actionSO.name}");
        }
    }

    private BaseActionData CreateAttack(BaseActionDataSO actionSO)
    {
        BaseActionData attack = ActionDataPool.GetActionData(player, actionSO);
        attack.IncreaseRefCount();
        return attack;
    }

    /// <summary>공격 키를 눌렀다.</summary>
    public void Press()
    {
        bufferedInput = AttackInput.Attack;
        isHeld = true;
        heldTime = 0.0f;
        canTurnHeavy = false;
    }

    /// <summary>스킬 키를 눌렀다.</summary>
    public void PressSkill()
    {
        bufferedInput = AttackInput.Skill;
        canTurnHeavy = false;
    }

    /// <summary>공격 키를 뗐다.</summary>
    public void ReleaseHold()
    {
        isHeld = false;
        canTurnHeavy = false;
    }

    /// <summary>기억한 입력과 연타 순서를 버린다. 공격이 끊겼을 때 부른다.</summary>
    public void Reset()
    {
        bufferedInput = AttackInput.None;
        ReleaseHold();
        comboIndex = 0;
    }

    public void UpdateCoolTime(float deltaTime, float haste)
    {
        int count = lightAttacks.Count;
        for (int i = 0; i < count; i++)
        {
            lightAttacks[i].OnUpdate(deltaTime, haste);
        }
        heavyAttack.OnUpdate(deltaTime, haste);
        skill.OnUpdate(deltaTime, haste);
    }

    /// <summary>입력에 맞는 공격을 시작한다. 공격할 수 있는 상태(Idle, Action)에서만 부른다.</summary>
    public void OnUpdate(float deltaTime)
    {
        if (isHeld)
        {
            heldTime += deltaTime;
        }

        if (player.IsActing)
        {
            comboRemainTime = stat.ComboKeepTime;
        }
        else
        {
            comboRemainTime -= deltaTime;
            if (comboRemainTime <= 0.0f)
            {
                comboIndex = 0;
            }
        }

        bool isHeavyHeld = isHeld && heldTime >= stat.HeavyHoldTime;
        if (canTurnHeavy && isHeavyHeld)
        {
            StartHeavyAttack();
            return;
        }

        if (bufferedInput == AttackInput.None || (player.IsActing && !player.CanStartNextAction))
        {
            return;
        }

        AttackInput input = bufferedInput;
        bufferedInput = AttackInput.None;
        if (input == AttackInput.Skill)
        {
            StartSkill();
        }
        else if (isHeavyHeld)
        {
            StartHeavyAttack();
        }
        else
        {
            StartLightAttack();
        }
    }

    private void StartLightAttack()
    {
        BaseActionData attack = lightAttacks[comboIndex];
        if (!player.TryAttack(attack))
        {
            return;
        }

        comboIndex = (comboIndex + 1) % lightAttacks.Count;
        canTurnHeavy = isHeld;
    }

    private void StartHeavyAttack()
    {
        canTurnHeavy = false;
        if (player.TryAttack(heavyAttack))
        {
            comboIndex = 0;
        }
    }

    private void StartSkill()
    {
        if (player.TrySkill(skill))
        {
            comboIndex = 0;
        }
    }

    /// <summary>공격 액션을 반납한다. 실행 중인 공격은 먼저 멈춰야 한다.</summary>
    public void Release()
    {
        int count = lightAttacks.Count;
        for (int i = 0; i < count; i++)
        {
            lightAttacks[i].DecreaseRefCount();
        }
        lightAttacks.Clear();

        heavyAttack.DecreaseRefCount();
        skill.DecreaseRefCount();
    }
}
