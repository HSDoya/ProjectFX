using UnityEngine;
using System.Collections.Generic;
// 청크의 현재 상태를 정의합니다.
public enum ChunkState
{
    Unexplored,  // 아직 발견되지 않음 (접근 불가)
    Purchasable, // 주변 땅이 열려서 구매(해금) 가능해짐
    Unlocked     // 이미 개방된 땅
}

public class MapUnlockManager : MonoBehaviour
{
    public MapGenerator mapGenerator;

    [Header("해금 비용")]
    [Tooltip("땅을 사는 데 쓰는 아이템의 itemID. 골드 같은 별도 재화를 만들지 않고 인벤토리 " +
             "아이템을 그대로 쓴다. \"Gold\"로 바꾸면 금괴로 땅을 사게 된다(Rock2가 떨어뜨린다).")]
    public string unlockCostItemID = "Wood";

    [Min(0)]
    [Tooltip("0이면 무료로 개방된다.")]
    public int unlockCostAmount = 1;

    [Header("맵 크기 제한")]
    [Tooltip("중앙을 기준으로 상하좌우 몇 칸까지 확장할지 정합니다. 2로 설정하면 5x5 맵이 됩니다.")]
    public int maxGridRadius = 2; // -2, -1, 0, 1, 2 => 총 5칸 (5x5)

    private Dictionary<Vector2Int, ChunkState> chunkStates = new Dictionary<Vector2Int, ChunkState>();

    void Start()
    {
        if (mapGenerator != null)
        {
            // 세이브가 있으면 그 시드와 생성 설정으로 처음부터 만든다.
            //
            // 이게 없으면 매 실행마다 무작위 시드로 지형을 만들고(청크 하나가 4만 타일),
            // 불러오기가 그걸 전부 부수고 저장된 시드로 다시 만든다. 즉 "시드가 다른 경우"가
            // 예외가 아니라 재시작 후 불러오기의 기본 경로가 된다.
            // 0번이 아니라 마지막에 쓰던 슬롯을 본다. 그래야 그 슬롯을 불러올 때
            // 지형이 이미 같아서 다시 만들지 않는다.
            if (SaveManager.PeekWorld(SaveManager.LastUsedSlot, out WorldGenSave savedWorld))
                SaveManager.ApplyWorld(savedWorld);

            mapGenerator.InitMap();

            // 방금 만든 세계의 시드·설정을 SaveManager에 남긴다.
            //
            // 집 안처럼 MapGenerator가 없는 씬에서 저장할 때 쓸 사본이다. 이 사본도 없고
            // 이전 세이브도 없으면 시드 없는 세이브가 되어, 불러올 때 무작위 시드로 전혀
            // 다른 세계가 열린다(지금은 Save가 그 경우를 거부한다).
            SaveManager.RememberWorld(mapGenerator, this, mapGenerator.objectSpawner);
        }

        // 중앙 (0, 0) 구역은 처음부터 열려 있다
        UnlockChunk(new Vector2Int(0, 0));
    }

    // ───────────────────────── 저장 / 불러오기 ─────────────────────────

    public void CaptureSettings(WorldGenSave w)
    {
        w.maxGridRadius = maxGridRadius;
    }

    public void ApplySettings(WorldGenSave w, List<string> changes)
    {
        if (w == null || !w.hasSettings) return;

        SaveDiff.Set(ref maxGridRadius, w.maxGridRadius, "maxGridRadius", changes);
    }

    /// <summary>구역 개방 상태를 배열로 펴서 내보낸다. (JsonUtility가 Dictionary를 다루지 못한다)</summary>
    public ChunkSave[] CaptureChunks()
    {
        var list = new List<ChunkSave>(chunkStates.Count);
        foreach (var pair in chunkStates)
            list.Add(new ChunkSave { x = pair.Key.x, y = pair.Key.y, state = (int)pair.Value });

        return list.ToArray();
    }

