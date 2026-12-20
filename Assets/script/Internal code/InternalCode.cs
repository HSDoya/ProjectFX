using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 스타듀밸리 스타일의 건물 출입(씬 워프) + 실내 타일맵 통행 제한(바닥/벽) + 그리드 가구 배치 통합 매니저
/// </summary>
public class InternalCode : MonoBehaviour
{
    public static InternalCode instance;

    // 씬 전환 시 다음 씬에서 플레이어가 등장할 출입구 ID ([B7] 단일 소유)
    private static string pendingSpawnID = "";

    [Header("1. List of entry/exit points (warps) in the current scene")]
    [Tooltip("이 씬에 존재하는 모든 문/출구 및 도착 지점을 등록합니다.")]
    public List<WarpPoint> warpPoints = new List<WarpPoint>();

    [Header("2. Walkable & Blocked Tilemaps ([B1] 레이어 분리 및 통행 판정)")]
    [Tooltip("통과 및 가구 배치가 허용되는 실내 바닥 타일맵 목록 (예: Floor, Rug)")]
    public List<Tilemap> walkableTilemaps = new List<Tilemap>();
    [Tooltip("통과 및 가구 배치가 금지되는 벽/장애물 타일맵 목록 (예: Wall, Counter)")]
    public List<Tilemap> blockedTilemaps = new List<Tilemap>();

    [Tooltip("체크 시 시작할 때 blockedTilemaps에 TilemapCollider2D를 자동으로 활성화해 플레이어 벽 통과를 차단합니다.")]
    public bool autoEnableWallColliders = true;

    [Header("3. Style Placement Rules")]
    public Transform playerTransform;
    [Tooltip("플레이어로부터 가구를 설치/회수/상호작용할 수 있는 최대 거리")]
    public float interactRange = 2.2f;
    [Tooltip("플레이어나 기존 오브젝트와 겹침을 검사할 레이어")]
    public LayerMask obstacleLayer;
    [Tooltip("출입구(워프) 주변 몇 칸 이내에는 가구 설치를 금지할지 설정 (갇힘 방지)")]
    public float doorSafeRadius = 1.2f;

    [Header("4. Placement Preview (Ghost) Settings")]
    public SpriteRenderer previewRenderer;
    public Color validColor = new Color(0.2f, 1f, 0.2f, 0.55f);
    public Color invalidColor = new Color(1f, 0.2f, 0.2f, 0.55f);

    // 내부 데이터 구조체: 출입구 겸 도착 스폰 포인트
    [System.Serializable]
    public class WarpPoint
    {
        [Tooltip("이 지점의 고유 이름 (예: Farm_HouseDoor, House_ExitMat)")]
        public string pointID;
        [Tooltip("플레이어가 도착할 위치 및 출입 트리거 기준 Transform")]
        public Transform pointTransform;

#if UNITY_EDITOR
        [Tooltip("에디터에서 이동할 씬 파일(.unity)을 직접 드래그해서 넣거나 빼세요.")]
        public SceneAsset targetSceneAsset;
#endif
        [Tooltip("빌드/런타임에서 사용하는 대상 씬 이름 (targetSceneAsset을 넣으면 자동 동기화됩니다)")]
        public string targetSceneName;

        [Tooltip("이동할 대상 씬에서 도착할 pointID")]
        public string targetPointID;
        [Tooltip("트리거 반경 (플레이어가 이 거리 안으로 들어오면 감지)")]
        public float triggerRadius = 0.7f;
        [Tooltip("체크하면 밟자마자 즉시 이동(실내 출구 매트용), 해제하면 E키로 이동(야외 문용)")]
        public bool warpOnStep = false;
    }

    // 내부 데이터 구조체: 설치된 가구 추적 데이터
    private class PlacedItemRecord
    {
        public string itemID;
        public GameObject instanceObj;
        public int rotationStep; // 0, 1, 2, 3 (90도 단위)
    }

    // 현재 손에 든 배치 가능 아이템 정보
    private bool isPlacementMode = false;
    private string currentItemID = "";
    private GameObject currentPrefab = null;
    private int currentRotationStep = 0;

