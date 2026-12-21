using UnityEngine;

/// <summary>
/// 팝업형 스케일 연출.
/// 루트(Canvas) 가 아닌 내부 패널 RectTransform 을 대상으로 지정한다. (루트 스케일은 CanvasScaler 영역)
/// </summary>
public class UIScaleTransition : UIProgressTransition
{
    // 필수 참조
    [SerializeField] private RectTransform target;
    [SerializeField] private Vector3 closedScale = new Vector3(0.85f, 0.85f, 1f);

    private void Awake()
    {
        Debug.Assert(target != null, $"{name} : {nameof(UIScaleTransition)} 대상 RectTransform 미지정");
    }

    protected override void Apply(float evaluated)
    {
        target.localScale = Vector3.LerpUnclamped(closedScale, Vector3.one, evaluated);
    }
}
