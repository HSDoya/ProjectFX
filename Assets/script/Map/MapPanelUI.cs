using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게임 안 지도 탭. 실제 지형을 텍스처로 그린다.
///
/// 섬 모양은 MapGenerator.IsGroundAt으로 뽑는다 — 지형을 만드는 함수와 같은 것이다.
/// 지도가 자기 식으로 계산하면 실제 섬 모양과 조용히 어긋난다.
///
/// <b>텍스처는 한 번만 만들고, 상태가 바뀐 청크의 픽셀만 다시 칠한다.</b>
/// 전부 미리 그려두고 덮는 방식보다 싸다. 보여주지도 않을 구역을 계산하지 않기 때문이다.
///   시작    홈 + 이웃 4 = 5청크
///   해금    새 내 땅 1 + 새 이웃 3 = 4청크
///   탭 열기 상태가 그대로면 0
///
/// 안개: 내 땅과 구매 가능한 섬까지만 지형이 보이고 그 너머는 바다다. 전부 덮어버리면
/// "원하는 섬을 고른다"가 성립하지 않는다 — 어디에 금광이 있는지 알 수 없으니까.
/// RevealLockedChunks를 켜면 25칸 전부 보인다.
///
/// UI 글자는 영문이다. TMP 기본 폰트(LiberationSans)에 한글 글리프가 없다.
/// </summary>
public class MapPanelUI : MonoBehaviour
{
    /// <summary>청크 한 변을 몇 픽셀로 그릴지. 올리면 선명해지고 그리는 비용도 같이 는다.</summary>
    public const int PixelsPerChunk = 100;

    [Header("지도")]
    public RawImage mapImage;
    [Tooltip("켜면 아직 인접하지 않은 섬의 지형도 보인다. 끄면 그 너머는 바다로 덮인다.")]
    public bool revealLockedChunks;

    [Header("선택한 섬")]
    public TextMeshProUGUI selectionTitleText;
    public TextMeshProUGUI selectionBodyText;
    public Button buyButton;
    public TextMeshProUGUI buyButtonLabel;

    [Tooltip("선택한 섬으로 길 안내를 켜는 버튼. 없으면 안내 기능만 빠지고 나머지는 그대로 동작한다.")]
    public Button guideButton;
    public TextMeshProUGUI guideButtonLabel;

    [Header("표식")]
    [Tooltip("지도 위 플레이어 위치 점. mapImage의 자식이어야 한다.")]
    public RectTransform playerMarker;
    [Tooltip("선택한 구역을 감싸는 테두리. mapImage의 자식이어야 한다.")]
    public RectTransform selectionBox;

    [Header("색")]
    public Color ownedLand = new Color(0.36f, 0.56f, 0.28f);
    public Color ownedWater = new Color(0.17f, 0.31f, 0.47f);
    public Color forSaleLand = new Color(0.44f, 0.46f, 0.34f);
    public Color forSaleWater = new Color(0.15f, 0.24f, 0.34f);
    public Color fogColor = new Color(0.10f, 0.13f, 0.17f);
    public Color gridColor = new Color(0f, 0f, 0f, 0.5f);

    [Header("확인 창")]
    public GameObject confirmRoot;
    public TextMeshProUGUI confirmText;
    public Button confirmYesButton;
    public Button confirmNoButton;

    [Header("알림")]
    public TextMeshProUGUI statusText;
    public float statusSeconds = 4f;

    private MapUnlockManager manager;
    private Texture2D mapTexture;
    private Color32[] pixels;
    private int radius = -1;

    // 마지막으로 그린 상태. 이것과 다른 청크만 다시 칠한다.
    private readonly Dictionary<Vector2Int, ChunkState> paintedStates
        = new Dictionary<Vector2Int, ChunkState>();

    private bool hasSelection;
    private Vector2Int selected;

    private Action pendingAction;
    private Coroutine statusRoutine;

    private void Awake()
    {
        if (buyButton != null) buyButton.onClick.AddListener(OnBuyClicked);
        if (guideButton != null) guideButton.onClick.AddListener(OnGuideClicked);
        if (confirmYesButton != null) confirmYesButton.onClick.AddListener(OnConfirmYes);
        if (confirmNoButton != null) confirmNoButton.onClick.AddListener(CloseConfirm);

        CloseConfirm();
    }

    private void OnEnable()
    {
        CloseConfirm();
        SetStatus(string.Empty);
        Refresh();
    }

