using UnityEngine;

/// <summary>
/// 아트가 없는 동안 쓰는 사각형 스프라이트를 코드로 만든다. 에셋 파일을 만들지 않는다.
///
/// 32픽셀 = 1유닛으로 만들고, 실제 크기는 쓰는 쪽에서 스케일로 맞춘다
/// (BuildingSite.ApplyFootprint와 같은 방침).
///
/// 아트가 들어오면 SpriteRenderer에 스프라이트를 꽂으면 된다. 쓰는 쪽은 전부
/// "스프라이트가 비어 있을 때만" 이걸 쓰므로, 꽂는 순간 자동으로 밀려난다.
/// </summary>
public static class PlaceholderSprite
{
    public const int PixelsPerUnit = 32;

    /// <summary>
    /// 단색 사각형 스프라이트. outlineOnly면 테두리만 진하고 안쪽은 반투명해진다
    /// (건설 중 / 미리보기 표현용).
    /// </summary>
    public static Sprite Make(Color color, bool outlineOnly = false,
                              int size = PixelsPerUnit, int border = 3)
    {
        size = Mathf.Max(4, size);
        border = Mathf.Clamp(border, 1, size / 2);

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool isBorder = x < border || x >= size - border || y < border || y >= size - border;

                Color c = color;
                if (outlineOnly && !isBorder) c.a = 0.25f;

                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    /// <summary>
    /// 꽉 찬 원. 사각형 플레이스홀더와 한눈에 구분되어야 하는 것에 쓴다(보트 등).
    ///
    /// 기본 크기를 사각형보다 크게 잡은 이유: 32픽셀로 원을 그리면 계단이 심하게 보인다.
    /// 픽셀당 유닛을 size와 같게 주므로, 크기를 키워도 월드에서는 여전히 1x1 유닛이다.
    /// </summary>
    public static Sprite MakeCircle(Color color, int size = 64)
    {
        size = Mathf.Max(8, size);

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);

        // 사각형과 달리 Point를 쓰지 않는다. 비스듬한 가장자리가 톱니로 보인다.
        tex.filterMode = FilterMode.Bilinear;

        float center = (size - 1) * 0.5f;
        float radius = size * 0.5f;
        var clear = new Color(color.r, color.g, color.b, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                // 가장자리 1픽셀에 걸쳐 알파를 떨어뜨려 테두리를 매끈하게 만든다.
                float alpha = Mathf.Clamp01(radius - distance);

                Color c = alpha <= 0f ? clear : color;
                c.a = color.a * alpha;

                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}
