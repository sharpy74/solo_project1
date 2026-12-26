using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전투에 참여한 팀을 관리한다. 팀원 중 한 명만 전장에 나와 있고, 입력과 카메라는 그 팀원에게만 연결한다.
/// Player 를 생성하거나 파괴하지 않는다. 만들어진 Player 를 AddMember 로 등록해서 쓴다.
/// </summary>
public class BattleTeam
{
    private const int MemberCapacity = 2;
    private const int NoActiveIndex = -1;

    private readonly List<Player> members = new List<Player>(MemberCapacity);
    private readonly PlayerInputController inputController;
    private readonly BattleCamera battleCamera;

    private int activeIndex = NoActiveIndex;

    /// <summary>교대할 수 있는 팀원. 순서가 교대 순서다.</summary>
    public IReadOnlyList<Player> Members => members;

    public bool HasActivePlayer => activeIndex != NoActiveIndex;

    /// <summary>조작 중인 팀원. HasActivePlayer 가 true 일 때만 쓴다.</summary>
    public Player ActivePlayer
    {
        get
        {
            Debug.Assert(HasActivePlayer, "아직 전장에 나온 팀원이 없습니다.");
            return members[activeIndex];
        }
    }

    public BattleTeam(BattleCamera battleCamera)
    {
        this.battleCamera = battleCamera;
        inputController = new PlayerInputController(battleCamera);


    }

    /// <summary>팀원을 대기 상태로 등록한다. Init 과 OnStart 가 끝난 Player 여야 한다.</summary>
    public void AddMember(Player player)
    {
        Debug.Assert(!members.Contains(player), "이미 등록된 팀원입니다.");

        player.ExitField();
        members.Add(player);
    }

    /// <summary>첫 번째 팀원을 전장에 내보내고 조작을 시작한다. 팀원을 모두 등록한 뒤 한 번 부른다.</summary>
    public void Deploy(Vector3 position, Quaternion rotation)
    {
        Debug.Assert(members.Count > 0, "등록된 팀원이 없습니다.");
        Debug.Assert(!HasActivePlayer, "이미 전장에 나온 팀원이 있습니다.");

        Activate(0, position, rotation);
    }

    /// <summary>입력을 처리한다. 같은 프레임에 반영되도록 유닛을 갱신하기 전에 부른다.</summary>
    public void OnUpdate()
    {
        if (!HasActivePlayer)
        {
            return;
        }

        if (inputController.IsSwitchPressed)
        {
            TrySwitch();
        }

        inputController.OnUpdate();
    }

    /// <summary>다음 순서의 팀원과 교대한다. 새 팀원은 조작 중이던 팀원의 위치와 방향으로 바로 나온다.</summary>
    /// <returns>교대할 수 있는 팀원이 없으면 false.</returns>
    public bool TrySwitch()
    {
        Debug.Assert(HasActivePlayer, "아직 전장에 나온 팀원이 없습니다.");

        int nextIndex = FindNextAliveIndex();
        if (nextIndex == NoActiveIndex)
        {
            return false;
        }

        Player previous = members[activeIndex];
        Vector3 position = previous.transform.position;
        Quaternion rotation = previous.transform.rotation;

        inputController.Disconnect();
        previous.ExitField();

        Activate(nextIndex, position, rotation);
        return true;
    }

    /// <summary>입력과 카메라 연결을 끊고 등록을 비운다. 팀원이 파괴되기 전에 부른다.</summary>
    public void Release()
    {
        if (HasActivePlayer)
        {
            inputController.Disconnect();
            battleCamera.ClearTarget();
            activeIndex = NoActiveIndex;
        }

        members.Clear();
    }

    private void Activate(int index, Vector3 position, Quaternion rotation)
    {
        activeIndex = index;

        Player player = members[index];
        player.EnterField(position, rotation);
        inputController.Connect(player);
        battleCamera.SetTarget(player.transform);
    }

    /// <returns>조작 중인 팀원을 뺀 나머지 중 다음 순서의 살아 있는 팀원. 없으면 NoActiveIndex.</returns>
    private int FindNextAliveIndex()
    {
        int memberCount = members.Count;
        for (int i = 1; i < memberCount; i++)
        {
            int index = (activeIndex + i) % memberCount;
            if (members[index].IsAlive())
            {
                return index;
            }
        }

        return NoActiveIndex;
    }
}