    private void OnDisable()
    {
        if (statusRoutine != null)
        {
            StopCoroutine(statusRoutine);
            statusRoutine = null;
        }
    }

    private void OnDestroy()
    {
        // 코드로 만든 텍스처는 씬을 바꿔도 자동으로 없어지지 않는다.
        if (mapTexture != null) Destroy(mapTexture);
    }

    private void EnsureManager()
    {
        if (manager == null) manager = FindFirstObjectByType<MapUnlockManager>();
    }

    // ───────────────────────── 갱신 ─────────────────────────

    public void Refresh()
    {
        EnsureManager();

        if (manager == null)
        {
            SetStatus("Map manager not found in this scene.");
            return;
        }

        EnsureTexture();
        RepaintChangedChunks();
        UpdatePlayerMarker();
        UpdateSelectionPanel();
    }

    private void EnsureTexture()
    {
        int wanted = Mathf.Max(0, manager.maxGridRadius);
        int size = (wanted * 2 + 1) * PixelsPerChunk;

        if (mapTexture != null && radius == wanted) return;

        if (mapTexture != null) Destroy(mapTexture);

        radius = wanted;
        mapTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);

        // 지도는 칸이 또렷해야 읽힌다. 보간하면 섬 경계가 뭉개진다.
        mapTexture.filterMode = FilterMode.Point;
        mapTexture.wrapMode = TextureWrapMode.Clamp;

        // 바다로 한 번 채워두고, 보이게 된 구역만 나중에 덧칠한다.
        pixels = new Color32[size * size];
        Color32 fog = fogColor;
        for (int i = 0; i < pixels.Length; i++) pixels[i] = fog;

        mapTexture.SetPixels32(pixels);
        mapTexture.Apply(false);

