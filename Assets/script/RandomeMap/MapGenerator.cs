using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

public class MapGenerator : MonoBehaviour
{
    [Header("타일맵 연결")]
    public Tilemap groundTilemap;
    public Tilemap waterTilemap;
    public TileBase groundTile;
    public TileBase waterTile;

    [Header("청크(구역) 맵 생성 설정")]
    [Tooltip("구역 한 변의 칸 수. 섬 중심 사이의 거리이기도 하다 - 섬 사이 간격을 정하는 값이다. " +
             "줄이면 섬도 같이 작아지므로 아래 반경으로 보정해야 한다.")]
    public int chunkSize = 150;
    public float noiseScale = 0.08f;
    [Range(0f, 1f)] public float waterThreshold = 0.4f;

    [Header("섬 크기 및 고립 설정")]
    [Tooltip("시작 섬에서 '무조건 땅'인 반경. 실제 해안선은 이보다 훨씬 밖이다 - " +
             "대략 base + 0.49 x (chunkSize/2 - 1 - base) 지점이다. " +
             "chunkSize 150 / 36이면 가로 약 55, 세로 약 36(세로는 1.5배 눌린다).")]
    public float startIslandRadius = 36f;
    [Tooltip("해금되는 섬에서 '무조건 땅'인 반경. 계산은 시작 섬과 같다. " +
             "chunkSize 150 / 28이면 반경 약 51.")]
    public float unlockedIslandRadius = 28f;
    [Tooltip("해금된 섬의 테두리가 자연스럽게 구불구불해지는 정도 (권장: 4 ~ 8)")]
    public float shapeWobbleAmount = 6f;
    [Tooltip("구역 끝부분을 강제로 바다로 만드는 힘 (대륙 끊김 방지) 권장: 2.0")]
    public float islandEdgePenalty = 2.0f;

    [Header("바다 배경 / 충돌 띠")]
    [Tooltip("월드 전체를 덮는 바다 배경판(쿼드 1장)을 쓴다. 켜면 바다 타일맵 렌더러는 꺼지고 " +
             "물 타일은 충돌/설치 판정 전용이 된다. 끄면 예전처럼 타일이 깔린 곳까지만 바다가 보인다.")]
    public bool useSeaBackdrop = true;

    [Tooltip("배경판이 월드 경계 바깥으로 더 뻗는 칸 수. 보트가 경계에 붙어도 화면 끝에 빈 공간이 보이지 않게 한다.")]
    public int seaBackdropMarginCells = 128;

    [Tooltip("물 타일에서 그림을 떼어내지 못했을 때 배경판이 쓸 단색.")]
    public Color fallbackSeaColor = new Color(0.18f, 0.37f, 0.56f);

    [Tooltip("해안선에서 몇 칸까지 물 타일을 깔지. 바다 그림은 배경판이 그리므로 이 타일들은 충돌/설치 판정 전용이다. " +
             "청크당 약 3만 2천 칸에서 약 2천 칸으로 줄어든다. 0 이하면 예전처럼 청크 전체를 물로 채운다. " +
             "6칸인 이유: 막는 것만 보면 2칸이면 되지만(플레이어는 물 첫 칸에서 멈춘다), " +
             "보트 설치가 사거리 2.5 + footprint 2칸까지 waterTilemap.HasTile을 읽는다.")]
    public int waterCollisionBandCells = 6;

    [Header("기타 설정")]
    public Transform player;
    public ObjectSpawner objectSpawner;

    [Header("시드")]
    public bool useRandomSeed = true;
    public int seed;

    [Header("개발용")]
    [Tooltip("켜면 세이브의 생성 설정을 무시하고 현재 인스펙터 값으로 지형을 만든다. " +
             "생성 파라미터를 조정하는 동안에만 켠다. 시드는 그대로 적용된다.")]
    public bool ignoreSavedWorldSettings;

    /// <summary>
    /// 생성 규칙 버전. 지형이나 오브젝트 배치 방식을 바꿀 때마다 올린다.
    ///
    /// 세이브 포맷 버전과는 다른 것이다. 포맷이 그대로여도 생성 규칙이 바뀌면
    /// 같은 시드가 다른 세계를 만든다. 그 사실을 불러올 때 알려주기 위한 번호다.
    ///
    ///   1: 나무/돌을 전역 UnityEngine.Random으로 뿌리던 시절 (배치 재현 불가)
    ///   2: 청크별 System.Random으로 뿌린다 (시드로 배치 재현)
    ///   3: 섬마다 다른 자원 구성(ObjectSpawner.islandProfiles). 같은 시드라도
    ///      2에서 만든 세계와는 나무/돌 구성이 달라진다. 지형 자체는 동일하다.
    /// </summary>
    public const int GenVersion = 3;

