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
    WaitCondition,

    // 프로젝트 값: 아래에 추가한다.
    WaitEnterScene,
    WaitForSeconds,
}
