using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 목표 방향을 가리키는 화면 화살표. <see cref="NavigationTarget"/>이 정한 곳만 본다.
///
/// 스스로 만들어진다(<see cref="Ensure"/>). 씬에 미리 넣어두지 않는 이유는
/// 이 게임의 HUD가 에디터 메뉴로 다시 생성되는 물건이라, 씬에 넣어두면
/// 다음에 HUD를 다시 만들 때 조용히 사라지기 때문이다.
///
/// 목표가 화면 안에 들어오면 숨는다. 눈에 보이는 것을 가리키는 화살표는
/// 화면만 가린다.
/// </summary>
public class NavigationArrow : MonoBehaviour
{
    [Tooltip("화면 가장자리에서 화살표까지 띄울 여백(픽셀).")]
    public float screenMargin = 90f;

    [Tooltip("목표가 이 거리 안이면 도착한 것으로 보고 안내를 끝낸다(월드 유닛).")]
    public float arriveDistance = 6f;

    private static NavigationArrow instance;

    private RectTransform arrowRect;
    private RectTransform rootRect;
    private Image arrowImage;
    private TextMeshProUGUI label;
    private Transform player;
    private Camera cam;

    /// <summary>없으면 만든다. 목표가 처음 정해질 때 불린다.</summary>
    public static void Ensure()
    {
        if (instance != null) return;

        instance = FindFirstObjectByType<NavigationArrow>();
        if (instance != null) return;

        var go = new GameObject("NavigationArrow");
        instance = go.AddComponent<NavigationArrow>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(this); return; }
        instance = this;
        Build();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ───────────────────────── 만들기 ─────────────────────────

    private void Build()
    {
        // 이미 있는 캔버스에 얹는다. 없을 때만 만든다(FishGame과 같은 방침).
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            var cg = new GameObject("NavigationCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = cg.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = cg.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
        }

        rootRect = NewRect("NavArrow", (RectTransform)canvas.transform);
        rootRect.sizeDelta = new Vector2(64f, 64f);

        var arrowGo = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        arrowRect = (RectTransform)arrowGo.transform;
        arrowRect.SetParent(rootRect, false);
        arrowRect.sizeDelta = new Vector2(48f, 48f);

        arrowImage = arrowGo.GetComponent<Image>();
        arrowImage.sprite = ArrowSprite();
        arrowImage.raycastTarget = false;   // HUD는 클릭을 먹으면 안 된다

        var labelGo = new GameObject("Label", typeof(RectTransform));
        var labelRect = (RectTransform)labelGo.transform;
        labelRect.SetParent(rootRect, false);
        labelRect.sizeDelta = new Vector2(220f, 40f);
        labelRect.anchoredPosition = new Vector2(0f, -40f);

        label = labelGo.AddComponent<TextMeshProUGUI>();
        label.fontSize = 20f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;

        rootRect.gameObject.SetActive(false);
    }

    private static RectTransform NewRect(string name, RectTransform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);

        // 화면 중앙 기준으로 좌표를 계산하므로 앵커도 중앙이어야 한다.
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        return rt;
    }

    /// <summary>삼각형 화살표를 코드로 만든다. 오른쪽(+X)을 향한다.</summary>
    private static Sprite arrowSprite;
    private static Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var clear = new Color(0f, 0f, 0f, 0f);
        var body = new Color(1f, 0.85f, 0.25f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // x가 커질수록 좁아지는 삼각형. 가운데에서 떨어진 만큼 남은 폭과 비교한다.
                float half = (size - 1 - x) * 0.5f;
                bool inside = Mathf.Abs(y - (size - 1) * 0.5f) <= half && x >= 2;
                tex.SetPixel(x, y, inside ? body : clear);
            }
        }

        tex.Apply();
        arrowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return arrowSprite;
    }

    // ───────────────────────── 갱신 ─────────────────────────

    private void LateUpdate()
    {
        if (rootRect == null) return;

        if (!NavigationTarget.HasTarget)
        {
            if (rootRect.gameObject.activeSelf) rootRect.gameObject.SetActive(false);
            return;
        }

        if (!EnsureRefs())
        {
            rootRect.gameObject.SetActive(false);
            return;
        }

        Vector2 from = player.position;
        Vector2 to = NavigationTarget.Position;
        float distance = Vector2.Distance(from, to);

        // 도착하면 스스로 끝낸다. 목표에 선 채로 화살표가 빙빙 도는 것을 막는다.
        if (distance <= arriveDistance)
        {
            NavigationTarget.Clear();
            rootRect.gameObject.SetActive(false);
            return;
        }

        Vector3 viewport = cam.WorldToViewportPoint(to);
        bool onScreen = viewport.z > 0f
                     && viewport.x > 0f && viewport.x < 1f
                     && viewport.y > 0f && viewport.y < 1f;

        if (onScreen)
        {
            // 보이는 것을 가리켜봐야 화면만 가린다.
            if (rootRect.gameObject.activeSelf) rootRect.gameObject.SetActive(false);
            return;
        }

        if (!rootRect.gameObject.activeSelf) rootRect.gameObject.SetActive(true);

        PlaceOnScreenEdge(to - from);

        if (label != null)
        {
            string name = NavigationTarget.Label;
            label.text = string.IsNullOrEmpty(name)
                ? $"{distance:0} m"
                : $"{name}\n{distance:0} m";
        }
    }

    /// <summary>
    /// 화면 중앙에서 목표 방향으로 뻗어, 안전 영역 테두리에 닿는 지점에 둔다.
    ///
    /// 원이 아니라 사각 테두리에 맞추는 이유: 원으로 두면 화면이 가로로 길 때
    /// 좌우 화살표가 화면 한가운데까지 들어와 시야를 가린다.
    /// </summary>
    private void PlaceOnScreenEdge(Vector2 worldDirection)
    {
        Vector2 dir = worldDirection.normalized;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.up;

        var canvasRect = rootRect.parent as RectTransform;
        if (canvasRect == null) return;

        float halfW = Mathf.Max(1f, canvasRect.rect.width * 0.5f - screenMargin);
        float halfH = Mathf.Max(1f, canvasRect.rect.height * 0.5f - screenMargin);

        // 방향을 유지한 채 사각 테두리까지 늘릴 배율. 더 먼저 닿는 축이 기준이 된다.
        float scaleX = Mathf.Abs(dir.x) > 0.0001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
        float scaleY = Mathf.Abs(dir.y) > 0.0001f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
        float scale = Mathf.Min(scaleX, scaleY);

        rootRect.anchoredPosition = dir * scale;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        arrowRect.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private bool EnsureRefs()
    {
        if (cam == null) cam = Camera.main;

        if (player == null)
        {
            var move = FindFirstObjectByType<PlayerMove>();
            if (move != null) player = move.transform;
        }

        return cam != null && player != null;
    }
}
