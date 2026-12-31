using TMPro;
using UnityEngine;

/// <summary>HUD 에 표시할 값.</summary>
public readonly struct HUDParameter
{
    public readonly PartyCombatState combatState;

    /// <summary>스킬을 쓸 수 있는 최소 콤보.</summary>
    public readonly int skillCombo;

    public HUDParameter(PartyCombatState combatState, int skillCombo)
    {
        this.combatState = combatState;
        this.skillCombo = skillCombo;
    }
}

/// <summary>전투 중에 항상 떠 있는 화면. 값을 읽어 보여주기만 한다.</summary>
// TODO: 체력, 콤보 유지 시간, 지원 사격 표시를 추가한다.
public class HUD : UIWindowBase<HUDParameter>
{
    // 필수 참조
    [Header("Combo")]
    [SerializeField] private TextMeshProUGUI _comboText;
    [SerializeField] private TextMeshProUGUI _skillReadyText;

    public override bool CanClose => false;

    protected override void OnOpen()
    {
        Param.combatState.ComboChanged += OnComboChanged;
        OnComboChanged(Param.combatState.Combo);
    }

    protected override void OnClose()
    {
        Param.combatState.ComboChanged -= OnComboChanged;
    }

    /// <summary>다른 창이 없을 때 뒤로 가기를 눌렀다.</summary>
    public override void OnBack()
    {
        // TODO: 일시정지 메뉴를 띄운다.
    }

    private void OnComboChanged(int combo)
    {
        _comboText.enabled = combo > 0;
        _comboText.SetText("COMBO {0}", combo);

        _skillReadyText.enabled = combo >= Param.skillCombo;
    }
}
