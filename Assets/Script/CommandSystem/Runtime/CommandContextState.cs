/// <summary>
/// 노드 실행 중에만 필요한 임시 상태(대기 코루틴, 취소 토큰 등)의 기반 클래스.
/// <see cref="CommandContext.CreateState"/> 로 생성되고, runner 가 명령 타입별로 풀링한다.
/// </summary>
public abstract class CommandContextState
{
    /// <summary>풀에 반환되기 직전에 호출된다. 보유한 참조를 비운다.</summary>
    public virtual void Reset()
    {
    }
}
