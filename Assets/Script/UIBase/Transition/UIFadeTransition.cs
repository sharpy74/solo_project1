using UnityEngine;

/// <summary>CanvasGroup 알파 페이드. 대상은 창 루트 또는 내부 패널의 CanvasGroup.</summary>
public class UIFadeTransition : UIProgressTransition
{
    // 필수 참조
    [SerializeField] private CanvasGroup target;

    private void Awake()
    {
        Debug.Assert(target != null, $"{name} : {nameof(UIFadeTransition)} 대상 CanvasGroup 미지정");
    }

    protected override void Apply(float evaluated)
    {
        target.alpha = evaluated;
    }

    private void Reset()
    {
        target = GetComponent<CanvasGroup>();
    }
}
