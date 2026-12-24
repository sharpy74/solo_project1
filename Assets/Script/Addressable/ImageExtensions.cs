using UnityEngine;
using UnityEngine.UI;

public static class ImageExtensions
{
    public static void SetSprite(this Image image, string spriteName)
    {
        Debug.Assert(!string.IsNullOrEmpty(spriteName), "spriteName is Null or Empty");

        Sprite sprite = AddressableBundleLoader.Instance.TryGetLoadedAsset<Sprite>(spriteName);

        Debug.Assert(sprite != null, $"Sprite Can't Find Check SpriteName Name : {spriteName}");
        image.sprite = sprite;
    }

    /// <summary>이미 로드된 텍스처를 넣는다. Sprite 로 로드한 에셋은 찾지 못하므로 Texture 로 로드해 두어야 한다.</summary>
    public static void SetTexture(this RawImage image, string textureName)
    {
        Debug.Assert(!string.IsNullOrEmpty(textureName), "textureName is Null or Empty");

        Texture texture = AddressableBundleLoader.Instance.TryGetLoadedAsset<Texture>(textureName);

        Debug.Assert(texture != null, $"Texture Can't Find Check TextureName Name : {textureName}");
        image.texture = texture;
    }
}
