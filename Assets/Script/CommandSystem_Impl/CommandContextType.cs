/// <summary>
/// 명령 종류. 프로젝트가 값을 추가한다.
/// 이 폴더의 코드는 CommandSystem.asmref 로 CommandSystem 어셈블리에 포함된다.
/// 에셋에 저장되지 않으므로 순서와 숫자는 바뀌어도 된다.
/// </summary>
public enum CommandContextType
{
    // 모듈 필수 값: CommandSystem 의 기본 명령이 쓰므로 지우지 않는다.
    SavePoint,
    SetVariable,
    Branch,
    Parallel,
    Join,
    End,
    Start,

    // 프로젝트 값: 아래에 추가한다.
}