    /// <summary>
    /// 세이브의 구역 상태를 반영한다.
    ///
    /// rebuildWorld가 true면 지형부터 다시 만든다. Start에서 세이브의 시드를 미리 읽어
    /// 세계를 만들기 때문에 보통은 false로 들어와 아무것도 부수지 않는다.
    ///
    /// Purchasable 상태는 따로 복원하지 않는다. UnlockChunk가 이웃을 자동으로 Purchasable로
    /// 만들므로, 개방된 구역만 복원하면 판매 목록은 알아서 맞아떨어진다.
    /// </summary>
    public void LoadChunks(ChunkSave[] saved, bool rebuildWorld)
    {
        if (rebuildWorld)
        {
            if (mapGenerator != null)
            {
                if (mapGenerator.objectSpawner != null) mapGenerator.objectSpawner.ClearSpawned();
                mapGenerator.InitMap(); // 타일맵을 비우고 시드로 오프셋을 다시 잡는다
            }

            chunkStates.Clear();
        }

        bool any = false;
        if (saved != null)
        {
            // 청크 하나당 콜라이더 전체 재생성이다. 열 개를 열면 열 번이 된다.
            if (mapGenerator != null) mapGenerator.BeginBulk();
            try
            {
                foreach (var chunk in saved)
                {
                    if ((ChunkState)chunk.state != ChunkState.Unlocked) continue;
                    UnlockChunk(new Vector2Int(chunk.x, chunk.y));
                    any = true;
                }
            }
            finally
            {
                if (mapGenerator != null) mapGenerator.EndBulk();
            }
        }

        // 구버전 세이브거나 내용이 비었다면 최소한 시작 구역은 열어둔다.
        if (!any) UnlockChunk(new Vector2Int(0, 0));
    }

    // ───────────────────────── 조회 (지도 UI가 쓴다) ─────────────────────────

    // 이 청크가 개방된 땅인지. chunkStates가 private이라 밖에서 물어볼 방법이 없었다.
    // 건물/가구 설치 판정에서 "해금 안 된 땅에는 설치 불가"를 검사하는 데 쓴다.
    public bool IsUnlocked(Vector2Int coord)
    {
        return chunkStates.TryGetValue(coord, out var state) && state == ChunkState.Unlocked;
    }

    /// <summary>구역 상태. 기록이 없으면 Unexplored다.</summary>
    public ChunkState GetState(Vector2Int coord)
    {
        return chunkStates.TryGetValue(coord, out var state) ? state : ChunkState.Unexplored;
    }

    /// <summary>
    /// 이 섬의 자원 구성 이름(지도 표시용). 프로필이 설정되지 않았으면 null.
    ///
    /// 직접 계산하지 않고 ObjectSpawner에게 묻는다. 지도가 자기 식으로 계산하면
    /// 실제로 생성되는 자원과 조용히 어긋나고, 그게 가장 잡기 어려운 버그가 된다.
    /// </summary>
    public string GetProfileName(Vector2Int coord)
    {
        if (mapGenerator == null || mapGenerator.objectSpawner == null) return null;

        return mapGenerator.objectSpawner.ProfileNameFor(coord, mapGenerator.seed);
    }

    // ───────────────────────── 구매 ─────────────────────────

    public enum PurchaseResult
    {
        Ok,
        AlreadyOwned,
        NotForSale,      // 내 땅과 맞닿아 있지 않다
        NotEnoughItems,
    }

