/// <summary>
/// 창 하나의 라이프사이클 상태.
/// Closed → Opening → Opened → Closing → Closed 순으로 전이한다.
/// 전환 도중 반대 요청이 오면 진행 중인 전환을 취소하고 곧바로 반대 방향으로 전이한다.
/// </summary>
public enum UIWindowState
{
    Closed,
    Opening,
    Opened,
    Closing,
}
