using UnityEngine;

/// <summary>
/// 이펙트용 그림을 코드로 그립니다. (흰색 그림에 알파로 모양만)
///  Spark: 가운데가 뾰족한 마름모 빛 조각 / Flare: 가로로 길고 얇은 렌즈 섬광
/// 부를 때마다 새로 만들므로, 쓰는 쪽에서 한 번 만들어 재사용합니다.
/// </summary>
public static class FxTextures
{
    public static Texture2D Spark(int size) => Draw("FxSpark", size, (u, v, r, px) =>
    {
        float diamond = Mathf.Clamp01(1f - (Mathf.Abs(u) + Mathf.Abs(v)));
        return Mathf.Pow(diamond, 3f) + Mathf.Exp(-r * r * 60f) * 0.8f;
    });

    public static Texture2D Flare(int size) => Draw("FxFlare", size, (u, v, r, px) =>
    {
        float along = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2.2f);
        float line = Mathf.Exp(-(v * 6f) * (v * 6f) * 2f);
        float halo = Mathf.Exp(-(v * 2.5f) * (v * 2.5f)) * 0.25f;
        float core = Mathf.Exp(-(u * u + v * v) * 40f) * 0.6f;
        return (line + halo) * along + core;
    });

    private delegate float Shape(float u, float v, float r, float px);

    private static Texture2D Draw(string name, int size, Shape shape)
    {
        var pixels = new Color32[size * size];
        float px = 2f / size;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(shape(u, v, r, px)) * (1f - Mathf.Clamp01((r - 0.97f) / 0.03f));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        return Make(name, size, pixels, TextureWrapMode.Clamp);
    }

    private static Texture2D Make(string name, int size, Color32[] pixels, TextureWrapMode wrap)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = wrap };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }
}
