using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Player 액션 맵의 입력을 연결된 플레이어에게 전달한다. 누구에게 연결할지는 BattleTeam 이 정한다.
/// 이동 방향의 기준은 BattleCamera 가 정한다.
/// </summary>
public class PlayerInputController
{
    private readonly BattleCamera battleCamera;
    private readonly InputAction moveAction;
    private readonly InputAction switchAction;

    private Player player;

    /// <summary>이번 프레임에 교대 키를 눌렀는지.</summary>
    public bool IsSwitchPressed => switchAction.WasPressedThisFrame();

    public PlayerInputController(BattleCamera battleCamera)
    {
        this.battleCamera = battleCamera;

        // 프로젝트 전역 액션(InputSystem_Actions)은 Input System 이 플레이 시작 때 활성화한다.
        moveAction = InputSystem.actions.FindAction("Player/Move", true);

        // 교대 키가 정해지지 않아 기본으로 있는 Next(키보드 2, 패드 오른쪽 십자키)를 임시로 쓴다.
        switchAction = InputSystem.actions.FindAction("Player/Next", true);
    }

    public void Connect(Player player)
    {
        this.player = player;
    }

    /// <summary>연결을 끊는다. 마지막 입력대로 계속 움직이지 않도록 이동을 멈춘다.</summary>
    public void Disconnect()
    {
        player.SetMoveDirection(Vector3.zero, 0.0f);
        player = null;
    }

    /// <summary>연결된 플레이어가 있을 때만 부른다.</summary>
    public void OnUpdate()
    {
        Vector2 input = moveAction.ReadValue<Vector2>();
        player.SetMoveDirection(battleCamera.ToWorldDirection(input), input.magnitude);
    }
}
