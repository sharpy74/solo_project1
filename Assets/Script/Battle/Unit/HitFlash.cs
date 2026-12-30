using UnityEngine;

/// <summary>맞은 순간 모델을 잠깐 밝게 바꾼다.</summary>
public class HitFlash
{
    private const float Duration = 0.1f;

    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    private static readonly Color FlashColor = Color.white;

    private readonly Renderer[] renderers;
    private readonly MaterialPropertyBlock propertyBlock;

    private float remainTime;

    public HitFlash(Renderer[] renderers)
    {
        this.renderers = renderers;

        propertyBlock = new MaterialPropertyBlock();
        propertyBlock.SetColor(BaseColorID, FlashColor);
    }

    public void Play()
    {
        remainTime = Duration;
        SetPropertyBlock(propertyBlock);
    }

    public void OnUpdate(float deltaTime)
    {
        if (remainTime <= 0.0f)
        {
            return;
        }

        remainTime -= deltaTime;
        if (remainTime <= 0.0f)
        {
            SetPropertyBlock(null);
        }
    }

    /// <param name="block">null 이면 원래 색으로 돌아간다.</param>
    private void SetPropertyBlock(MaterialPropertyBlock block)
    {
        int count = renderers.Length;
        for (int i = 0; i < count; i++)
        {
            renderers[i].SetPropertyBlock(block);
        }
    }
}
