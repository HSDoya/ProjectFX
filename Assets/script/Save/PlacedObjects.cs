using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 플레이어가 월드에 설치한 가구/건물의 저장과 복원.
///
/// 별도 레지스트리를 두지 않는다. PlaceableFurniture가 이미 "플레이어가 설치한 것"의
/// 표식이므로 그것을 찾아 쓴다. 목록을 또 만들면 파괴·회수 시점마다 동기화해야 하고,
/// 한 번 어긋나면 유령 항목이 저장된다.
///
/// 씬에 미리 놓아둔 가구는 저장하지 않는다. sourceItem이 비어 있는 것이 그 표시다
/// (설치할 때 런타임에만 채워지는 값이다). 씬과 함께 다시 불려오므로 저장할 필요가 없고,
/// 저장하면 불러올 때 같은 자리에 두 벌이 된다.
///
/// 집 안 가구는 다른 시스템(InternalCode.placedFurnitures)이 격자 칸 단위로 들고 있어서
/// 여기서 다루지 않는다. 그래도 sceneName을 함께 담는 이유는, 그쪽을 나중에 붙일 때
/// 스키마를 바꾸지 않아도 되게 하려는 것이다.
/// </summary>
public static class PlacedObjects
{
    private static string CurrentScene => SceneManager.GetActiveScene().name;

    private static PlaceableFurniture[] FindAll()
        => Object.FindObjectsByType<PlaceableFurniture>(FindObjectsInactive.Include,
                                                        FindObjectsSortMode.None);

    // ───────────────────────── 모으기 ─────────────────────────

    public static PlacedSave[] Capture()
    {
        string scene = CurrentScene;
        var list = new List<PlacedSave>();

        foreach (var placeable in FindAll())
        {
            // 씬에 미리 놓인 가구는 건너뛴다.
            if (placeable == null || placeable.sourceItem == null) continue;

            Vector3 p = placeable.transform.position;
            var entry = new PlacedSave
            {
                sceneName = scene,
                itemID = placeable.sourceItem.itemID,
                x = p.x,
                y = p.y
            };

            var site = placeable.GetComponent<BuildingSite>();
            if (site != null)
            {
                entry.hasSite = true;
                entry.siteComplete = site.IsComplete;
                site.CaptureDeposits(out entry.depositedIDs, out entry.depositedCounts);
            }

            list.Add(entry);
        }

        return list.ToArray();
    }

    /// <summary>
    /// 다른 씬에서 저장된 항목은 그대로 두고 현재 씬 항목만 교체한다.
    ///
    /// 집에서 저장했다고 농장에 지어둔 건물이 사라지면 안 된다. 지금 씬에서 모은 것만
    /// 신뢰할 수 있으므로, 나머지는 이전 세이브의 값을 물려받는다.
    /// </summary>
    public static PlacedSave[] Merge(PlacedSave[] previous, PlacedSave[] current)
    {
        string scene = CurrentScene;
        var merged = new List<PlacedSave>();

        if (previous != null)
        {
            foreach (var entry in previous)
                if (entry != null && entry.sceneName != scene) merged.Add(entry);
        }

        if (current != null) merged.AddRange(current);
        return merged.ToArray();
    }

    // ───────────────────────── 되돌리기 ─────────────────────────

    public static void Apply(PlacedSave[] saved)
    {
        ClearPlayerPlaced();

        if (saved == null) return;

        var manager = ItemDataManager.instance;
        if (manager == null)
        {
            Debug.LogError("[Save] ItemDataManager가 없어 설치물을 되살릴 수 없습니다.");
            return;
        }

        string scene = CurrentScene;
        int restored = 0;

        foreach (var entry in saved)
        {
            if (entry == null || entry.sceneName != scene) continue;

            ItemData data = manager.GetItemDataByID(entry.itemID);
            if (data == null || data.placedPrefab == null)
            {
                // 아이템이 데이터베이스에서 사라졌거나 프리팹 연결이 끊긴 경우.
                // 세이브를 통째로 버리는 것보다 그 하나만 빼는 게 낫다.
                GameLog.LogWarning($"[Save] 설치물 '{entry.itemID}'을 되살리지 못했습니다.");
                continue;
            }

            var pos = new Vector3(entry.x, entry.y, 0f);
            GameObject obj = Object.Instantiate(data.placedPrefab, pos, Quaternion.identity);

            // 회수했을 때 무엇으로 돌려줄지. 설치 경로(PlayerMove)와 같은 처리다.
            var placeable = obj.GetComponent<PlaceableFurniture>();
            if (placeable != null) placeable.sourceItem = data;

            var site = obj.GetComponent<BuildingSite>();
            if (site != null)
            {
                // 설치할 때와 같은 순서를 지킨다. FitTo가 외형과 콜라이더를 footprint에 맞춘다.
                if (placeable != null) site.FitTo(placeable.footprintSize);
                site.RestoreState(entry.depositedIDs, entry.depositedCounts, entry.siteComplete);
            }

            restored++;
        }

        if (restored > 0) GameLog.Log($"[Save] 설치물 {restored}개를 되살렸습니다.");
    }

    /// <summary>
    /// 플레이어가 설치한 것만 치운다.
    ///
    /// 같은 세션에서 불러올 때 이걸 안 하면 같은 자리에 두 벌이 쌓인다.
    /// 씬에 미리 놓인 가구(sourceItem 없음)는 남겨야 한다 — 그건 세이브가 모르는 물건이다.
    /// </summary>
    private static void ClearPlayerPlaced()
    {
        foreach (var placeable in FindAll())
        {
            if (placeable == null || placeable.sourceItem == null) continue;
            Object.Destroy(placeable.gameObject);
        }
    }
}
