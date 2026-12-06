using System;
using UnityEngine;
#if ENABLE_UNITASK
using System.Threading;
using Cysharp.Threading.Tasks;
#endif

/// <summary>
/// 지정 시간(실시간 기준) 대기 후 진행한다.
/// 클래스명이 전역 네임스페이스에서 UnityEngine.WaitForSeconds 를 가리므로,
/// Assembly-CSharp 에서 유니티 쪽을 쓸 때는 전체 이름을 쓴다(설계 문서 5.3).
/// </summary>
[Serializable]
public class WaitForSeconds : CommandContext
{
    private sealed class State : CommandContextState
    {
#if ENABLE_UNITASK
        public CancellationTokenSource cancelToken;

        public override void Reset()
        {
            if (cancelToken != null)
            {
                cancelToken.Cancel();
                cancelToken.Dispose();
                cancelToken = null;
            }
        }
#else
        public WaitForSecondsHandle waitForSecondsHandle;

        public override void Reset()
        {
            waitForSecondsHandle = null;
        }
#endif
    }

    /// <summary>클로저 할당을 피하기 위한 정적 캐시 콜백.</summary>
    private static readonly Action<CommandExecution> ON_WAIT_END = OnWaitEnd;

    [SerializeField, Min(0.0f)] private float second;

    public override CommandContextType CommandContextType => CommandContextType.WaitForSeconds;
    public override int OutputPortCount => 1;

    public override CommandContextState CreateState()
    {
        return new State();
    }

    public override void OnEnter(CommandExecution execution)
    {
        State state = execution.GetState<State>();
#if ENABLE_UNITASK
        state.cancelToken = new CancellationTokenSource();
        CommandSystem.WaitForSeconds(second, ON_WAIT_END, execution, state.cancelToken).Forget();
#else
        state.waitForSecondsHandle = CommandSystem.WaitForSeconds(second, ON_WAIT_END, execution);
#endif
    }

    public override void OnStop(CommandExecution execution)
    {
#if !ENABLE_UNITASK
        // UniTask 경로는 State.Reset 에서 취소한다.
        execution.GetState<State>().waitForSecondsHandle.StopOperation();
#endif
    }

    private static void OnWaitEnd(CommandExecution execution)
    {
        execution.Complete(0);
    }
}
