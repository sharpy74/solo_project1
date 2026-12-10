using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Identifiers;

public class WaitForSecondsHandle
{
    private MonoBehaviour monoBehaviour;
    private Coroutine coroutine;
    private readonly WaitForSecondsRealtime waitForSecondsRealtime;

    private readonly Action<WaitForSecondsHandle> releaseHandleAction;

    public WaitForSecondsHandle(Action<WaitForSecondsHandle> releaseHandleAction)
    {
        monoBehaviour = null;
        coroutine = null;
        waitForSecondsRealtime = new WaitForSecondsRealtime(0.0f);
        this.releaseHandleAction = releaseHandleAction;
    }

    public void StartOperation(MonoBehaviour behavior, float seconds, Action<CommandExecution> callback, CommandExecution execution)
    {
        Debug.Assert(coroutine == null);

        waitForSecondsRealtime.waitTime = seconds;
        waitForSecondsRealtime.Reset();

        monoBehaviour = behavior;
        coroutine = behavior.StartCoroutine(DelayedInvoke(callback, execution, execution.Generation));
    }

    private IEnumerator DelayedInvoke(Action<CommandExecution> callback, CommandExecution execution, int generation)
    {
        yield return waitForSecondsRealtime;

        if (execution.IsValid(generation))
        {
            callback(execution);
        }

        ReleaseHandle();
    }

    public void StopOperation()
    {
        Debug.Assert(monoBehaviour != null);

        monoBehaviour.StopCoroutine(coroutine);
        ReleaseHandle();
    }

    private void ReleaseHandle()
    {
        Debug.Assert(coroutine != null);

        monoBehaviour = null;
        coroutine = null;

        releaseHandleAction.Invoke(this);
    }
}

public class DelayedPauseHandle
{
    public enum OperationStatus
    {
        None,
        Invoked,
        Stopped,
    }

    private MonoBehaviour monoBehaviour;

    public int Identifier { get; private set; }
    public OperationStatus Status { get; private set; }

    private Coroutine coroutine;
    private readonly WaitForSecondsRealtime waitForSecondsRealtime;

    private readonly Action<DelayedPauseHandle> releaseHandleAction;

    public DelayedPauseHandle(Action<DelayedPauseHandle> releaseHandleAction)
    {
        monoBehaviour = null;
        coroutine = null;
        waitForSecondsRealtime = new WaitForSecondsRealtime(0.0f);
        this.releaseHandleAction = releaseHandleAction;
    }

    public void StartOperation(MonoBehaviour behavior, int identifier, float seconds, Action callback)
    {
        Debug.Assert(coroutine == null);

        Identifier = identifier;

        waitForSecondsRealtime.waitTime = seconds;
        waitForSecondsRealtime.Reset();

        Status = OperationStatus.None;

        monoBehaviour = behavior;
        coroutine = monoBehaviour.StartCoroutine(DelayedInvoke(callback));
    }

    private IEnumerator DelayedInvoke(Action callback)
    {
        yield return waitForSecondsRealtime;

        Status = OperationStatus.Invoked;
        callback.Invoke();
    }

    public void StopOperation()
    {
        Debug.Assert(monoBehaviour != null);
        if (Status == OperationStatus.None)
        {
            Status = OperationStatus.Stopped;
        }

        Debug.Assert(coroutine != null);
        monoBehaviour.StopCoroutine(coroutine);

        monoBehaviour = null;
        coroutine = null;

        releaseHandleAction.Invoke(this);
    }
}
