using System;
using UnityEngine;

/// <summary>
/// 그래프 노드 하나가 실행하는 명령.
/// 데이터만 보유하며, 실행 상태는 <see cref="CommandExecution"/> 와 <see cref="CommandContextState"/> 가 가진다.
/// 같은 인스턴스를 여러 흐름·여러 runner 가 동시에 공유하므로 필드에 실행 중 값을 쓰면 안 된다.
/// </summary>
[Serializable]
public abstract class CommandContext
{
    [SerializeField, Tooltip("이 노드가 실행되는 동안 안드로이드 뒤로가기 버튼과 Esc 로 하는 동작을 막는다.")]
    private bool blockBackInput;

    public abstract CommandContextType CommandContextType { get; }

    /// <summary>
    /// 이 노드가 실행되는 동안 뒤로가기 입력(안드로이드 뒤로가기 버튼, Esc)을 막을지.
    /// 입력을 처리하는 쪽은 <see cref="CommandSystem.IsBackInputBlocked"/> 로 확인한다.
    /// </summary>
    public bool BlockBackInput => blockBackInput;

    /// <summary>흐름 출력 포트 개수. 에디터 포트 생성과 export 시 인접 배열 크기 계산에 쓴다.</summary>
    public abstract int OutputPortCount { get; }

    /// <summary>흐름 입력 포트가 있는지. 에디터 포트 표시와 연결 가능 여부 판정에 쓴다.</summary>
    public virtual bool HasInputPort => true;

    /// <summary>에디터에 표시할 출력 포트 이름.</summary>
    public virtual string GetOutputPortName(int port)
    {
        return OutputPortCount == 1 ? "Next" : port.ToString();
    }

    /// <summary>
    /// 노드별 임시 상태 객체를 만든다. 상태가 필요 없는 명령은 null 을 반환한다.
    /// runner 가 명령 타입별로 풀링하므로 풀이 비었을 때만 호출된다.
    /// </summary>
    public virtual CommandContextState CreateState()
    {
        return null;
    }

    /// <summary>흐름이 이 노드에 진입했을 때 호출된다. 완료 시 <see cref="CommandExecution.Complete"/> 를 호출한다.</summary>
    public abstract void OnEnter(CommandExecution execution);

    /// <summary>Complete 로 정상 종료되어 다음 노드로 넘어가기 직전에 호출된다.</summary>
    public virtual void OnExit(CommandExecution execution)
    {
    }

    /// <summary>runner 정지, Join Any 에 의한 형제 흐름 정지 등으로 중단될 때 호출된다.</summary>
    public virtual void OnStop(CommandExecution execution)
    {
    }
}