        paintedStates.Clear();
        if (mapImage != null) mapImage.texture = mapTexture;
    }

    /// <summary>상태가 바뀐 청크만 다시 칠한다. 바뀐 게 없으면 아무 일도 하지 않는다.</summary>
    private void RepaintChangedChunks()
    {
        var mapGen = manager.mapGenerator;
        if (mapGen == null || mapTexture == null) return;

        bool dirty = false;

        for (int cy = -radius; cy <= radius; cy++)
        {
            for (int cx = -radius; cx <= radius; cx++)
            {
                var coord = new Vector2Int(cx, cy);
                ChunkState state = manager.GetState(coord);

                if (paintedStates.TryGetValue(coord, out var painted) && painted == state) continue;

                PaintChunk(mapGen, coord, state);
                paintedStates[coord] = state;
                dirty = true;
            }
        }

        if (!dirty) return;

        mapTexture.SetPixels32(pixels);
        mapTexture.Apply(false);
    }

    private void PaintChunk(MapGenerator mapGen, Vector2Int coord, ChunkState state)
    {
        int size = mapTexture.width;
        // 실수로 나눈다. 정수로 나누면 chunkSize가 100의 배수가 아닐 때 몫이 깎여
        // (150 / 100 = 1) 청크의 앞쪽 100칸만 그리게 된다 - 섬이 잘린 채로 나온다.
        float step = mapGen.chunkSize / (float)PixelsPerChunk;

        // 텍스처 왼쪽아래가 (-radius, -radius) 청크의 왼쪽아래다.
        int originX = (coord.x + radius) * PixelsPerChunk;
        int originY = (coord.y + radius) * PixelsPerChunk;

        bool visible = state == ChunkState.Unlocked
                       || state == ChunkState.Purchasable
                       || revealLockedChunks;

        Color32 land = state == ChunkState.Unlocked ? (Color32)ownedLand : (Color32)forSaleLand;
        Color32 water = state == ChunkState.Unlocked ? (Color32)ownedWater : (Color32)forSaleWater;
        Color32 fog = fogColor;
        Color32 grid = gridColor;

        for (int py = 0; py < PixelsPerChunk; py++)
        {
            int row = (originY + py) * size;

            for (int px = 0; px < PixelsPerChunk; px++)
            {
                Color32 c;

                if (!visible)
                {
                    c = fog;
                }
                else
                {
                    // 지형 생성과 같은 함수. 타일이 없는 구역도 계산된다.
                    bool ground = mapGen.IsGroundAt(coord,
                                                    Mathf.FloorToInt(px * step),
                                                    Mathf.FloorToInt(py * step));
                    c = ground ? land : water;
                }

                // 구역 경계선. 어느 섬이 어느 칸인지 보여야 눌러서 살 수 있다.
                if (px == 0 || py == 0) c = Blend(c, grid);

                pixels[row + originX + px] = c;
            }
        }
    }

    private static Color32 Blend(Color32 under, Color32 over)
    {
        float a = over.a / 255f;
        return new Color32(
            (byte)(under.r * (1f - a) + over.r * a),
            (byte)(under.g * (1f - a) + over.g * a),
            (byte)(under.b * (1f - a) + over.b * a),
            255);
    }

    // ───────────────────────── 표식 ─────────────────────────

    private void UpdatePlayerMarker()
    {
        if (playerMarker == null || mapImage == null) return;

        var player = FindFirstObjectByType<PlayerMove>();
        var mapGen = manager.mapGenerator;

        if (player == null || mapGen == null)
        {
            playerMarker.gameObject.SetActive(false);
            return;
        }

        // 월드 좌표를 지도 전체(= (2r+1) 청크 폭) 안의 0~1 비율로 바꾼다.
        float span = (radius * 2 + 1) * mapGen.chunkSize;
        float half = span * 0.5f;

        Vector3 p = player.transform.position;
        float u = (p.x + half) / span;
        float v = (p.y + half) / span;

        bool inside = u >= 0f && u <= 1f && v >= 0f && v <= 1f;
        playerMarker.gameObject.SetActive(inside);
        if (!inside) return;

        var rect = mapImage.rectTransform.rect;
        playerMarker.anchorMin = playerMarker.anchorMax = new Vector2(0.5f, 0.5f);
        playerMarker.anchoredPosition = new Vector2((u - 0.5f) * rect.width, (v - 0.5f) * rect.height);
    }

    private void UpdateSelectionBox()
    {
        if (selectionBox == null || mapImage == null) return;

        selectionBox.gameObject.SetActive(hasSelection);
        if (!hasSelection) return;

        var rect = mapImage.rectTransform.rect;
        float cell = rect.width / (radius * 2 + 1);

        selectionBox.anchorMin = selectionBox.anchorMax = new Vector2(0.5f, 0.5f);
        selectionBox.sizeDelta = new Vector2(cell, cell);
        selectionBox.anchoredPosition = new Vector2(selected.x * cell, selected.y * cell);
    }

    // ───────────────────────── 선택 / 구매 ─────────────────────────

    /// <summary>지도를 눌렀을 때 MapClickRelay가 호출한다. uv는 이미지 안 0~1 좌표다.</summary>
    public void OnMapClicked(Vector2 uv)
    {
        EnsureManager();
        if (manager == null) return;

        int span = radius * 2 + 1;
        int cx = Mathf.Clamp(Mathf.FloorToInt(uv.x * span), 0, span - 1) - radius;
        int cy = Mathf.Clamp(Mathf.FloorToInt(uv.y * span), 0, span - 1) - radius;

        hasSelection = true;
        selected = new Vector2Int(cx, cy);

        UpdateSelectionPanel();
    }

    private void UpdateSelectionPanel()
    {
        UpdateSelectionBox();

        if (!hasSelection)
        {
            if (selectionTitleText != null) selectionTitleText.text = "Select an island";
            if (selectionBodyText != null) selectionBodyText.text = "Click the map.";
            if (buyButton != null) buyButton.interactable = false;
            if (buyButtonLabel != null) buyButtonLabel.text = "Buy";
            if (guideButton != null) guideButton.interactable = false;
            if (guideButtonLabel != null) guideButtonLabel.text = "Guide";
            return;
        }

        ChunkState state = manager.GetState(selected);
        bool known = state == ChunkState.Unlocked || state == ChunkState.Purchasable || revealLockedChunks;

        if (selectionTitleText != null)
        {
            string profile = known ? manager.GetProfileName(selected) : null;
            selectionTitleText.text = string.IsNullOrEmpty(profile) ? "Unknown" : profile;
        }

        if (selectionBodyText != null)
            selectionBodyText.text = $"({selected.x}, {selected.y})\n{StateLabel(state)}";

        if (buyButton != null) buyButton.interactable = state == ChunkState.Purchasable;
        if (buyButtonLabel != null)
            buyButtonLabel.text = state == ChunkState.Purchasable ? "Buy  " + CostLabel() : "Buy";

        // 아직 모르는 구역은 안내하지 않는다. 가본 적도 살 수도 없는 곳을 가리키면
        // 화살표가 "저기 뭔가 있다"는 정보를 공짜로 흘린다.
        if (guideButton != null) guideButton.interactable = known;
        if (guideButtonLabel != null) guideButtonLabel.text = IsGuidingSelected() ? "Stop" : "Guide";
    }

    /// <summary>지금 안내 중인 목표가 선택한 섬인지. 버튼 글자를 Guide/Stop으로 바꾸는 데 쓴다.</summary>
    private bool IsGuidingSelected()
    {
        if (!hasSelection || !NavigationTarget.HasTarget || manager == null) return false;
        if (!manager.TryGetLandingSpot(selected, out Vector3 spot)) return false;

        return ((Vector2)spot - NavigationTarget.Position).sqrMagnitude < 0.01f;
    }

    /// <summary>
    /// 선택한 섬으로 길 안내를 켜거나 끈다.
    ///
    /// 목표는 구역 중심이 아니라 해안의 상륙 지점이다. 중심을 가리키면 200칸짜리 섬
    /// 한가운데를 가리키게 되고, 보트는 해안에서 멈추므로 화살표가 영영 안 꺼진다.
    /// </summary>
    private void OnGuideClicked()
    {
        if (!hasSelection || manager == null) return;

        if (!manager.TryGetLandingSpot(selected, out Vector3 spot))
        {
            SetStatus("No landing spot found.");
            return;
        }

        string name = manager.GetProfileName(selected);
        if (string.IsNullOrEmpty(name)) name = $"({selected.x}, {selected.y})";

        bool on = NavigationTarget.Toggle(spot, name);
        SetStatus(on ? $"Guiding to {name}." : "Guide off.");
        UpdateSelectionPanel();
    }

    private string StateLabel(ChunkState state)
    {
        switch (state)
        {
            case ChunkState.Unlocked: return "Owned";
            case ChunkState.Purchasable: return "For sale - " + CostLabel();
            default: return "Not reachable yet";
        }
    }

    private string CostLabel()
    {
        if (manager == null) return "?";
        if (manager.unlockCostAmount <= 0 || string.IsNullOrEmpty(manager.unlockCostItemID)) return "free";

        return $"{manager.unlockCostItemID} {manager.unlockCostAmount}";
    }

    private void OnBuyClicked()
    {
        EnsureManager();
        if (manager == null || !hasSelection) return;

        // 누른 뒤 상태가 바뀌었을 수 있다(세이브 불러오기 등). 다시 확인한다.
        if (manager.GetState(selected) != ChunkState.Purchasable)
        {
            Refresh();
            return;
        }

        Ask($"Unlock island ({selected.x}, {selected.y})?\nCost: {CostLabel()}", DoBuy);
    }

    private void DoBuy()
    {
        EnsureManager();
        if (manager == null) return;

        MapUnlockManager.PurchaseResult result = manager.TryPurchase(selected);

        SetStatus(MapUnlockManager.DescribeResult(
            result, manager.unlockCostItemID, manager.unlockCostAmount));

        // 산 섬과 새로 인접해진 이웃이 바뀌므로 그 칸들만 다시 칠해진다.
        Refresh();
    }

    // ───────────────────────── 확인 창 ─────────────────────────

    private void Ask(string message, Action onYes)
    {
        pendingAction = onYes;

        if (confirmText != null) confirmText.text = message;
        if (confirmRoot != null) confirmRoot.SetActive(true);
    }

    private void OnConfirmYes()
    {
        Action action = pendingAction;

        // 먼저 닫는다. action이 창을 닫으면 이 뒤의 코드가 돌지 않을 수 있다.
        CloseConfirm();

        action?.Invoke();
    }

    private void CloseConfirm()
    {
        pendingAction = null;
        if (confirmRoot != null) confirmRoot.SetActive(false);
    }

    // ───────────────────────── 알림 문구 ─────────────────────────

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;

        if (statusRoutine != null)
        {
            StopCoroutine(statusRoutine);
            statusRoutine = null;
        }

        if (!string.IsNullOrEmpty(message) && statusSeconds > 0f && gameObject.activeInHierarchy)
            statusRoutine = StartCoroutine(ClearStatusAfterDelay());
    }

    private IEnumerator ClearStatusAfterDelay()
    {
        yield return new WaitForSecondsRealtime(statusSeconds);

        if (statusText != null) statusText.text = string.Empty;
        statusRoutine = null;
    }
}
