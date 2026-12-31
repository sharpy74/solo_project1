using UnityEngine;

[CreateAssetMenu(fileName = "PlayerStatusStat", menuName = "Scriptable Objects/PlayerStatusStat")]
public class PlayerStatusStat : UnitStat
{
    [Header("Attack")]
    [Tooltip("약공격. 순서대로 이어지고, 마지막 뒤에는 처음으로 돌아간다.")]
    [SerializeField] private BaseActionDataSO[] _lightAttacks = System.Array.Empty<BaseActionDataSO>();
    public BaseActionDataSO[] LightAttacks => _lightAttacks;

    [SerializeField] private BaseActionDataSO _heavyAttack;
    public BaseActionDataSO HeavyAttack => _heavyAttack;

    [Tooltip("콤보를 모두 써서 발동한다. 필요한 최소 콤보는 액션의 자원으로 정한다.")]
    [SerializeField] private BaseActionDataSO _skill;
    public BaseActionDataSO Skill => _skill;

    [Tooltip("공격 키를 이 시간(초)보다 오래 누르면 강공격이 된다. 약공격의 판정이 시작되기 전이어야 한다.")]
    [SerializeField] private float _heavyHoldTime = 0.25f;
    public float HeavyHoldTime => _heavyHoldTime;

    [Tooltip("약공격이 끝난 뒤 이 시간(초) 안에 누르면 다음 타로 이어진다.")]
    [SerializeField] private float _comboKeepTime = 0.5f;
    public float ComboKeepTime => _comboKeepTime;

    [Tooltip("공격할 때 대상에게 붙는 속도(m/s).")]
    [SerializeField] private float _attackApproachSpeed = 8.0f;
    public float AttackApproachSpeed => _attackApproachSpeed;

    [Tooltip("공격할 때 대상과 이 거리(m)까지 붙는다. 타격의 판정 거리보다 짧아야 한다.")]
    [SerializeField] private float _attackApproachDistance = 1.0f;
    public float AttackApproachDistance => _attackApproachDistance;
}
