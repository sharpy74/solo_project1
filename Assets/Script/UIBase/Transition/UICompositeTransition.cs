using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 여러 연출(예: 페이드 + 스케일)을 동시에 재생한다.
/// 창은 하나의 UIWindowTransition 만 참조하므로 조합이 필요하면 이 컴포넌트를 지정한다.
/// </summary>
public class UICompositeTransition : UIWindowTransition
{
    // 필수 참조. 원소 모두 지정되어 있어야 한다.
    [SerializeField] private UIWindowTransition[] transitions;

    // WhenAll 은 호출 시점에 배열을 읽어 들이므로 버퍼를 재사용해도 안전하다. Awake 에서 미리 할당한다.
    private UniTask[] taskBuffer;

    private void Awake()
    {
        Debug.Assert(transitions != null && transitions.Length > 0, $"{name} : {nameof(UICompositeTransition)} 연출 목록이 비어 있음");

        int transitionCount = transitions.Length;
        for (int i = 0; i < transitionCount; i++)
        {
            Debug.Assert(transitions[i] != null, $"{name} : {nameof(UICompositeTransition)} {i}번 연출 미지정");
            Debug.Assert(transitions[i] != this, $"{name} : {nameof(UICompositeTransition)} 자기 자신을 포함할 수 없음");
        }

        taskBuffer = new UniTask[transitionCount];
    }

    public override UniTask PlayOpen(CancellationToken token)
    {
        int transitionCount = transitions.Length;
        for (int i = 0; i < transitionCount; i++)
        {
            taskBuffer[i] = transitions[i].PlayOpen(token);
        }
        return UniTask.WhenAll(taskBuffer);
    }

    public override UniTask PlayClose(CancellationToken token)
    {
        int transitionCount = transitions.Length;
        for (int i = 0; i < transitionCount; i++)
        {
            taskBuffer[i] = transitions[i].PlayClose(token);
        }
        return UniTask.WhenAll(taskBuffer);
    }

    public override void SetOpenedImmediate()
    {
        int transitionCount = transitions.Length;
        for (int i = 0; i < transitionCount; i++)
        {
            transitions[i].SetOpenedImmediate();
        }
    }

    public override void SetClosedImmediate()
    {
        int transitionCount = transitions.Length;
        for (int i = 0; i < transitionCount; i++)
        {
            transitions[i].SetClosedImmediate();
        }
    }
}