    private float offsetX;
    private float offsetY;

    // 이미 만든 청크. 예전엔 "땅만 만든 청크"와 "물까지 만든 청크"를 따로 셌는데,
    // 사지 않은 구역을 미리 그리지 않게 되면서 중간 상태 자체가 없어졌다.
    private HashSet<Vector2Int> generatedChunks = new HashSet<Vector2Int>();

    // SetTilesBlock에 넘기는 버퍼. 청크마다 4만 칸짜리 배열을 새로 만들면 GC가 튄다.
    private TileBase[] groundBuffer;
    private TileBase[] waterBuffer;
    private int bufferCells;

    // 물 띠 계산용. 매번 새로 잡으면 청크마다 4만 칸짜리 배열이 두 개씩 쓰레기가 된다.
    private bool[] groundMask;   // 이 칸이 땅인가
    private bool[] bandMask;     // 해안선에서 띠 반경 안인가

    private SeaBackdrop seaBackdrop;

    private int bulkDepth;
    private bool groundColliderWasEnabled;
    private bool waterColliderWasEnabled;

    // ───────────────────────── 저장 / 불러오기 ─────────────────────────

    public void CaptureSettings(WorldGenSave w)
    {
        w.genVersion = GenVersion;
        w.hasSeed = true;
        w.seed = seed;

        w.hasSettings = true;
        w.chunkSize = chunkSize;
        w.noiseScale = noiseScale;
        w.waterThreshold = waterThreshold;
        w.startIslandRadius = startIslandRadius;
        w.unlockedIslandRadius = unlockedIslandRadius;
        w.shapeWobbleAmount = shapeWobbleAmount;
        w.islandEdgePenalty = islandEdgePenalty;
    }

    /// <summary>
    /// 시드만 되돌린다. 설정과 분리된 이유: ignoreSavedWorldSettings를 켜고 파라미터를
    /// 조정하는 중에도 시드는 적용되어야 한다. 시드까지 무시하면 아예 다른 세계가 된다.
    /// </summary>
    public void ApplySeed(WorldGenSave w, List<string> changes)
    {
        if (w == null || !w.hasSeed) return;

        if (seed != w.seed) changes?.Add($"seed {seed} → {w.seed}");

        // 다음 InitMap이 시드를 새로 뽑지 않도록 끈다.
        useRandomSeed = false;
        seed = w.seed;
    }

    public void ApplySettings(WorldGenSave w, List<string> changes)
    {
        if (w == null || !w.hasSettings) return;

        // chunkSize는 좌표 체계의 기준이다. 0이 들어오면 세계가 만들어지지 않는다.
        if (w.chunkSize > 0) SaveDiff.Set(ref chunkSize, w.chunkSize, "chunkSize", changes);

        SaveDiff.Set(ref noiseScale, w.noiseScale, "noiseScale", changes);
        SaveDiff.Set(ref waterThreshold, w.waterThreshold, "waterThreshold", changes);
        SaveDiff.Set(ref startIslandRadius, w.startIslandRadius, "startIslandRadius", changes);
        SaveDiff.Set(ref unlockedIslandRadius, w.unlockedIslandRadius, "unlockedIslandRadius", changes);
        SaveDiff.Set(ref shapeWobbleAmount, w.shapeWobbleAmount, "shapeWobbleAmount", changes);
        SaveDiff.Set(ref islandEdgePenalty, w.islandEdgePenalty, "islandEdgePenalty", changes);
    }

    public void InitMap()
    {
        if (useRandomSeed) seed = Random.Range(0, 100000);
        System.Random prng = new System.Random(seed);
        offsetX = prng.Next(-100000, 100000);
        offsetY = prng.Next(-100000, 100000);

        groundTilemap.ClearAllTiles();
        waterTilemap.ClearAllTiles();
        generatedChunks.Clear();

        EnsureSeaBackdrop();
    }

    // ───────────────────────── 바다 배경판 ─────────────────────────

