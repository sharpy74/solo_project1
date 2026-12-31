using UnityEngine;

/// <summary>
/// 플레이어 팀. 입력과 카메라는 조작 중인 팀원 한 명에게만 연결한다.
/// 교대해도 하던 동작은 끊지 않는다. 조작 중이 아닌 팀원은 대기 상태가 되면 퇴장하므로, 그동안은 여러 명이 전장에 있을 수 있다.
/// </summary>
public class PlayerTeam : BattleTeam<Player>
{
    private const int MemberCapacity = 2;
    private const int NoActiveIndex = -1;

    // 교대할 때 앞 팀원에게서 새 팀원이 나오는 자리까지의 거리(m).
    private const float EnterDistance = 1.0f;

    private readonly PlayerInputController inputController;
    private readonly BattleCamera battleCamera;

    /// <summary>콤보처럼 교대해도 유지되는 상태. Init 뒤에 쓴다.</summary>
    public PartyCombatState CombatState { get; private set; }

    // 멤버의 순서가 교대 순서다.
    private int activeIndex = NoActiveIndex;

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

    public PlayerTeam(Entitys entitys, BattleCamera battleCamera) : base(entitys, MemberCapacity)
    {
        this.battleCamera = battleCamera;
        inputController = new PlayerInputController(battleCamera);
    }

    /// <summary>에셋을 로드한 뒤, 팀원을 등록하기 전에 한 번 부른다.</summary>
    public void Init(PartyCombatStat combatStat)
    {
        Debug.Assert(CombatState == null, "이미 초기화했습니다.");

        CombatState = new PartyCombatState(combatStat);
    }

    /// <summary>팀원을 대기 상태로 등록한다.</summary>
    public override void AddMember(Player player)
    {
        Debug.Assert(CombatState != null, "Init 을 먼저 불러야 합니다.");

        player.JoinParty(CombatState);
        player.ExitField();
        base.AddMember(player);
    }

    /// <summary>첫 번째 팀원을 전장에 내보내고 조작을 시작한다. 팀원을 모두 등록한 뒤 한 번 부른다.</summary>
    public void Deploy(Vector3 position, Quaternion rotation)
    {
        Debug.Assert(members.Count > 0, "등록된 팀원이 없습니다.");
        Debug.Assert(!HasActivePlayer, "이미 전장에 나온 팀원이 있습니다.");

        members[0].EnterField(position, rotation);
        Control(0);
    }

    public override void OnUpdate(float deltaTime)
    {
        // 누른 프레임에 바로 반영되도록 팀원을 갱신하기 전에 입력을 처리한다.
        UpdateInput();
        base.OnUpdate(deltaTime);

        // 시간이 다 된 프레임에 맞힌 공격도 콤보를 이어가도록 팀원을 갱신한 뒤에 센다.
        CombatState.OnUpdate(deltaTime);
    }

    private void UpdateInput()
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

    /// <summary>
    /// 다음 순서의 팀원과 교대한다. 조작 중이던 팀원이 하던 동작이 있으면 전장에 남아 마저 한다.
    /// 새 팀원은 언제나 조작 중이던 팀원의 뒤에 나온다.
    /// 앞서 교대한 팀원이 퇴장하기 전에는 다시 교대할 수 없다. 조작 중이던 팀원이 쓰러졌을 때만 남아 있는 팀원의 조작을 그 자리에서 이어받는다.
    /// </summary>
    /// <returns>교대할 수 없으면 false.</returns>
    public bool TrySwitch()
    {
        Debug.Assert(HasActivePlayer, "아직 전장에 나온 팀원이 없습니다.");

        int nextIndex = FindNextAliveIndex();
        if (nextIndex == NoActiveIndex)
        {
            return false;
        }

        Player previous = members[activeIndex];
        Player next = members[nextIndex];

        if (next.IsOnField && previous.IsAlive())
        {
            return false;
        }

        inputController.Disconnect();

        if (!next.IsOnField)
        {
            Vector3 position = previous.FindPlaceBehind(EnterDistance);
            next.EnterField(position, previous.transform.rotation);
        }
        else
        {
            next.CancelExitField();
        }

        previous.RequestExitField();

        Control(nextIndex);
        return true;
    }

    public override void Release()
    {
        // 입력과 카메라 연결을 끊은 뒤에 팀원을 파괴한다.
        if (HasActivePlayer)
        {
            inputController.Disconnect();
            battleCamera.ClearTarget();
            activeIndex = NoActiveIndex;
        }

        base.Release();
    }

    /// <summary>전장에 나와 있는 팀원에게 입력과 카메라를 연결한다.</summary>
    private void Control(int index)
    {
        activeIndex = index;

        Player player = members[index];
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
