/// <summary>
/// 씬 종료 시 진행 처리 방식. 현재는 None 만 둔다(확장 지점).
/// 값을 추가하면 CommandSystem.OnExitScene 에서 분기한다(설계 문서 6.1).
/// </summary>
public enum CommandResetFlag
{
    None,
}
