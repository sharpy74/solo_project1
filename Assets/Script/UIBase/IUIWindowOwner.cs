/// <summary>
/// 창을 소유/관리하는 쪽(창 중첩·스택을 담당할 별도 클래스)이 구현하는 인터페이스.
/// 창 내부(닫기 버튼 등)에서 닫기를 원할 때 스스로 닫지 않고 소유자에게 요청한다.
/// 소유자는 UIWindowBase.CloseAsync 를 호출하고, 관리 목록은 창의 Closed 이벤트를 받은 뒤 정리한다. (닫기 연출이 끝날 때까지 창은 화면에 남아 있다)
/// 소유자가 없는 창(단독 사용)은 RequestClose 시 스스로 닫는다.
/// </summary>
public interface IUIWindowOwner
{
    void RequestClose(UIWindowBase window);
}
