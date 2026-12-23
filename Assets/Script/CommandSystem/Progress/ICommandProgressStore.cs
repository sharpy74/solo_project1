/// <summary>
/// 그래프 진행 저장소. identifier 단위로 저장·조회·삭제한다.
/// 기본은 <see cref="JsonFileCommandProgressStore"/> 이고, 프로젝트가 구현해 <see cref="CommandSystem.SetProgressStore"/> 로 바꿀 수 있다.
/// 그래프를 시작하는 중에 결과를 바로 쓰므로, 서버에 저장한다면 기록을 미리 받아 두어야 한다.
/// </summary>
public interface ICommandProgressStore
{
    /// <summary>저장된 기록을 읽는다. 없거나 읽기에 실패하면 false 를 반환한다(실패 시 로그는 구현체가 남긴다).</summary>
    bool TryLoad(int identifier, out CommandProgressRecord record);

    void Save(CommandProgressRecord record);

    void Delete(int identifier);
}
