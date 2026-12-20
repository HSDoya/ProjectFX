using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 월드 전체를 덮는 바다 배경판. 쿼드 <b>한 장</b>이다.
///
/// 왜 타일이 아니라 쿼드인가:
/// 5x5 격자를 물 타일로 다 채우면 100만 칸이고, 콜라이더가 붙은 타일맵이면 칸마다
/// shape이 생긴다. 그런데 바다는 <b>보여주기만</b> 하면 되고, 부딪힐 일은 해안선
/// 근처에서만 생긴다. 그래서 역할을 쪼갰다.
///
///   보이는 바다   = 이 쿼드 1장 (정점 4개, 드로우콜 1개, 매 프레임 하는 일 없음)
///   부딪히는 바다 = MapGenerator가 해안선 둘레에만 까는 물 타일 띠
///
/// 반복 횟수를 머티리얼이 아니라 <b>메시 UV에 구워 넣는다.</b> URP 2D 스프라이트
/// 셰이더는 머티리얼의 텍스처 변환(mainTextureScale/Offset)을 무시할 수 있어서,
/// UV에 직접 넣으면 셰이더가 무엇이든 상관없어진다.
///
/// 정렬은 <see cref="Tilemap"/>의 셀 좌표로 맞춘다. UV 1칸 = 타일 1칸이라
/// 파도 무늬가 실제 물 타일과 정확히 맞물린다 — 띠가 끝나는 자리에 이음매가 없다.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SeaBackdrop : MonoBehaviour
{
    // 런타임에 만든 것들이라 직접 지워야 한다. 씬이 바뀔 때 자동으로 회수되지 않는다.
    private Texture2D texture;
    private Material material;
    private Mesh mesh;

    /// <summary>
    /// 배경판을 (다시) 만든다. 만들지 못했으면 false — 그때 호출한 쪽은
    /// 바다 타일맵 렌더러를 끄면 안 된다. 바다가 통째로 사라진다.
    /// </summary>
    /// <param name="reference">셀 좌표·머티리얼·정렬을 가져올 바다 타일맵</param>
    /// <param name="waterSprite">반복시킬 물 타일 그림</param>
    /// <param name="halfCells">원점에서 상하좌우 몇 칸까지 덮을지</param>
    /// <param name="fallbackColor">그림을 못 떼어냈을 때 쓸 단색</param>
    public bool Apply(Tilemap reference, Sprite waterSprite, int halfCells, Color fallbackColor)
    {
        if (reference == null || halfCells <= 0) return false;

        // 메시에 월드 좌표를 그대로 굽기 때문에 트랜스폼은 반드시 기본값이어야 한다.
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        var refRenderer = reference.GetComponent<TilemapRenderer>();

        if (!BuildTexture(waterSprite, fallbackColor)) return false;
        BuildMaterial(refRenderer);
        BuildMesh(reference, halfCells);
        ApplyRenderer(refRenderer);

        return true;
    }

    // ───────────────────────── 텍스처 ─────────────────────────

    private bool BuildTexture(Sprite waterSprite, Color fallbackColor)
    {
        Texture2D made = MakeRepeatTexture(waterSprite, fallbackColor);
        if (made == null) return false;

        if (texture != null) Destroy(texture);
        texture = made;
        return true;
    }

    private static Texture2D MakeRepeatTexture(Sprite sprite, Color fallback)
    {
        Texture2D tex = null;

        if (sprite != null && sprite.texture != null)
        {
            // 스프라이트 시트에서 이 타일 영역만 떼어낸다. 시트를 통째로 Repeat로 쓰면
            // 옆 칸 그림까지 같이 반복된다.
            Rect r = sprite.textureRect;
            int w = Mathf.Max(1, Mathf.RoundToInt(r.width));
            int h = Mathf.Max(1, Mathf.RoundToInt(r.height));

            Color[] pixels = null;
            try
            {
                pixels = sprite.texture.GetPixels(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), w, h);
            }
            catch (UnityException)
            {
                // 텍스처의 Read/Write가 꺼져 있다. 단색으로 물러난다.
                pixels = null;
            }

            if (pixels != null)
            {
                tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.SetPixels(pixels);
            }
        }

        if (tex == null)
        {
            tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, fallback);
        }

        tex.name = "SeaBackdrop";
        tex.wrapMode = TextureWrapMode.Repeat;   // 이게 반복의 전부다
        tex.filterMode = FilterMode.Point;       // 도트 그림이라 보간하면 칸 경계가 번진다
        tex.Apply();

        return tex;
    }

    // ───────────────────────── 머티리얼 ─────────────────────────

    private void BuildMaterial(TilemapRenderer refRenderer)
    {
        if (material == null)
        {
            // 바다 타일맵의 머티리얼을 복제한다. 같은 셰이더를 써야 URP에서 색과 밝기가
            // 타일과 어긋나지 않는다. Shader.Find로 이름을 찍으면 파이프라인마다 달라진다.
            Material template = refRenderer != null ? refRenderer.sharedMaterial : null;

            material = template != null
                ? new Material(template)
                : new Material(Shader.Find("Sprites/Default"));

            material.name = "SeaBackdrop";
        }

        material.mainTexture = texture;
    }

    // ───────────────────────── 메시 ─────────────────────────

    private void BuildMesh(Tilemap reference, int halfCells)
    {
        var cellMin = new Vector3Int(-halfCells, -halfCells, 0);
        var cellMax = new Vector3Int(halfCells, halfCells, 0);

        // 셀 좌표를 거쳐 가는 이유: 그리드가 원점에 있지 않거나 셀 크기가 1이 아니어도
        // 무늬가 타일과 맞물린다. 직접 곱해서 구하면 그때 조용히 어긋난다.
        Vector3 wMin = reference.CellToWorld(cellMin);
        Vector3 wMax = reference.CellToWorld(cellMax);
        wMin.z = 0f;
        wMax.z = 0f;

        if (mesh == null)
        {
            mesh = new Mesh { name = "SeaBackdrop" };
            mesh.MarkDynamic();
        }

        mesh.Clear();
        mesh.vertices = new[]
        {
            new Vector3(wMin.x, wMin.y, 0f),
            new Vector3(wMax.x, wMin.y, 0f),
            new Vector3(wMin.x, wMax.y, 0f),
            new Vector3(wMax.x, wMax.y, 0f),
        };

        // UV 1 = 타일 1칸. 셀 번호를 그대로 UV로 쓰면 정렬이 공짜로 맞는다.
        mesh.uv = new[]
        {
            new Vector2(cellMin.x, cellMin.y),
            new Vector2(cellMax.x, cellMin.y),
            new Vector2(cellMin.x, cellMax.y),
            new Vector2(cellMax.x, cellMax.y),
        };

        // 스프라이트 셰이더가 정점 색을 곱하는 경우가 있어서 흰색을 깔아둔다.
        mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateBounds();

        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void ApplyRenderer(TilemapRenderer refRenderer)
    {
        var mr = GetComponent<MeshRenderer>();
        mr.sharedMaterial = material;

        if (refRenderer != null)
        {
            // 바다 타일맵 바로 아래. 땅보다 아래여야 섬이 배경판에 덮이지 않는다.
            mr.sortingLayerID = refRenderer.sortingLayerID;
            mr.sortingOrder = refRenderer.sortingOrder - 1;
        }
        else
        {
            mr.sortingOrder = 0;
        }

        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private void OnDestroy()
    {
        if (texture != null) Destroy(texture);
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