    /// <summary>
    /// 지도에서 땅을 산다. <b>값을 받는 곳은 여기 하나뿐이다.</b>
    ///
    /// UnlockChunk 안에 넣지 않는 이유: 그 함수는 세이브 복원(LoadChunks)도 함께 쓴다.
    /// 과금을 안에 두면 불러올 때마다 이미 산 땅값을 다시 받아간다.
    /// </summary>
    public PurchaseResult TryPurchase(Vector2Int coord)
    {
        ChunkState state = GetState(coord);

        if (state == ChunkState.Unlocked) return PurchaseResult.AlreadyOwned;

        // 내 땅과 맞닿은 구역만 살 수 있다. 그래야 보트로 한 번에 건널 수 있는 거리가
        // 보장된다. 멀리 있는 섬을 바로 사면 갈 방법이 없어 진행이 막힌다.
        if (state != ChunkState.Purchasable) return PurchaseResult.NotForSale;

        if (unlockCostAmount > 0 && !string.IsNullOrEmpty(unlockCostItemID))
        {
            if (Inventory.instance == null) return PurchaseResult.NotEnoughItems;

            // 수량이 부족하면 아무것도 차감하지 않고 false를 돌려준다. 롤백할 것이 없다.
            if (!Inventory.instance.TryConsumeItems(unlockCostItemID, unlockCostAmount))
                return PurchaseResult.NotEnoughItems;

            GameLog.Log($"{coord} 구역을 {unlockCostItemID} {unlockCostAmount}개로 개방했습니다.");
        }
        else
        {
            GameLog.Log($"{coord} 구역을 무료로 개방했습니다.");
        }

        UnlockChunk(coord);
        return PurchaseResult.Ok;
    }

    /// <summary>구매 결과를 지도에 띄울 영문 문구로. (TMP 기본 폰트에 한글 글리프가 없다)</summary>
    public static string DescribeResult(PurchaseResult result, string itemID, int amount)
    {
        switch (result)
        {
            case PurchaseResult.Ok: return "Island unlocked.";
            case PurchaseResult.AlreadyOwned: return "You already own this island.";
            case PurchaseResult.NotForSale: return "Not adjacent to your land yet.";
            default: return $"Not enough {itemID} (need {amount}).";
        }
    }

    /// <summary>
    /// 구역을 개방한다. <b>값을 받지 않는다.</b> 구매는 TryPurchase가 맡는다.
    ///
    /// 이 함수는 시작 구역 개방과 세이브 복원도 함께 쓰는 길이다. 여기에 과금을 넣으면
    /// 불러올 때마다 재과금이 되므로, 이름이 말하는 일만 하도록 두었다.
    /// </summary>
    public void UnlockChunk(Vector2Int coord)
    {
        if (chunkStates.ContainsKey(coord) && chunkStates[coord] == ChunkState.Unlocked) return;

        chunkStates[coord] = ChunkState.Unlocked;

        if (mapGenerator == null)
        {
            UpdateNeighbors(coord);
            return;
        }

        // 타일을 쓰는 동안 콜라이더를 꺼둔다. 청크 하나가 4만 칸이라 콜라이더가 켜져 있으면
        // 쓰는 도중에 전체 재생성이 걸린다.
        mapGenerator.BeginBulk();
        try
        {
            mapGenerator.GenerateChunk(coord);
            UpdateNeighbors(coord);
        }
        finally
        {
            mapGenerator.EndBulk();
        }
    }

    private void UpdateNeighbors(Vector2Int coord)
    {
        Vector2Int[] directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        foreach (var dir in directions)
        {
            Vector2Int neighbor = coord + dir;

            //  핵심: 5x5 그리드 제한 (x와 y 좌표가 -2 ~ 2 사이일 때만 구매 대상이 된다)
            if (Mathf.Abs(neighbor.x) > maxGridRadius || Mathf.Abs(neighbor.y) > maxGridRadius) continue;
            if (chunkStates.ContainsKey(neighbor) && chunkStates[neighbor] != ChunkState.Unexplored) continue;

            // 상태만 바꾼다. 지형은 만들지 않는다.
            //
            // 예전엔 여기서 땅만 미리 깔았다. 이유가 셋이었는데 지금은 모두 없어졌다.
            //   (1) 다음 섬이 보이게 → 지도(M)가 한다. 지도는 타일이 아니라 IsGroundAt
            //       계산으로 그려서 타일이 없어도 섬 모양이 나온다.
            //   (2) 상륙할 땅이 필요해서 → 사고 나서 가면 된다. 구매는 지도에서 한다.
            //   (3) 해안에 표지판을 세우려고 → 표지판 시스템 자체가 없어졌다.
            //
            // 미리 깔면 사지 않은 섬에 배를 대고 올라서게 되고, 거기서 밭까지 갈 수 있었다.
            // 해금 전에는 전부 바다 - 배경판이 그 바다를 그린다.
            chunkStates[neighbor] = ChunkState.Purchasable;
        }
    }

