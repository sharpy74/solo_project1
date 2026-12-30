using UnityEngine;

public abstract class UnitStat : ScriptableObject
{
    [SerializeField] private int _hp;
    public int Hp => _hp;

    [SerializeField] private float _atk;
    public float Atk => _atk;

    [SerializeField] private float _defT0;
    public float DefT0 => _defT0;

    [Tooltip("크리티컬이 될 확률. 0 ~ 1.")]
    [SerializeField, Range(0.0f, 1.0f)] private float _criticalRate;
    public float CriticalRate => _criticalRate;

    [Tooltip("크리티컬일 때 추가되는 피해 비율. 0.5 면 1.5배.")]
    [SerializeField] private float _criticalDamage;
    public float CriticalDamage => _criticalDamage;

    [SerializeField] private float _healMultiplier;
    public float HealMultiplier => _healMultiplier;

    [SerializeField] private float _moveSpeed;
    public float MoveSpeed => _moveSpeed;

    [SerializeField] private float _rotate;
    public float Rotate => _rotate;

    [SerializeField] private BaseActionDataSO[] _actionDatas = System.Array.Empty<BaseActionDataSO>();
    public BaseActionDataSO[] ActionDatas => _actionDatas;
}
