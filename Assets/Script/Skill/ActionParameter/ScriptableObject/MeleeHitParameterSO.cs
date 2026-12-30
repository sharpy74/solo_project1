using UnityEngine;

[CreateAssetMenu(fileName = "MeleeHitParameter", menuName = "Scriptable Objects/ActionParameter/MeleeHit")]
public class MeleeHitParameterSO : ActionParameterSO
{
    [SerializeField] private float damageMultiplier;
    public float DamageMultiplier => damageMultiplier;

    [Tooltip("정면에서 좌우로 이 각도(도) 안에 있는 대상만 맞는다. 180 이면 모든 방향.")]
    [SerializeField] private float hitThresholdAngle;
    public float HitThresholdAngle => hitThresholdAngle;

    [Tooltip("시전자의 위치에서 판정이 닿는 거리(m).")]
    [SerializeField] private float hitRange;
    public float HitRange => hitRange;

    [SerializeField] private LayerMask hitLayer;
    public LayerMask HitLayer => hitLayer;

    [Tooltip("켜면 범위 안의 모두를, 끄면 한 명만 때린다.")]
    [SerializeField] private bool isAreaHit;
    public bool IsAreaHit => isAreaHit;

    public override ActionParameterType ActionParameterType => ActionParameterType.MeleeHit;
}
