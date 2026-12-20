using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 진행도(0 = 닫힘, 1 = 열림) 기반 트윈 연출.
/// 진행도를 직접 보관하므로 연출 도중 취소돼도 현재 진행도에서 반대 방향으로 이어서 재생된다.
/// 일시정지(GameSpeed = 0) 중에도 UI 는 움직여야 하므로 unscaled time 을 사용한다.
/// 하위 클래스는 Apply 에서 진행도를 실제 값(알파, 스케일 등)으로 반영만 하면 된다.
/// </summary>
public abstract class UIProgressTransition : UIWindowTransition
{
    [SerializeField, Min(0f)] private float openDuration = 0.2f;
    [SerializeField, Min(0f)] private float closeDuration = 0.15f;
    [SerializeField] private AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private float progress;
    public float Progress => progress;

    public override UniTask PlayOpen(CancellationToken token) => PlayTo(1f, openDuration, token);
    public override UniTask PlayClose(CancellationToken token) => PlayTo(0f, closeDuration, token);

    public override void SetOpenedImmediate() => SetProgress(1f);
    public override void SetClosedImmediate() => SetProgress(0f);

    private async UniTask PlayTo(float target, float duration, CancellationToken token)
    {
        if (duration <= 0f)
        {
            SetProgress(target);
            return;
        }

        // 첫 프레임을 기다리는 동안 창이 완전히 보이는 상태로 그려지지 않도록 현재 진행도를 즉시 반영한다.
        SetProgress(progress);

        float speed = 1f / duration;
        while (progress != target)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            SetProgress(Mathf.MoveTowards(progress, target, Time.unscaledDeltaTime * speed));
        }
    }

    private void SetProgress(float value)
    {
        progress = value;
        Apply(curve.Evaluate(value));
    }

    /// <param name="evaluated">커브가 적용된 진행도.</param>
    protected abstract void Apply(float evaluated);
}
