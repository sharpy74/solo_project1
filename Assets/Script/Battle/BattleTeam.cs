using System.Collections.Generic;

/// <summary>
/// 전투에 참여한 한 팀. 멤버를 갱신하고, 전투가 끝나면 반납한다.
/// 멤버의 생성과 파괴는 Entitys 가 하고, 만들어진 유닛을 AddMember 로 등록해서 쓴다. 등록하지 않은 유닛은 갱신되지 않는다.
/// 전멸했는지만 알려 준다. 남은 웨이브가 있을 수 있으므로 승패는 Battle 이 정한다.
/// </summary>
public class BattleTeam<T> where T : BattleUnit
{
    protected readonly List<T> members;
    private readonly Entitys entitys;

    public IReadOnlyList<T> Members => members;

    /// <summary>모든 멤버가 죽었는지. 멤버가 없으면 아직 나오지 않은 것이므로 false 다.</summary>
    public bool IsAllDead
    {
        get
        {
            int count = members.Count;
            for (int i = 0; i < count; i++)
            {
                if (members[i].IsAlive())
                {
                    return false;
                }
            }

            return count > 0;
        }
    }

    public BattleTeam(Entitys entitys, int capacity)
    {
        this.entitys = entitys;
        members = new List<T>(capacity);
    }

    /// <summary>멤버를 등록한다. Init 과 OnStart 가 끝난 유닛이어야 한다.</summary>
    public virtual void AddMember(T unit)
    {
        Debug.Assert(!members.Contains(unit), "이미 등록된 멤버입니다.");

        members.Add(unit);
    }

    public virtual void OnUpdate(float deltaTime)
    {
        // 갱신하는 동안 등록된 멤버는 다음 프레임부터 갱신한다.
        int count = members.Count;
        for (int i = 0; i < count; i++)
        {
            T unit = members[i];
            if (unit.IsAlive())
            {
                unit.OnUpdate(deltaTime);
            }
        }
    }

    public void OnFixedUpdate(float fixedDeltaTime)
    {
        int count = members.Count;
        for (int i = 0; i < count; i++)
        {
            T unit = members[i];
            if (unit.IsAlive())
            {
                unit.OnFixedUpdate(fixedDeltaTime);
            }
        }
    }

    /// <summary>멤버를 모두 반납하고 등록을 비운다. 유닛이 액션을 반납하므로 Entitys 를 정리하기 전에 부른다.</summary>
    public virtual void Release()
    {
        int count = members.Count;
        for (int i = 0; i < count; i++)
        {
            entitys.DestroyBattleUnit(members[i]);
        }
        members.Clear();
    }
}
