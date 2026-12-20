using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using Unity.Cinemachine;

/// <summary>
/// 섬 사이를 건너는 보트. 아이템으로 물 위에 진수하고, 보트를 클릭하거나 E를 눌러 탑승한다.
/// (클릭 쪽 판정은 <see cref="PlayerMove"/>가 가진다. 클릭 하나를 공격/설치/탑승 중
///  무엇으로 쓸지는 한 곳에서 정해야 순서가 갈라지지 않는다.)
///
/// 이동 규칙이 "물 위에서만"이 아니라 <b>"땅이 아니면 지나간다"</b>다.
/// 해금되지 않은 청크는 타일이 아예 생성되지 않아서 물 타일조차 없다. 물만 허용하면
/// 출항 직후 멈춘다.
///
/// 탑승 중에는 플레이어를 보트의 자식으로 붙이지 않고 매 프레임 위치만 맞춘다
/// (<see cref="riderOffset"/>만큼 띄워서 선체 안에 서 있게 한다).
/// 자식으로 붙이면 보트의 스케일이 플레이어에게 상속돼 찌그러진다.
/// 카메라는 플레이어를 따라가므로, 위치만 맞춰도 카메라가 보트를 따라온다 —
/// Cinemachine을 건드릴 필요가 없다.
/// </summary>
public class BoatController : MonoBehaviour
{
    [Header("이동")]
    [Tooltip("초당 유닛. 섬 사이 바다 폭이 약 45유닛이라 19면 2.4초쯤에 건넌다.")]
    public float speed = 19f;

    [Header("상호작용")]
    [Tooltip("이 거리 안에서 E를 누르면 탑승한다.")]
    public float boardRange = 2.5f;

    [Tooltip("탑승한 플레이어를 보트 중심에서 얼마나 띄울지.\n" +
             "보트의 피벗은 선체 중심이고 플레이어 스프라이트는 가운데가 피벗(높이 1유닛)이라, " +
             "그대로 겹쳐두면 아래쪽 0.22유닛이 선체 바닥(-0.28)을 뚫고 나온다. " +
             "0.4면 발이 선체 안(-0.1)으로 들어와 배에 서 있는 모양이 된다.")]
    public Vector2 riderOffset = new Vector2(0f, 0.4f);

    [Header("카메라")]
    [Tooltip("탑승 중 Cinemachine 위치 댐핑(초). 카메라는 '속도 x 댐핑'만큼 뒤처지므로, " +
             "걷기에 맞춘 1초를 그대로 쓰면 19유닛/초에서 19유닛 뒤 - 화면(약 14유닛) 밖이다. " +
             "0.1이면 약 1.9유닛 뒤를 따른다.")]
    public float sailingDamping = 0.1f;

    [Tooltip("탑승 중 직교 카메라 크기. 0 이하면 줌을 건드리지 않는다. " +
             "기본 4.03은 가로 약 14유닛이라 0.74초면 화면 하나를 지나가 앞이 안 보인다. " +
             "7이면 약 24유닛, 1.3초 앞을 본다.")]
    public float sailingOrthoSize = 7f;

    [Tooltip("줌이 바뀌는 데 걸리는 대략적인 시간(초). 뚝 끊기면 멀미가 난다.")]
    public float zoomSeconds = 0.4f;

    [Header("플레이스홀더 외형")]
    [Tooltip("SpriteRenderer에 스프라이트가 비어 있을 때만 쓴다. 아트가 들어오면 무시된다.")]
    public Color bodyColor = new Color(0.42f, 0.26f, 0.13f);   // 갈색

    /// <summary>
    /// 플레이스홀더를 쓸 때의 정렬 순서.
    ///
    /// 씬의 정렬: sea=1, lend=2, CropOverlay=3, Player=5.
    /// 예전처럼 1로 두면 <b>바닷물과 같은 순서라 물 밑에 그려져 아예 보이지 않는다.</b>
    /// 4여야 물과 땅을 덮으면서, 탑승 중인 플레이어는 보트 위에 그대로 남는다.
    /// </summary>
    private const int PlaceholderSortingOrder = 4;

