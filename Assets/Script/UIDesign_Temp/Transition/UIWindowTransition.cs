using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 창 열기/닫기 연출의 추상 베이스. 창(UIWindowBase)은 이 타입 하나만 참조한다.
/// 취소 시 OperationCanceledException 을 던지며, 호출 측이 SuppressCancellationThrow 로 처리한다.
/// </summary>
public abstract class UIWindowTransition : MonoBehaviour
{
    public abstract UniTask PlayOpen(CancellationToken token);
    public abstract UniTask PlayClose(CancellationToken token);

    public abstract void SetOpenedImmediate();
    public abstract void SetClosedImmediate();
}
