/// <summary>
/// 창을 소유/관리하는 쪽(창 중첩·스택을 담당할 별도 클래스)이 구현하는 인터페이스.
/// 창 내부(닫기 버튼 등)에서 닫기를 원할 때 스스로 닫지 않고 소유자에게 요청한다.
/// 소유자는 자신의 관리 목록을 정리한 뒤 UIWindowBase.CloseAsync 를 호출한다.
/// 소유자가 없는 창(단독 사용)은 RequestClose 시 스스로 닫는다.
/// </summary>
public interface IUIWindowOwner
{
    void RequestClose(UIWindowBase window);
}
