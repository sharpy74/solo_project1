using UnityEngine;

/// <summary>
/// 기존 SafeArea 를 창의 열기/닫기에 맞춰 SafeAreaController 에 등록/해제한다. (SafeArea 클래스 자체는 그대로 재사용)
/// SafeArea 는 모든 플랫폼에서 필수 참조이며, 누락 시 생성자에서 Assert 로 검출한다.
/// Register/Unregister 는 반드시 번갈아 호출해야 하며, 중복 호출은 잘못된 사용으로 보고 Assert 로 검출한다.
/// </summary>
public class UIWindowSafeAreaBinder
{
    private readonly SafeArea safeArea;
    private bool isRegistered;

    public UIWindowSafeAreaBinder(SafeArea safeArea)
    {
        Debug.Assert(safeArea != null, "SafeArea 가 반드시 지정되어야 함");

        this.safeArea = safeArea;
    }

    public void Register()
    {
        Debug.Assert(isRegistered == false, "SafeArea 중복 등록");
        isRegistered = true;

        safeArea.OnVisible();
    }

    public void Unregister()
    {
        Debug.Assert(isRegistered, "등록되지 않은 SafeArea 해제");
        isRegistered = false;

        // 창은 SceneInstance 가 살아 있는 동안 닫혀야 한다. (씬 전환 시에는 SceneInstance.Release 전에 창을 정리할 것)
        Debug.Assert(GameManager.Instance.SceneInstance() != null, "SceneInstance 해제 이후 SafeArea 해제 시도");

        safeArea.OnInvisible();
    }
}
