using UnityEngine;

/// <summary>파티가 함께 쓰는 전투 수치.</summary>
[CreateAssetMenu(fileName = "PartyCombatStat", menuName = "Scriptable Objects/PartyCombatStat")]
public class PartyCombatStat : ScriptableObject
{
    [Header("Combo")]
    [SerializeField] private int _maxCombo = 50;
    public int MaxCombo => _maxCombo;

    [Tooltip("마지막으로 콤보가 오른 뒤 이 시간(초)이 지나면 0 이 된다.")]
    [SerializeField] private float _comboKeepTime = 4.0f;
    public float ComboKeepTime => _comboKeepTime;

    [Tooltip("맞을 때마다 줄어드는 비율(%). 줄어드는 양은 올림한다.")]
    [SerializeField, Range(0, 100)] private int _comboLossPercent = 30;
    public int ComboLossPercent => _comboLossPercent;
}
