/// <summary>
/// 그래프 진행 저장소. identifier 단위로 저장·조회·삭제한다.
/// 프로젝트 세이브 시스템이 생기면 구현체만 교체한다.
/// </summary>
public interface ICommandProgressStore
{
    /// <summary>저장된 기록을 읽는다. 없거나 읽기에 실패하면 false 를 반환한다(실패 시 로그는 구현체가 남긴다).</summary>
    bool TryLoad(int identifier, out CommandProgressRecord record);

    void Save(CommandProgressRecord record);

    void Delete(int identifier);
}
