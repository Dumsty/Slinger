using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A white rounded-rectangle sprite made in code, for giving UI boxes rounded
/// corners without an image file. Use RoundedUISprite.Apply(image, radius).
/// The sprite is 9-sliced, so the corners stay round at any box size.
/// </summary>
public static class RoundedUISprite
{
    const int Size = 64;
    const int Radius = 24;   // corner radius in the sprite, in pixels
    static Sprite sprite;

    public static Sprite Get()
    {
        if (sprite != null) return sprite;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[Size * Size];
        float half = Size * 0.5f, inner = half - Radius;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            // Distance outside the rounded rectangle (negative = inside).
            float qx = Mathf.Abs(x + 0.5f - half) - inner;
            float qy = Mathf.Abs(y + 0.5f - half) - inner;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            float d = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - Radius;
            byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
            px[y * Size + x] = new Color32(255, 255, 255, a);
        }
        tex.SetPixels32(px);
        tex.Apply();
        sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(Radius, Radius, Radius, Radius));
        sprite.name = "RoundedUISprite";
        return sprite;
    }

    /// Rounds the image's corners. cornerRadius is in canvas units.
    public static void Apply(Image image, float cornerRadius)
    {
        if (image == null) return;
        image.sprite = Get();
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        image.pixelsPerUnitMultiplier = Mathf.Max(0.01f, Radius / Mathf.Max(1f, cornerRadius));
    }
}