    /// <summary>지금 타고 있는 보트. 동시에 두 대를 타는 상태를 막는다.</summary>
    public static BoatController Riding { get; private set; }

    public bool IsRiding => Riding == this;

    private SpriteRenderer spriteRenderer;
    private PlayerMove rider;

    private MapGenerator mapGen;
    private MapUnlockManager unlockManager;
    private Tilemap groundTilemap;

    private CinemachineCamera vcam;
    private CinemachinePositionComposer composer;
    private bool cameraTaken;    // 댐핑을 바꿔놓은 상태인가
    private bool zooming;        // 줌을 보간하는 중인가 (내린 뒤 되돌릴 때도 켜져 있다)
    private float zoomTarget;
    private float zoomVelocity;

    // 원래 값은 '처음 빌린 보트'가 기록하고 모두가 그 값으로 되돌린다.
    // 보트마다 따로 저장하면, 줌이 돌아오는 도중에 다른 보트를 탔을 때
    // 그 보트가 '넓어진 중간값'을 원래 값으로 기억해 영영 어긋난다.
    private static bool cameraSaved;
    private static Vector3 originalDamping;
    private static float originalOrthoSize;

    // ───────────────────────── 준비 ─────────────────────────

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null) spriteRenderer = gameObject.AddComponent<SpriteRenderer>();

        if (spriteRenderer.sprite == null)
        {
            spriteRenderer.sprite = PlaceholderSprite.MakeCircle(bodyColor);

            // 플레이스홀더는 1x1이므로 footprint만큼 늘린다(BuildingSite와 같은 방침).
            // footprint가 2x1이라 원은 가로로 늘어난 타원이 된다 - 배 모양에 가깝다.
            // 완전한 원을 원하면 프리팹의 footprintSize를 1x1로 바꾸면 되지만, 그만큼
            // 차지하는 칸도 한 칸으로 줄어든다.
            var placeable = GetComponent<PlaceableFurniture>();
            Vector2 size = placeable != null ? placeable.footprintSize : new Vector2(2f, 1f);
            transform.localScale = new Vector3(size.x, size.y, 1f);

            // 아트가 꽂혀 있으면 건드리지 않는다. 그때는 프리팹에 설정한 값이 맞다.
            spriteRenderer.sortingOrder = PlaceholderSortingOrder;
        }
    }

    private void OnDestroy()
    {
        // 줌이 돌아오는 중에 파괴되면 카메라가 넓어진 채로 남는다. 즉시 되돌린다.
        ReleaseCamera(true);

        // 타고 있던 보트가 사라지면 조작권을 돌려준다. 안 하면 입력이 영구히 잠긴다.
        if (Riding != this) return;

        if (rider != null) rider.SetRiding(false);
        rider = null;
        Riding = null;
    }

    // ───────────────────────── 카메라 ─────────────────────────

    /// <summary>
    /// 탑승하는 동안만 카메라를 보트에 맞춘다.
    ///
    /// 씬 값을 통째로 낮추지 않는 이유: 걷기(5유닛/초)에는 지금 댐핑이 맞다.
    /// 보트에서만 안 맞으므로 보트가 빌려 쓰고 돌려준다.
    /// </summary>
    private void TakeCamera()
    {
        if (cameraTaken) return;

        // 씬에 가상 카메라가 하나뿐이라 그냥 찾는다. 탑승할 때 한 번이라 비용이 없다.
        if (vcam == null) vcam = FindFirstObjectByType<CinemachineCamera>();
        if (vcam == null) return;

        if (composer == null) composer = vcam.GetComponent<CinemachinePositionComposer>();

        if (!cameraSaved)
        {
            cameraSaved = true;
            originalDamping = composer != null ? composer.Damping : Vector3.one;
            originalOrthoSize = vcam.Lens.OrthographicSize;
        }

        cameraTaken = true;

        if (composer != null) composer.Damping = Vector3.one * Mathf.Max(0f, sailingDamping);

        if (sailingOrthoSize > 0f)
        {
            zoomTarget = sailingOrthoSize;
            zooming = true;
        }
    }

    /// <summary>
    /// 카메라를 돌려준다. 댐핑은 즉시(눈에 보이지 않는다), 줌은 보간해서 되돌린다.
    /// 줌이 다 돌아올 때까지 <see cref="UpdateZoom"/>이 돌아야 하므로 참조는 그때까지 쥐고 있는다.
    /// </summary>
    private void ReleaseCamera(bool immediate)
    {
        if (!cameraTaken && !zooming) return;

        if (cameraTaken && composer != null) composer.Damping = originalDamping;
        cameraTaken = false;

        if (vcam == null)
        {
            ForgetCamera();
            return;
        }

        if (!zooming || immediate)
        {
            if (zooming) vcam.Lens.OrthographicSize = originalOrthoSize;
            ForgetCamera();
            return;
        }

        zoomTarget = originalOrthoSize;   // 여기서 끝내지 않고 보간해서 돌아간다
    }

    private void ForgetCamera()
    {
        zooming = false;
        vcam = null;
        composer = null;
        cameraSaved = false;
    }

    private void UpdateZoom()
    {
        if (!zooming) return;
        if (vcam == null)
        {
            ForgetCamera();
            return;
        }

        float size = Mathf.SmoothDamp(vcam.Lens.OrthographicSize, zoomTarget,
                                      ref zoomVelocity, Mathf.Max(0.01f, zoomSeconds));
        vcam.Lens.OrthographicSize = size;

        // 내린 뒤 원래 크기까지 돌아왔으면 손을 뗀다.
        // 계속 쥐고 있으면 다른 곳에서 줌을 바꿔도 이쪽이 덮어쓴다.
        if (!cameraTaken && Mathf.Abs(size - zoomTarget) < 0.01f)
        {
            vcam.Lens.OrthographicSize = zoomTarget;
            ForgetCamera();
        }
    }

    // 한 번이라도 찾아봤는지. 못 찾았다는 사실도 기억해야 한다.
    private bool searchedRefs;

    /// <summary>
    /// 지도 참조를 확보한다. <b>한 번만</b> 찾는다.
    ///
    /// 예전엔 null일 때마다 다시 찾았는데, 씬에 MapGenerator가 없으면
    /// 보트마다 매 프레임 FindFirstObjectByType이 두 번씩 돌았다(씬 전체 순회).
    /// </summary>
    private void EnsureRefs()
    {
        if (!searchedRefs)
        {
            searchedRefs = true;
            mapGen = FindFirstObjectByType<MapGenerator>();
            unlockManager = FindFirstObjectByType<MapUnlockManager>();
        }

        // 타일맵은 매니저를 찾은 뒤에야 읽을 수 있고, 값만 옮기는 것이라 비용이 없다.
        if (groundTilemap == null && mapGen != null) groundTilemap = mapGen.groundTilemap;
    }

    private void Update()
    {
        if (IsRiding)
        {
            // 참조가 필요한 쪽은 항해뿐이다. 세워둔 보트까지 지도를 찾을 이유가 없다.
            EnsureRefs();
            HandleSailing();
        }
        else
        {
            HandleBoarding();
        }

        // 내린 뒤에도 줌이 다 돌아올 때까지는 돌아야 한다. 평소에는 bool 하나만 보고 빠져나간다.
        UpdateZoom();
    }

    // ───────────────────────── 승선 / 하선 ─────────────────────────

    private void HandleBoarding()
    {
        if (Riding != null) return;                 // 이미 다른 보트를 타고 있다
        if (MenuWindow.IsAnyOpen) return;           // 창이 열려 있으면 입력을 가로채지 않는다
        if (Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;

        var player = FindFirstObjectByType<PlayerMove>();
        if (player == null) return;
        if (Vector2.Distance(player.transform.position, transform.position) > boardRange) return;

        Mount(player);
    }

    /// <summary>
    /// 탑승한 플레이어가 있어야 할 자리. 탑승 순간과 항해 중이 같은 식을 써야
    /// 타자마자 한 칸 덜컥 움직이는 일이 없다.
    /// </summary>
    private Vector3 RiderPosition => transform.position + (Vector3)riderOffset;

    public void Mount(PlayerMove player)
    {
        if (Riding != null || player == null) return;

        rider = player;
        Riding = this;

        player.SetRiding(true);
        player.transform.position = RiderPosition;
        TakeCamera();

        GameLog.Log("[보트] 탑승. 이동은 방향키/WASD, 하선은 E.");   // 하선은 E만 — 항해 중에는 월드 클릭이 막힌다
    }

    private void HandleSailing()
    {
        Sail();

        // 플레이어를 보트에 붙인다. 자식으로 만들지 않는 이유는 클래스 주석 참고.
        if (rider != null) rider.transform.position = RiderPosition;

        if (MenuWindow.IsAnyOpen) return;
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) TryDismount();
    }

    private void TryDismount()
    {
        if (!TryFindLandingSpot(out Vector3 landing))
        {
            // 물 위에 내려놓으면 콜라이더가 되살아나면서 플레이어가 갇힌다. 아예 막는다.
            GameLog.Log("[보트] 내릴 땅이 없습니다. 섬에 더 가까이 가세요.");
            return;
        }

        if (rider != null)
        {
            rider.transform.position = landing;
            rider.SetRiding(false);
        }

        rider = null;
        Riding = null;
        ReleaseCamera(false);

        GameLog.Log("[보트] 하선했습니다.");
    }

    /// <summary>
    /// 보트 주변에서 가장 가까운 땅 타일을 찾는다. 가까운 테두리부터 넓혀가며 본다.
    /// </summary>
    private bool TryFindLandingSpot(out Vector3 landing)
    {
        landing = transform.position;
        if (groundTilemap == null) return false;

        Vector3Int center = groundTilemap.WorldToCell(transform.position);

        for (int r = 1; r <= 4; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    // 테두리만 본다. 안쪽은 더 작은 r에서 이미 봤다.
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;

                    var cell = new Vector3Int(center.x + dx, center.y + dy, 0);
                    if (!groundTilemap.HasTile(cell)) continue;

                    landing = groundTilemap.GetCellCenterWorld(cell);
                    landing.z = 0f;
                    return true;
                }
            }
        }

        return false;
    }

    // ───────────────────────── 항해 ─────────────────────────

    private void Sail()
    {
        if (MenuWindow.IsAnyOpen) return;

        Vector2 input = ReadMove();
        if (input.sqrMagnitude <= 0.0001f) return;
        if (input.sqrMagnitude > 1f) input.Normalize();

        Vector3 step = (Vector3)(input * speed * Time.deltaTime);
        Vector3 pos = transform.position;

        // 축을 따로 본다. 한 번에 보면 해안에 비스듬히 닿을 때 아예 멈춘다.
        // 따로 보면 해안선을 스치며 미끄러진다.
        Vector3 tryX = new Vector3(pos.x + step.x, pos.y, pos.z);
        if (!IsLand(tryX)) pos = tryX;

        Vector3 tryY = new Vector3(pos.x, pos.y + step.y, pos.z);
        if (!IsLand(tryY)) pos = tryY;

        transform.position = ClampToWorld(pos);
    }

    private static Vector2 ReadMove()
    {
        var k = Keyboard.current;
        if (k == null) return Vector2.zero;

        float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f)
                - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
        float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f)
                - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);

        return new Vector2(x, y);
    }

    private bool IsLand(Vector3 worldPos)
    {
        if (groundTilemap == null) return false;
        return groundTilemap.HasTile(groundTilemap.WorldToCell(worldPos));
    }

    /// <summary>
    /// 5x5 격자 밖으로 나가지 않게 가둔다. 밖은 타일도 없는 빈 공간이라
    /// 끝없이 나아가면 돌아올 길을 잃는다.
    /// </summary>
    private Vector3 ClampToWorld(Vector3 pos)
    {
        if (mapGen == null || unlockManager == null) return pos;

        float half = mapGen.chunkSize * 0.5f;
        float limit = unlockManager.maxGridRadius * mapGen.chunkSize + half;

        pos.x = Mathf.Clamp(pos.x, -limit, limit);
        pos.y = Mathf.Clamp(pos.y, -limit, limit);
        return pos;
    }
}
