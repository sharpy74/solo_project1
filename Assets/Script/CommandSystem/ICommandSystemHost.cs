/// <summary>
/// CommandSystem 이 프로젝트에 요청하는 동작. 프로젝트가 구현해 <see cref="CommandSystem.SetHost"/> 로 등록한다.
/// CommandSystem 어셈블리는 게임 코드를 참조할 수 없으므로 게임마다 다른 처리는 이 인터페이스로 받는다.
/// </summary>
public interface ICommandSystemHost
{
    /// <summary>게임을 멈춘다. 겹친 일시정지는 CommandSystem 이 세므로 첫 일시정지 때 한 번만 호출된다.</summary>
    void Pause();

    /// <summary>게임을 재개한다. 마지막 일시정지가 풀릴 때 한 번만 호출된다.</summary>
    void Resume();

    /// <summary>
    /// 씬을 나가면서 실행 중이던 그래프가 정지된 뒤 그래프마다 호출된다.
    /// <see cref="CommandGraphData.ResetFlag"/> 에 따라 <see cref="CommandSystem.ResetProgress"/> 로 진행을 지울 수 있다.
    /// 이 안에서 그래프를 시작하면 안 된다.
    /// </summary>
    void OnGraphInterrupted(CommandGraphData data);
}