    /// <summary>
    /// 월드 전체를 덮는 바다 배경판을 세우고, 성공하면 바다 타일맵의 렌더러를 끈다.
    ///
    /// 배경판이 바다를 다 그리므로 물 타일은 그릴 이유가 없어진다. 그 덕에 물 타일을
    /// 해안선 둘레로 줄일 수 있고(<see cref="waterCollisionBandCells"/>),
    /// 줄어든 만큼 콜라이더 shape도 같이 줄어든다.
    /// </summary>
    private void EnsureSeaBackdrop()
    {
        if (!useSeaBackdrop || waterTilemap == null) return;

        if (seaBackdrop == null)
        {
            var go = new GameObject("SeaBackdrop", typeof(MeshFilter), typeof(MeshRenderer));
            seaBackdrop = go.AddComponent<SeaBackdrop>();
        }

        // 격자 크기는 MapUnlockManager가 소유한다. 여기에 숫자를 또 적으면 둘이 갈라진다.
        int gridRadius = 2;
        var unlockManager = FindFirstObjectByType<MapUnlockManager>();
        if (unlockManager != null) gridRadius = Mathf.Max(0, unlockManager.maxGridRadius);

        int halfCells = gridRadius * chunkSize + (chunkSize / 2) + Mathf.Max(0, seaBackdropMarginCells);

        bool built = seaBackdrop.Apply(waterTilemap, SpriteOf(waterTile), halfCells, fallbackSeaColor);

        // 못 만들었으면 렌더러를 끄면 안 된다. 바다가 통째로 사라진다.
        var seaRenderer = waterTilemap.GetComponent<TilemapRenderer>();
        if (seaRenderer != null) seaRenderer.enabled = !built;
    }

    /// <summary>타일에서 그림을 꺼낸다. 규칙 타일처럼 그림이 하나로 정해지지 않는 종류는 null.</summary>
    private static Sprite SpriteOf(TileBase tile)
    {
        var plain = tile as Tile;
        return plain != null ? plain.sprite : null;
    }

    // ───────────────────────── 일괄 생성 ─────────────────────────

    /// <summary>
    /// 청크를 연달아 여러 개 만들 때 감싼다. 타일맵 콜라이더를 껐다 켜서 재생성을 한 번으로 줄인다.
    ///
    /// TilemapCollider2D의 m_MaximumTileChangeCount가 1000이라, 그보다 큰 변경이 들어오면
    /// 증분 갱신을 포기하고 콜라이더 전체를 다시 만든다. 청크 하나가 4만 타일이므로 항상
    /// 전체 재생성이고, 세이브를 불러와 청크 여러 개를 열면 그걸 개수만큼 반복한다.
    ///
    /// 중첩해서 불러도 된다(UnlockChunk 안에서 또 열리는 경우).
    /// </summary>
    public void BeginBulk()
    {
        if (bulkDepth++ > 0) return;

        groundColliderWasEnabled = SetColliderEnabled(groundTilemap, false);
        waterColliderWasEnabled = SetColliderEnabled(waterTilemap, false);
    }

    public void EndBulk()
    {
        if (bulkDepth == 0) return;
        if (--bulkDepth > 0) return;

        if (groundColliderWasEnabled) SetColliderEnabled(groundTilemap, true);
        if (waterColliderWasEnabled) SetColliderEnabled(waterTilemap, true);
    }

    /// <summary>끄기 전에 켜져 있었는지 돌려준다. 원래 꺼둔 콜라이더를 대신 켜주면 안 된다.</summary>
    private static bool SetColliderEnabled(Tilemap map, bool enabled)
    {
        if (map == null) return false;

        var col = map.GetComponent<TilemapCollider2D>();
        if (col == null) return false;

        bool was = col.enabled;
        col.enabled = enabled;
        return was;
    }

    private void EnsureBuffers()
    {
        int cells = chunkSize * chunkSize;
        if (groundBuffer != null && bufferCells == cells) return;

        groundBuffer = new TileBase[cells];
        waterBuffer = new TileBase[cells];
        groundMask = new bool[cells];
        bandMask = new bool[cells];
        bufferCells = cells;
    }

    // 월드 좌표가 어느 청크에 속하는지. GenerateChunk가 쓰는 오프셋 규칙
    // (startX = coord.x * chunkSize - chunkSize/2)의 역변환이다.
    // chunkSize와 그 규칙을 이 클래스가 소유하므로 역변환도 여기 둔다
    // (다른 곳에서 직접 계산하면 같은 규칙이 두 벌로 갈라진다).
    public Vector2Int WorldToChunk(Vector2 worldPos)
    {
        float half = chunkSize / 2f;
        return new Vector2Int(
            Mathf.FloorToInt((worldPos.x + half) / chunkSize),
            Mathf.FloorToInt((worldPos.y + half) / chunkSize));
    }

