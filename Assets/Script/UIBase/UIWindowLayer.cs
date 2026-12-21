/// <summary>
/// 창이 그려지는 층. 값은 그 층의 시작 정렬 순서다.
/// 프리팹에 숫자로 저장되므로 기존 값은 바꾸지 않는다. 새 층은 사이 값으로 추가한다. (예: Tutorial = 1500)
/// </summary>
public enum UIWindowLayer
{
    HUD = 0,
    Popup = 1000,
    System = 2000,
    Loading = 3000,
}