    // ───────────────────────── 상륙 지점 ─────────────────────────

    // 해안선이 구불거려서(shapeWobbleAmount) 축 하나로만 쏘면 만(灣)을 지나칠 수 있다.
    // 가운데부터 좌우로 번갈아 비켜가며 다시 쏜다.
    private static readonly int[] LandingLateralOffsets = { 0, 8, -8, 16, -16 };

    /// <summary>
    /// 이 섬에 배를 댈 지점. 네비게이션 화살표의 목표이자 보트가 닿을 곳이다.
    ///
    /// 구역 중심이 아니라 <b>이미 개방된 이웃을 향한 해안</b>을 돌려준다. 중심을 목표로
    /// 삼으면 200x200 섬 한가운데를 가리키게 되고, 보트는 해안에서 멈추므로 영원히
    /// 도착하지 못한다.
    ///
    /// 타일이 아니라 <see cref="MapGenerator.IsGroundAt"/> 계산을 쓴다. 사지 않은 섬은
    /// 타일이 아예 없으므로, 타일을 읽으면 정작 필요한 "아직 안 산 섬이 어디 있나"에
    /// 답하지 못한다.
    /// </summary>
    public bool TryGetLandingSpot(Vector2Int coord, out Vector3 spot)
    {
        spot = Vector3.zero;
        if (mapGenerator == null || mapGenerator.groundTilemap == null) return false;

        int chunkSize = mapGenerator.chunkSize;
        var center = new Vector2Int(coord.x * chunkSize, coord.y * chunkSize);

        // 어느 쪽에서 오는가. 개방된 이웃이 있으면 그쪽, 없으면 원점 방향.
        if (!TryFindApproach(coord, out Vector2Int inward)) return false;

        var ground = mapGenerator.groundTilemap;
        Vector2Int side = new Vector2Int(inward.y, -inward.x);
        int half = chunkSize / 2;

        foreach (int lateral in LandingLateralOffsets)
        {
            // 구역 경계에서 시작해 중심으로 파고들며, 처음 만나는 땅 칸이 해안이다.
            Vector2Int edge = center + inward * (half - 1) + side * lateral;

            for (int step = 0; step < half; step++)
            {
                Vector2Int probe = edge - inward * step;
                var cell = new Vector3Int(probe.x, probe.y, 0);

                // 월드 칸 → 청크 안 칸. IsGroundAt이 쓰는 규칙의 역변환이다.
                int localX = probe.x - (coord.x * chunkSize - half);
                int localY = probe.y - (coord.y * chunkSize - half);
                if (!mapGenerator.IsGroundAt(coord, localX, localY)) continue;

                spot = ground.GetCellCenterWorld(cell);
                spot.z = 0f;
                return true;
            }
        }

        return false;
    }

    /// <summary>플레이어가 이 섬으로 들어올 방향(상하좌우 단위벡터).</summary>
    private bool TryFindApproach(Vector2Int coord, out Vector2Int inward)
    {
        Vector2Int[] directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        foreach (var dir in directions)
        {
            if (!IsUnlocked(coord + dir)) continue;

            inward = dir;   // 이웃이 있는 쪽이 들어오는 방향이다
            return true;
        }

        // 개방된 이웃이 없으면 원점 쪽에서 온다고 본다. 축이 더 먼 쪽을 고른다.
        if (coord == Vector2Int.zero)
        {
            inward = Vector2Int.zero;
            return false;
        }

        inward = Mathf.Abs(coord.x) >= Mathf.Abs(coord.y)
            ? new Vector2Int(coord.x > 0 ? -1 : 1, 0)
            : new Vector2Int(0, coord.y > 0 ? -1 : 1);

        return true;
    }
}
