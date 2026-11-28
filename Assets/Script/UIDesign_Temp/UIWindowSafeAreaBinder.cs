using UnityEngine;

/// <summary>
/// 기존 SafeArea 를 창의 보이기 상태에 맞춰 SafeAreaController 에 등록/해제한다.
/// 기존 UIBase 는 VisibleUI/InvisibleUI 가 반복 호출되면 같은 SafeArea 가 중복 등록되고,
/// SafeArea 가 지정되지 않은 창에서는 NullReferenceException 이 발생했다.
/// 등록 상태를 여기서 추적해 두 문제를 막는다. (SafeArea 클래스 자체는 그대로 재사용)
/// </summary>
public class UIWindowSafeAreaBinder
{
    // 선택 참조. SafeArea 를 적용하지 않는 창은 null(의도된 상태)이며, 이 경우 등록/해제를 건너뛴다.
    private readonly SafeArea safeArea;
    private bool isRegistered;

    public UIWindowSafeAreaBinder(SafeArea safeArea)
    {
        this.safeArea = safeArea;
    }

    public void Register()
    {
        if (safeArea == null || isRegistered)
        {
            return;
        }

        safeArea.OnVisible();
        isRegistered = true;
    }

    public void Unregister()
    {
        if (safeArea == null || isRegistered == false)
        {
            return;
        }

        isRegistered = false;

        // 창은 SceneInstance 가 살아 있는 동안 닫혀야 한다. (씬 전환 시에는 SceneInstance.Release 전에 창을 정리할 것)
        Debug.Assert(GameManager.Instance.SceneInstance() != null, "SceneInstance 해제 이후 SafeArea 해제 시도");

        safeArea.OnInvisible();
    }
}