    // 셀 좌표별 배치된 가구 딕셔너리 (단일 소유권)
    private Dictionary<Vector3Int, PlacedItemRecord> placedFurnitures = new Dictionary<Vector3Int, PlacedItemRecord>();
    private Camera mainCam;

#if UNITY_EDITOR
    // 인스펙터에서 씬 파일을 드래그해서 넣거나 뺄 때 targetSceneName을 자동으로 맞춤
    private void OnValidate()
    {
        if (warpPoints == null) return;

        foreach (var wp in warpPoints)
        {
            if (wp.targetSceneAsset != null)
            {
                wp.targetSceneName = wp.targetSceneAsset.name;
            }
            else
            {
                wp.targetSceneName = "";
            }
        }
    }
#endif

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning($"[InternalCode] 중복 인스턴스가 감지되어 '{gameObject.name}'의 InternalCode 컴포넌트만 제거했습니다. (기존 활성 인스턴스: '{instance.gameObject.name}')");
            Destroy(this);
            return; // [T5] 중복 인스턴스 초기화 방어
        }
        instance = this;
    }

    private void Start()
    {
        mainCam = Camera.main;

        if (playerTransform == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }

        if (previewRenderer != null)
            previewRenderer.gameObject.SetActive(false);

        if (autoEnableWallColliders)
        {
            SetupWallColliders();
        }

        ApplyPendingSpawnPosition();
    }

    private void Update()
    {
        if (playerTransform == null) return;

        // 1. 건물 출입구(워프) 감지 및 이동 처리 (이번 프레임에 워프가 실행되면 가구 상호작용은 건너뜀)
        if (HandleWarpPoints())
        {
            return;
        }

        // 2. 통과 가능한 바닥 타일맵이 연결된 경우에만 실내 하우징(설치/회수/상호작용) 모드 동작
        if (HasValidWalkableTilemap())
        {
            HandleInteriorHousing();
            HandleFurnitureInteraction();
        }
    }

    // =========================================================================
    // [파트 A] 통과 가능/불가(벽) 타일맵 검증 및 벽 콜라이더 설정
    // =========================================================================

    private void SetupWallColliders()
    {
        if (blockedTilemaps == null) return;

        for (int i = blockedTilemaps.Count - 1; i >= 0; i--)
        {
            Tilemap wallMap = blockedTilemaps[i];
            if (!wallMap)
            {
                blockedTilemaps.RemoveAt(i);
                continue;
            }

            TilemapCollider2D tileCol = wallMap.GetComponent<TilemapCollider2D>();
            if (tileCol == null)
            {
                tileCol = wallMap.gameObject.AddComponent<TilemapCollider2D>();
            }
            tileCol.enabled = true;
            tileCol.isTrigger = false;
        }
    }

    private bool HasValidWalkableTilemap()
    {
        if (walkableTilemaps == null || walkableTilemaps.Count == 0) return false;
        for (int i = walkableTilemaps.Count - 1; i >= 0; i--)
        {
            if (!walkableTilemaps[i])
            {
                walkableTilemaps.RemoveAt(i);
                continue;
            }
            return true;
        }
        return false;
    }

    private Tilemap GetPrimaryFloorTilemap()
    {
        if (walkableTilemaps == null) return null;
        for (int i = walkableTilemaps.Count - 1; i >= 0; i--)
        {
            if (!walkableTilemaps[i])
            {
                walkableTilemaps.RemoveAt(i);
                continue;
            }
            return walkableTilemaps[i];
        }
        return null;
    }

    /// <summary>
    /// 월드 좌표가 통과 가능한 바닥 타일 위인지, 벽(blockedTilemaps)에 막히지 않았는지 검사합니다.
    /// </summary>
    public bool CanMoveTo(Vector2 worldPos)
    {
        if (blockedTilemaps != null)
        {
            for (int i = blockedTilemaps.Count - 1; i >= 0; i--)
            {
                Tilemap tilemap = blockedTilemaps[i];
                if (!tilemap)
                {
                    blockedTilemaps.RemoveAt(i);
                    continue;
                }
                if (tilemap.HasTile(tilemap.WorldToCell(worldPos))) return false;
            }
        }

        if (walkableTilemaps != null)
        {
            for (int i = walkableTilemaps.Count - 1; i >= 0; i--)
            {
                Tilemap tilemap = walkableTilemaps[i];
                if (!tilemap)
                {
                    walkableTilemaps.RemoveAt(i);
                    continue;
                }
                if (tilemap.HasTile(tilemap.WorldToCell(worldPos))) return true;
            }
        }

        return false;
    }

    // =========================================================================
    // [파트 B] 출입구(워프) 시스템
    // =========================================================================

    private void ApplyPendingSpawnPosition()
    {
        if (string.IsNullOrEmpty(pendingSpawnID) || playerTransform == null) return;

        foreach (var wp in warpPoints)
        {
            if (wp.pointID == pendingSpawnID && wp.pointTransform != null)
            {
                playerTransform.position = wp.pointTransform.position;
                break;
            }
        }

        pendingSpawnID = "";
    }

    /// <summary>
    /// 워프가 실행되었으면 true를 반환합니다.
    /// </summary>
    private bool HandleWarpPoints()
    {
        if (warpPoints == null || warpPoints.Count == 0) return false;

        bool interactPressed = (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame);

        foreach (var wp in warpPoints)
        {
            if (wp.pointTransform == null || string.IsNullOrEmpty(wp.targetSceneName)) continue;

            float dist = Vector2.Distance(playerTransform.position, wp.pointTransform.position);
            if (dist <= wp.triggerRadius)
            {
                if (wp.warpOnStep || interactPressed)
                {
                    ExecuteSceneWarp(wp.targetSceneName, wp.targetPointID);
                    return true;
                }
            }
        }

        return false;
    }

    public void ExecuteSceneWarp(string sceneName, string destinationPointID)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogWarning("[InternalCode] 이동할 씬이 지정되지 않았습니다. 인스펙터의 Target Scene Asset에 씬 파일을 드래그해 넣어주세요.");
            return;
        }

        pendingSpawnID = destinationPointID;
        SceneManager.LoadScene(sceneName);
    }

    // =========================================================================
    // [파트 C] 실내 그리드 가구 배치, 회수 및 E키 상호작용 디버그 확인
    // =========================================================================

    private void HandleInteriorHousing()
    {
        Tilemap refFloor = GetPrimaryFloorTilemap();
        if (refFloor == null) return;

        if (mainCam == null) mainCam = Camera.main;
        if (mainCam == null || Mouse.current == null) return;

        Vector2 mouseScreenPos = Mouse.current.position.ReadValue();
        Vector3 mouseWorldPos = mainCam.ScreenToWorldPoint(mouseScreenPos);
        mouseWorldPos.z = 0f;

        Vector3Int targetCell = refFloor.WorldToCell(mouseWorldPos);
        Vector3 cellCenter = refFloor.GetCellCenterWorld(targetCell);
        cellCenter.z = 0f;

        if (isPlacementMode && currentPrefab != null)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                currentRotationStep = (currentRotationStep + 1) % 4;
            }

            bool canPlace = CanPlaceAt(targetCell, cellCenter);

            if (previewRenderer != null)
            {
                previewRenderer.gameObject.SetActive(true);
                previewRenderer.transform.position = cellCenter;
                previewRenderer.transform.rotation = Quaternion.Euler(0f, 0f, currentRotationStep * -90f);
                previewRenderer.color = canPlace ? validColor : invalidColor;
            }

            if (Mouse.current.leftButton.wasPressedThisFrame && canPlace)
            {
                PlaceItemAt(targetCell, cellCenter);
            }
        }
        else
        {
            if (previewRenderer != null && previewRenderer.gameObject.activeSelf)
                previewRenderer.gameObject.SetActive(false);
        }

        // 우클릭 시 커서 위치의 설치된 가구 회수 ([S6] 일원화된 회수 경로)
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            if (Vector2.Distance(playerTransform.position, cellCenter) <= interactRange)
            {
                TryRemoveFurnitureAt(targetCell);
            }
        }
    }

    /// <summary>
    /// 설치된 가구 근처에서 E키를 누르면 가장 가까운 가구를 인식하여 디버그 로그를 출력합니다.
    /// </summary>
    private void HandleFurnitureInteraction()
    {
        if (Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;
        if (placedFurnitures.Count == 0) return;

        float closestDist = interactRange;
        Vector3Int closestCell = Vector3Int.zero;
        PlacedItemRecord closestRecord = null;

        foreach (var pair in placedFurnitures)
        {
            PlacedItemRecord record = pair.Value;
            if (record == null || record.instanceObj == null) continue;

            float dist = Vector2.Distance(playerTransform.position, record.instanceObj.transform.position);
            if (dist <= closestDist)
            {
                closestDist = dist;
                closestCell = pair.Key;
                closestRecord = record;
            }
        }

        if (closestRecord != null)
        {
            Debug.Log($"[InternalCode] 가구 상호작용 인식되었습니다! | 아이템 ID: '{closestRecord.itemID}' | 오브젝트: '{closestRecord.instanceObj.name}' | 셀 좌표: {closestCell} | 거리: {closestDist:F2}");
        }
    }

    /// <summary>
    /// 퀵슬롯에서 설치 가능한 가구 아이템을 선택했을 때 외부(PlayerQuickSlot 등)에서 호출
    /// </summary>
    public void EnterPlacementMode(string itemID, GameObject prefab, Sprite previewSprite)
    {
        currentItemID = itemID;
        currentPrefab = prefab;
        currentRotationStep = 0;
        isPlacementMode = (prefab != null);

        if (previewRenderer != null && previewSprite != null)
        {
            previewRenderer.sprite = previewSprite;
        }
    }

    public void ExitPlacementMode()
    {
        isPlacementMode = false;
        currentItemID = "";
        currentPrefab = null;
        currentRotationStep = 0;

        if (previewRenderer != null)
            previewRenderer.gameObject.SetActive(false);
    }

    public bool CanPlaceAt(Vector3Int cell, Vector2 worldPos)
    {
        if (!CanMoveTo(worldPos)) return false;
        if (placedFurnitures.ContainsKey(cell)) return false;
        if (Vector2.Distance(playerTransform.position, worldPos) > interactRange) return false;

        foreach (var wp in warpPoints)
        {
            if (wp.pointTransform != null && Vector2.Distance(wp.pointTransform.position, worldPos) < doorSafeRadius)
                return false;
        }

        Collider2D hit = Physics2D.OverlapBox(worldPos, new Vector2(0.7f, 0.7f), 0f, obstacleLayer);
        if (hit != null && !hit.isTrigger) return false;

        return true;
    }

    private void PlaceItemAt(Vector3Int cell, Vector3 worldPos)
    {
        Quaternion rot = Quaternion.Euler(0f, 0f, currentRotationStep * -90f);
        GameObject obj = Instantiate(currentPrefab, worldPos, rot);

        placedFurnitures[cell] = new PlacedItemRecord
        {
            itemID = currentItemID,
            instanceObj = obj,
            rotationStep = currentRotationStep
        };

        Debug.Log($"[InternalCode] 가구 설치 완료: '{currentItemID}' (셀: {cell})");

        // TODO: 인벤토리/퀵슬롯에서 currentItemID 1개 차감 처리 연결
        // 예: Inventory.instance.RemoveItem(currentItemID, 1);
    }

    public bool TryRemoveFurnitureAt(Vector3Int cell)
    {
        if (placedFurnitures.TryGetValue(cell, out PlacedItemRecord record))
        {
            if (record.instanceObj != null)
                Destroy(record.instanceObj);

            placedFurnitures.Remove(cell);

            // TODO: 회수한 가구(record.itemID) 1개를 인벤토리로 돌려주는 처리 연결
            // 예: Inventory.instance.AddItem(ItemDataManager.instance.GetItemDataByID(record.itemID));
            return true;
        }
        return false;
    }

    private void OnDrawGizmos()
    {
        if (warpPoints == null) return;

        foreach (var wp in warpPoints)
        {
            if (wp.pointTransform == null) continue;
            Gizmos.color = wp.warpOnStep ? Color.green : Color.cyan;
            Gizmos.DrawWireSphere(wp.pointTransform.position, wp.triggerRadius);
        }
    }
}