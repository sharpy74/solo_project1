using UnityEngine;

/// 얼굴 아틀라스(2x2)의 UV 오프셋을 바꿔 표정을 전환한다.
public sealed class RaonExpression : MonoBehaviour
{
    public enum Face { Neutral, Blink, Smile, Focus }

    static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");

    [SerializeField] Renderer _face; // RAON_Face
    [SerializeField] Face _current;

    MaterialPropertyBlock _mpb;

    void Awake() => Set(_current);

    public void Set(Face face)
    {
        Debug.Assert(_face != null, "RAON_Face 렌더러가 비어 있음", this);

        _current = face;
        _mpb ??= new MaterialPropertyBlock();

        int i = (int)face;
        float x = (i % 2) * 0.5f;
        float y = (i / 2) * -0.5f;

        _face.GetPropertyBlock(_mpb);
        _mpb.SetVector(BaseMapST, new Vector4(1f, 1f, x, y));
        _face.SetPropertyBlock(_mpb);
    }
}
