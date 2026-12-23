/// <summary>
/// 씬을 나갈 때의 진행 처리 방식. 프로젝트가 값을 추가하고 ICommandSystemHost.OnGraphInterrupted 에서 처리한다.
/// 에셋에 숫자로 저장되므로 이미 쓴 값의 숫자는 바꾸지 않는다.
/// </summary>
public enum CommandResetFlag
{
    // 모듈 필수 값: 새 그래프의 기본값이다.
    None = 0,

    // 프로젝트 값: 숫자를 지정해 아래에 추가한다.
}
