using UnityEngine;

/// <summary>
/// 전투 카메라. 조작 중인 캐릭터를 따라가고, 이동 입력의 기준이 되는 방향을 제공한다.
/// 캐릭터를 교대할 때는 SetTarget 으로 추적 대상만 바꾼다.
/// </summary>
[RequireComponent(typeof(Camera))]
public class BattleCamera : MonoBehaviour
{
    [SerializeField] private float _distance = 4.0f;
    [SerializeField] private float _targetHeight = 1.2f;
    [SerializeField] private float _pitch = 15.0f;
    [SerializeField] private float _yaw = 0.0f;

    private Transform target;

    private void Awake()
    {
        // 추적 대상이 정해질 때까지 LateUpdate 를 돌리지 않는다.
        enabled = false;
    }

    /// <summary>추적 대상을 바꾼다. 카메라는 새 대상의 위치로 바로 이동한다.</summary>
    public void SetTarget(Transform target)
    {
        this.target = target;
        enabled = true;

        Follow();
    }

    /// <summary>추적을 멈춘다. 카메라는 마지막 위치에 남는다. 대상이 파괴되기 전에 불러야 한다.</summary>
    public void ClearTarget()
    {
        target = null;
        enabled = false;
    }

    /// <summary>화면 기준 입력을 월드의 수평 이동 방향으로 바꾼다. 길이는 입력의 길이와 같다.</summary>
    public Vector3 ToWorldDirection(Vector2 input)
    {
        // 카메라가 위아래로 기울어도 길이가 줄지 않도록 수평 회전만 쓴다.
        return Quaternion.Euler(0.0f, _yaw, 0.0f) * new Vector3(input.x, 0.0f, input.y);
    }

    private void LateUpdate()
    {
        // 캐릭터의 이동이 끝난 뒤에 따라간다.
        Follow();
    }

    private void Follow()
    {
        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0.0f);
        Vector3 lookPosition = target.position + Vector3.up * _targetHeight;

        transform.SetPositionAndRotation(lookPosition - rotation * Vector3.forward * _distance, rotation);
    }
}