    /// <summary>
    /// 청크를 완전히 만든다. 지형(물 포함) + 오브젝트. 구역 <b>해금</b>이 쓰는 길이다.
    /// </summary>
    public void GenerateChunk(Vector2Int chunkCoord)
    {
        if (generatedChunks.Contains(chunkCoord)) return;

        GenerateTerrain(chunkCoord);

        // 지형을 못 만들었다면(타일맵 미연결) 오브젝트도 뿌리지 않는다.
        // 이 검사가 없으면 집합에 안 들어간 채로 호출마다 나무가 겹쳐 쌓인다.
        if (!generatedChunks.Contains(chunkCoord)) return;

        if (chunkCoord == Vector2Int.zero && player != null)
        {
            player.position = Vector3.zero;
        }

        if (objectSpawner != null)
        {
            objectSpawner.SpawnObjectsInChunk(chunkCoord, chunkSize, seed);
        }
    }

    /// <summary>
    /// 이 칸이 땅인가. <b>타일을 만들지 않고 계산만 한다.</b>
    ///
    /// 지형 생성과 지도가 이 함수 하나를 공유한다. 지도가 따로 계산하면 실제 섬 모양과
    /// 조용히 어긋나고, 그건 눈으로 잡기 가장 어려운 종류의 버그다.
    ///
    /// 타일이 아직 없는 구역도 계산된다. InitMap이 잡아둔 offsetX/offsetY만 있으면 되므로,
    /// 지도는 생성되지 않은 섬의 모양까지 그릴 수 있다.
    /// </summary>
    public bool IsGroundAt(Vector2Int chunkCoord, int localX, int localY)
    {
        int worldX = (chunkCoord.x * chunkSize) - (chunkSize / 2) + localX;
        int worldY = (chunkCoord.y * chunkSize) - (chunkSize / 2) + localY;

        float noiseValue = Mathf.PerlinNoise(worldX * noiseScale + offsetX,
                                             worldY * noiseScale + offsetY);

        float centerOffset = chunkSize / 2f;
        float dx = localX - centerOffset;
        float dy = localY - centerOffset;

        float distanceToCenter;
        float baseRadius;

        if (chunkCoord == Vector2Int.zero)
        {
            distanceToCenter = Mathf.Sqrt(dx * dx + (dy * 1.5f) * (dy * 1.5f));
            baseRadius = startIslandRadius;
        }
        else
        {
            float wobble = (Mathf.PerlinNoise(worldX * 0.15f + offsetX,
                                              worldY * 0.15f + offsetY) - 0.5f) * shapeWobbleAmount;
            distanceToCenter = Mathf.Sqrt(dx * dx + dy * dy) + wobble;
            baseRadius = unlockedIslandRadius;
        }

        // 지정된 baseRadius 안쪽은 0, 구역 끝으로 갈수록 1이 되는 비율
        float falloff = Mathf.InverseLerp(baseRadius, (chunkSize / 2f) - 1f, distanceToCenter);

        // 반경 안쪽은 가산점(+1.0)을 주어 무조건 땅으로, 반경 밖은 페널티를 주어 바다로.
        return noiseValue + 1.0f - (falloff * islandEdgePenalty) > waterThreshold;
    }

