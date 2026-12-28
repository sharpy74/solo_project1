using UnityEngine.InputSystem;

/// <summary>뒤로 가기 입력(안드로이드 뒤로 가기 버튼, Esc)을 읽는다. 무엇을 할지는 각 씬이 정한다.</summary>
public static class BackInput
{
    // 프로젝트 전역 액션(InputSystem_Actions)은 Input System 이 플레이 시작 때 활성화한다.
    // 안드로이드의 뒤로 가기 버튼도 Esc 키로 들어온다고 보고 Esc 만 연결했다(기기에서 확인 필요).
    private static readonly InputAction BACK_ACTION = InputSystem.actions.FindAction("System/Back", true);

    /// <summary>이번 프레임에 뒤로 가기를 눌렀는지. 실행 중인 커맨드가 막고 있으면 false.</summary>
    public static bool WasPressedThisFrame => BACK_ACTION.WasPressedThisFrame() && !CommandSystem.IsBackInputBlocked;
}
