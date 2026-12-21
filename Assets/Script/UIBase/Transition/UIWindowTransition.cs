using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 창 열기/닫기 연출의 추상 베이스. 창(UIWindowBase)은 이 타입 하나만 참조한다.
/// PlayOpen/PlayClose 는 첫 await 이전에 현재 연출 상태를 즉시 반영해야 한다. (창이 보이기 시작하는 프레임의 번쩍임 방지)
/// 취소 시 OperationCanceledException 을 던지며, 호출 측이 SuppressCancellationThrow 로 처리한다.
/// </summary>
public abstract class UIWindowTransition : MonoBehaviour
{
    public abstract UniTask PlayOpen(CancellationToken token);
    public abstract UniTask PlayClose(CancellationToken token);

    public abstract void SetOpenedImmediate();
    public abstract void SetClosedImmediate();
}