    /// <summary>
    /// 청크의 <b>타일만</b> 만든다. 오브젝트(나무/돌)는 뿌리지 않는다.
    ///
    /// <see cref="GenerateChunk"/>만 부른다. private인 이유: 지형만 있고 오브젝트가 없는
    /// 중간 상태를 밖에서 만들 수 있으면, 바로 그 상태가 "사지 않았는데 올라설 수 있는 섬"이었다.
    ///
    /// 물은 해안선 둘레 띠로만 깐다(<see cref="FillWaterBand"/>). 바다 그림은 배경판이
    /// 그리므로 여기서 까는 물 타일은 충돌/설치 판정 전용이다.
    /// </summary>
    private void GenerateTerrain(Vector2Int chunkCoord)
    {
        if (generatedChunks.Contains(chunkCoord)) return;
        if (groundTilemap == null || waterTilemap == null) return;

        EnsureBuffers();

        int startX = (chunkCoord.x * chunkSize) - (chunkSize / 2);
        int startY = (chunkCoord.y * chunkSize) - (chunkSize / 2);

        for (int x = 0; x < chunkSize; x++)
        {
            for (int y = 0; y < chunkSize; y++)
            {
                bool isGround = IsGroundAt(chunkCoord, x, y);

                // SetTilesBlock의 인덱스 규칙: x가 가장 빠르게 돈다.
                int i = x + y * chunkSize;
                groundBuffer[i] = isGround ? groundTile : null;
                groundMask[i] = isGround;
            }
        }

        if (waterCollisionBandCells > 0) FillWaterBand(waterCollisionBandCells);
        else FillWaterEverywhere();

        // 셀마다 SetTile을 부르면 청크당 4만 번이다. 한 번에 넣는다.
        //
        // 주의: SetTilesBlock은 배열의 null 칸을 "비우기"로 쓴다. 청크끼리 영역이 겹치지
        // 않으므로 남의 타일을 지우지는 않는다. 띠 바깥의 물이 지워지는 것은 의도한 것이다.
        var bounds = new BoundsInt(startX, startY, 0, chunkSize, chunkSize, 1);

        groundTilemap.SetTilesBlock(bounds, groundBuffer);
        waterTilemap.SetTilesBlock(bounds, waterBuffer);
        generatedChunks.Add(chunkCoord);
    }

    // ───────────────────────── 물 띠 ─────────────────────────

    /// <summary>예전 방식. 청크의 물을 전부 채운다(띠 폭을 0 이하로 둔 경우).</summary>
    private void FillWaterEverywhere()
    {
        for (int i = 0; i < bufferCells; i++)
            waterBuffer[i] = groundMask[i] ? null : waterTile;
    }

    /// <summary>
    /// 해안선에서 radius 칸 안쪽의 물만 깐다. 나머지 바다는 배경판이 그린다.
    ///
    /// 바깥 바다에 콜라이더를 두지 않아도 되는 이유: 플레이어는 물 <b>첫 칸</b>에서 막히므로
    /// 그 너머 3만 칸은 아무도 닿을 수 없다. 닿을 수 없는 자리에 콜라이더를 깔 이유가 없다.
    ///
    /// 경계 땅 칸에서만 퍼뜨린다. 섬 안쪽 땅까지 퍼뜨려도 결과는 같지만
    /// (어떤 물 칸에서든 가장 가까운 땅은 항상 경계 칸이다) 섬 내부를 수백 번 덧칠하게 된다.
    /// 경계만 쓰면 청크당 약 100만 번이 약 17만 번으로 줄어든다.
    /// </summary>
    private void FillWaterBand(int radius)
    {
        System.Array.Clear(bandMask, 0, bufferCells);

        for (int y = 0; y < chunkSize; y++)
        {
            for (int x = 0; x < chunkSize; x++)
            {
                if (!groundMask[x + y * chunkSize]) continue;
                if (!IsCoast(x, y)) continue;

                int x0 = Mathf.Max(0, x - radius);
                int x1 = Mathf.Min(chunkSize - 1, x + radius);
                int y0 = Mathf.Max(0, y - radius);
                int y1 = Mathf.Min(chunkSize - 1, y + radius);

                for (int by = y0; by <= y1; by++)
                {
                    int row = by * chunkSize;
                    for (int bx = x0; bx <= x1; bx++) bandMask[row + bx] = true;
                }
            }
        }

        for (int i = 0; i < bufferCells; i++)
            waterBuffer[i] = (!groundMask[i] && bandMask[i]) ? waterTile : null;
    }

    /// <summary>네 이웃 중 하나라도 물이면 해안이다.</summary>
    private bool IsCoast(int x, int y)
    {
        return !IsGroundCell(x - 1, y) || !IsGroundCell(x + 1, y)
            || !IsGroundCell(x, y - 1) || !IsGroundCell(x, y + 1);
    }

    /// <summary>
    /// 청크 밖은 물로 본다. 섬은 구조적으로 청크 경계에 닿을 수 없어서
    /// (islandEdgePenalty가 2라 경계에서는 노이즈가 1을 넘어야 하는데 펄린 노이즈의 최대가 1이다)
    /// 이 단순화가 옆 청크의 땅을 놓치는 일은 없다.
    /// </summary>
    private bool IsGroundCell(int x, int y)
    {
        if (x < 0 || y < 0 || x >= chunkSize || y >= chunkSize) return false;
        return groundMask[x + y * chunkSize];
    }
}