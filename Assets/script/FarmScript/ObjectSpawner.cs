using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public class ObjectSpawner : MonoBehaviour
{
    public Tilemap groundTilemap;
    public Tilemap waterTilemap;

    [Header("배치 설정")]
    public float spawnCheckRadius = 0.5f;
    public float minDistanceBetweenObjects = 0.8f;
    public LayerMask obstacleLayer;
    public int maxPositionSearchTries = 50;

    [System.Serializable]
    public class StaticResourceRule
    {
        public string ruleName;
        public GameObject[] prefabs;
        public int spawnCount = 10;
    }

    /// <summary>
    /// 섬 하나의 자원 구성. 섬마다 다른 프로필을 쓰게 해서 "원하는 섬을 고르는" 선택에
    /// 의미를 준다. 전부 같은 구성이면 지도를 띄워도 플레이어는 아무 데나 찍는다.
    /// </summary>
    [System.Serializable]
    public class IslandProfile
    {
        [Tooltip("지도에 표시할 이름. TMP 기본 폰트에 한글 글리프가 없으므로 영어로 쓴다.")]
        public string profileName = "Island";

        public List<StaticResourceRule> rules = new List<StaticResourceRule>();
    }

    [Header("섬 프로필")]
    [Tooltip("섬마다 다른 자원 구성. 비워두면 아래 resourceRules를 모든 섬에 그대로 쓴다.")]
    public List<IslandProfile> islandProfiles = new List<IslandProfile>();

    [Tooltip("시작 섬(0,0)이 쓸 프로필 번호. 시작 섬이 실행마다 바뀌면 안 되므로 고정한다.")]
    public int homeProfileIndex;

    [Tooltip("islandProfiles가 비어 있을 때 모든 섬에 쓰는 폴백 구성.")]
    public List<StaticResourceRule> resourceRules = new List<StaticResourceRule>();
    // 런타임 전용. public인 채로 두면 씬에 직렬화되는데, 실제로 Tree.prefab 에셋
    // 참조가 한 개 섞여 저장돼 있었다. 그 상태로 ClearSpawned가 돌면 Destroy가
    // 에셋을 지우려 들어 "Destroying assets is not permitted" 에러가 난다.
    [System.NonSerialized]
    public List<GameObject> spawnedObjects = new List<GameObject>();

    /// <summary>
    /// 지금까지 뿌린 나무/돌을 전부 치운다. 세이브를 불러오며 지형을 다시 만들 때 쓴다.
    /// 이걸 안 하면 같은 자리에 두 벌이 겹쳐서 쌓인다.
    /// </summary>
    public void ClearSpawned()
    {
        foreach (var obj in spawnedObjects)
        {
            // 씬에 있는 인스턴스만 지운다. 에셋(프리팹)을 Destroy하면 에러가 난다.
            if (obj != null && obj.scene.IsValid()) Destroy(obj);
        }

        spawnedObjects.Clear();

        // 이것도 같이 비워야 한다. 간격 검사에 쓰이므로, 지워진 옛 위치가 남아 있으면
        // 새 배치를 계속 밀어낸다. (다시 만들 때마다 나무가 조금씩 덜 생긴다.)
        spawnBuckets.Clear();
    }

    // ───────────────────────── 간격 검사 (공간 해시) ─────────────────────────

    /// <summary>
    /// 지금까지 뿌린 위치를 격자 칸에 나눠 담는다.
    ///
    /// 예전에는 List 하나에 전부 넣고 매번 선형으로 훑었다. 이 목록은 청크를 열수록
    /// 계속 길어지는데 시도 횟수가 50이라, 청크 하나를 여는 비용이
    /// (오브젝트 60 x 시도 50 x 누적 위치 수)로 불어났다. 세 번째 섬에서 이미 45만 번이다.
    ///
    /// 칸 크기를 최소 간격과 같게 잡으면 이웃 3x3 칸만 보면 된다. 누적량과 무관하게 일정하다.
    /// </summary>
    private readonly Dictionary<Vector2Int, List<Vector3>> spawnBuckets
        = new Dictionary<Vector2Int, List<Vector3>>();

    private float BucketSize => Mathf.Max(0.01f, minDistanceBetweenObjects);

    private Vector2Int BucketOf(Vector3 pos)
    {
        float size = BucketSize;
        return new Vector2Int(Mathf.FloorToInt(pos.x / size), Mathf.FloorToInt(pos.y / size));
    }

    private bool IsTooClose(Vector3 worldPos)
    {
        float min = BucketSize;
        float minSqr = min * min;
        Vector2Int center = BucketOf(worldPos);

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                var key = new Vector2Int(center.x + dx, center.y + dy);
                if (!spawnBuckets.TryGetValue(key, out var list)) continue;

                foreach (var pos in list)
                {
                    // sqrMagnitude로 비교해 칸마다 제곱근을 뽑지 않는다.
                    if ((pos - worldPos).sqrMagnitude < minSqr) return true;
                }
            }
        }

        return false;
    }

    private void RememberPosition(Vector3 worldPos)
    {
        Vector2Int key = BucketOf(worldPos);

        if (!spawnBuckets.TryGetValue(key, out var list))
        {
            list = new List<Vector3>();
            spawnBuckets[key] = list;
        }

        list.Add(worldPos);
    }

    // 지형 시드에서 파생되는 난수열. SpawnObjectsInChunk가 청크마다 새로 만든다.
    private System.Random rng = new System.Random();

    private List<Vector3Int> currentChunkGroundTiles = new List<Vector3Int>();

    /// <summary>
    /// 청크 하나에 나무/돌을 뿌린다.
    ///
    /// worldSeed는 MapGenerator의 지형 시드다. 같은 시드면 같은 배치가 나와야
    /// 세이브가 정수 하나로 세계를 복원할 수 있다.
    /// </summary>
    public void SpawnObjectsInChunk(Vector2Int chunkCoord, int chunkSize, int worldSeed)
    {
        // 청크마다 독립된 난수열을 만든다. 하나의 난수열을 이어 쓰면 구역을 어떤
        // 순서로 개방했는지가 배치를 바꿔버린다.
        //
        // 전역 UnityEngine.Random을 쓰지 않는 이유: 다른 시스템이 난수를 하나 뽑을 때마다
        // 뽑히는 값이 밀려서, 같은 시드라도 배치가 달라진다.
        rng = new System.Random(worldSeed ^ (chunkCoord.x * 73856093) ^ (chunkCoord.y * 19349663));

        WarnIfObstacleMaskEmpty();

        CacheGroundTilesInChunk(chunkCoord, chunkSize);
        SpawnInCachedTiles(RulesFor(chunkCoord, worldSeed));
    }

    // ───────────────────────── 섬 프로필 ─────────────────────────

    /// <summary>
    /// 이 섬이 쓸 프로필 번호. 프로필이 없으면 -1(= resourceRules 폴백).
    ///
    /// 지도 UI도 <b>반드시 이 함수를</b> 거쳐야 한다. 지도가 자기 식으로 계산하면 실제
    /// 생성 결과와 조용히 어긋나고, 그건 가장 잡기 어려운 종류의 버그가 된다.
    /// </summary>
    public int ProfileIndexFor(Vector2Int chunkCoord, int worldSeed)
    {
        if (islandProfiles == null || islandProfiles.Count == 0) return -1;

        // 시작 섬은 고정이다. 튜토리얼 섬이 실행마다 바뀌면 안 된다.
        if (chunkCoord == Vector2Int.zero)
            return Mathf.Clamp(homeProfileIndex, 0, islandProfiles.Count - 1);

        // 청크 난수열과 같은 해시 상수를 쓴다. 시드가 같으면 섬 구성도 같아야 한다.
        int h = worldSeed ^ (chunkCoord.x * 73856093) ^ (chunkCoord.y * 19349663);

        // Mathf.Abs(h % n)으로 쓰면 h가 int.MinValue일 때 OverflowException이 난다.
        // 비트마스크로 부호 비트만 뗀다.
        return (h & 0x7FFFFFFF) % islandProfiles.Count;
    }

    /// <summary>프로필 이름. 지도에 표시한다. 프로필이 없으면 null.</summary>
    public string ProfileNameFor(Vector2Int chunkCoord, int worldSeed)
    {
        int index = ProfileIndexFor(chunkCoord, worldSeed);
        if (index < 0) return null;

        var profile = islandProfiles[index];
        return profile == null ? null : profile.profileName;
    }

    /// <summary>이 섬에 실제로 적용할 규칙 목록. 프로필이 비어 있으면 폴백으로 내려간다.</summary>
    private List<StaticResourceRule> RulesFor(Vector2Int chunkCoord, int worldSeed)
    {
        int index = ProfileIndexFor(chunkCoord, worldSeed);
        if (index < 0) return resourceRules;

        var profile = islandProfiles[index];
        if (profile == null || profile.rules == null || profile.rules.Count == 0) return resourceRules;

        return profile.rules;
    }

    private bool warnedEmptyMask;

    /// <summary>
    /// obstacleLayer가 비어 있으면 Physics2D.OverlapCircle이 아무것도 감지하지 않는다.
    /// spawnCheckRadius를 설정해 둔 채로 장애물 검사가 조용히 무효가 되는 상태라 한 번 알린다.
    /// </summary>
    private void WarnIfObstacleMaskEmpty()
    {
        if (warnedEmptyMask || obstacleLayer.value != 0) return;

        warnedEmptyMask = true;
        GameLog.LogWarning("[Spawner] obstacleLayer가 비어 있어 장애물 검사가 동작하지 않습니다 " +
                           "(spawnCheckRadius 무효). 레이어를 지정하면 배치가 기존 콜라이더를 피합니다.");
    }

    // ───────────────────────── 저장 / 불러오기 ─────────────────────────

    public void CaptureSettings(WorldGenSave w)
    {
        w.spawnCheckRadius = spawnCheckRadius;
        w.minDistanceBetweenObjects = minDistanceBetweenObjects;
        w.maxPositionSearchTries = maxPositionSearchTries;

        var counts = new int[resourceRules.Count];
        for (int i = 0; i < resourceRules.Count; i++)
            counts[i] = resourceRules[i] == null ? 0 : resourceRules[i].spawnCount;

        w.ruleSpawnCounts = counts;
        w.rulesFingerprint = ComputeRulesFingerprint();
    }

    public void ApplySettings(WorldGenSave w, List<string> changes)
    {
        if (w == null || !w.hasSettings) return;

        SaveDiff.Set(ref spawnCheckRadius, w.spawnCheckRadius, "spawnCheckRadius", changes);
        SaveDiff.Set(ref minDistanceBetweenObjects, w.minDistanceBetweenObjects,
                     "minDistanceBetweenObjects", changes);

        // 0이면 아무것도 배치되지 않는다. 구버전/깨진 값은 무시한다.
        if (w.maxPositionSearchTries > 0)
            SaveDiff.Set(ref maxPositionSearchTries, w.maxPositionSearchTries,
                         "maxPositionSearchTries", changes);

        if (w.ruleSpawnCounts != null)
        {
            int count = Mathf.Min(w.ruleSpawnCounts.Length, resourceRules.Count);
            for (int i = 0; i < count; i++)
            {
                var rule = resourceRules[i];
                if (rule == null) continue;

                SaveDiff.Set(ref rule.spawnCount, w.ruleSpawnCounts[i],
                             $"{rule.ruleName}.spawnCount", changes);
            }

            if (w.ruleSpawnCounts.Length != resourceRules.Count)
                GameLog.LogWarning($"[Save] 자원 규칙 개수가 다릅니다 " +
                                   $"(세이브 {w.ruleSpawnCounts.Length} / 현재 {resourceRules.Count}).");
        }

        // 프리팹 구성은 되돌릴 수 없다. 달라졌다는 사실만 알린다.
        if (w.rulesFingerprint != 0 && w.rulesFingerprint != ComputeRulesFingerprint())
            GameLog.LogWarning("[Save] 자원 규칙의 프리팹 구성이 저장 당시와 다릅니다. " +
                               "나무/돌 배치가 달라집니다.");
    }

    /// <summary>
    /// 규칙 이름 + 프리팹 이름 + 순서 + 섬 프로필을 정수 하나로 접는다.
    ///
    /// string.GetHashCode를 쓰지 않는 이유: 실행 간/런타임 간 안정성이 보장되지 않는다.
    /// 세이브에 적어두고 다음 실행에서 비교하는 값이므로 직접 계산한다 (FNV-1a).
    /// </summary>
    public int ComputeRulesFingerprint()
    {
        unchecked
        {
            int hash = 17;

            // 폴백 목록은 개수를 빼고 접는다. spawnCount는 ruleSpawnCounts로 따로
            // 저장·복원되므로, 여기에 넣으면 복원 전후로 값이 달라져 경고가 헛나간다.
            hash = hash * 31 + HashRules(resourceRules, false);

            if (islandProfiles != null)
            {
                foreach (var profile in islandProfiles)
                {
                    if (profile == null) continue;

                    hash = hash * 31 + StableHash(profile.profileName);

                    // 프로필에서는 개수가 섬의 성격 자체다(Forest 22 vs Quarry 8). 그리고
                    // 복원 경로가 없으므로 이 fingerprint가 유일한 감시 수단이다.
                    hash = hash * 31 + HashRules(profile.rules, true);
                }
            }

            return hash;
        }
    }

    private static int HashRules(List<StaticResourceRule> rules, bool includeCounts)
    {
        unchecked
        {
            int hash = 17;
            if (rules == null) return hash;

            foreach (var rule in rules)
            {
                if (rule == null) continue;

                hash = hash * 31 + StableHash(rule.ruleName);
                if (includeCounts) hash = hash * 31 + rule.spawnCount;

                if (rule.prefabs == null) continue;

                foreach (var prefab in rule.prefabs)
                    hash = hash * 31 + StableHash(prefab == null ? null : prefab.name);
            }
            return hash;
        }
    }

    private static int StableHash(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;

        unchecked
        {
            uint h = 2166136261u;
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return (int)h;
        }
    }

    private void CacheGroundTilesInChunk(Vector2Int chunkCoord, int chunkSize)
    {
        currentChunkGroundTiles.Clear();

        // MapGenerator와 동일하게 검색 시작 좌표를 절반만큼 뒤로 당깁니다. (1사분면 쏠림 해결)
        int startX = (chunkCoord.x * chunkSize) - (chunkSize / 2);
        int startY = (chunkCoord.y * chunkSize) - (chunkSize / 2);

        for (int x = 0; x < chunkSize; x++)
        {
            for (int y = 0; y < chunkSize; y++)
            {
                Vector3Int pos = new Vector3Int(startX + x, startY + y, 0);

                // 물이 없고 땅만 있는 타일 수집
                if (groundTilemap.HasTile(pos) && (waterTilemap == null || !waterTilemap.HasTile(pos)))
                {
                    currentChunkGroundTiles.Add(pos);
                }
            }
        }
    }

    private void SpawnInCachedTiles(List<StaticResourceRule> rules)
    {
        if (currentChunkGroundTiles.Count == 0) return;
        if (rules == null) return;

        foreach (var rule in rules)
        {
            // 인스펙터에서 규칙 칸을 늘리면 null이 들어온다. 검사 없이 쓰면 NRE가 났다.
            if (rule == null) continue;

            for (int i = 0; i < rule.spawnCount; i++)
            {
                TrySpawn(rule);
            }
        }
    }

    private bool TrySpawn(StaticResourceRule rule)
    {
        // 규칙에 프리팹이 안 꽂혀 있으면 할 일이 없다. 반복 안에서 검사하면 매번 돈다.
        if (rule.prefabs == null || rule.prefabs.Length == 0) return false;

        for (int i = 0; i < maxPositionSearchTries; i++)
        {
            Vector3Int tilePos = currentChunkGroundTiles[rng.Next(currentChunkGroundTiles.Count)];
            Vector3 worldPos = groundTilemap.GetCellCenterWorld(tilePos);
            worldPos.z = 0;

            // 싼 검사를 먼저 한다. 물리 질의는 공간 해시를 통과한 자리에만 쓴다
            // (순서를 바꾸기 전에는 시도마다 OverlapCircle이 돌아 청크당 3000번이었다).
            if (IsTooClose(worldPos)) continue;

            Collider2D hit = Physics2D.OverlapCircle(worldPos, spawnCheckRadius, obstacleLayer);
            if (hit != null) continue;

            GameObject prefab = rule.prefabs[rng.Next(rule.prefabs.Length)];
            GameObject obj = Instantiate(prefab, worldPos, Quaternion.identity, this.transform);

            spawnedObjects.Add(obj);
            RememberPosition(worldPos);
            return true;
        }
        return false;
    }
}