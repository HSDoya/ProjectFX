using UnityEngine;
using UnityEditor;

// 보트 프리팹을 코드로 만든다.
//
// 아트가 있으면 꽂고, 없으면 SpriteRenderer를 비워 둔다. 비어 있으면 BoatController가
// 런타임에 PlaceholderSprite로 채운다. 아트의 유무에 따라 콜라이더 크기도 달라지는데,
// 플레이스홀더 쪽만 BoatController가 스케일을 footprint만큼 늘리기 때문이다.
//
// 파일 이름이 itemID와 같아야 한다. ItemDataBaker가
// Resources.Load<GameObject>("FurniturePrefabs/{itemID}") 로 찾는다.
public static class BoatPrefabGenerator
{
    private const string ItemID = "Boat";
    private const string Folder = "Assets/Resources/FurniturePrefabs";
    private const string SpritePath = "Assets/All_Asset/asset/New Folder/Woodboat.png";

    // 가로로 긴 배 비율. 플레이스홀더 스프라이트가 1x1이므로 스케일로 이 크기를 만든다.
    private static readonly Vector2 Footprint = new Vector2(2f, 1f);

    // 아트를 쓸 때의 선체 크기. 스프라이트의 임포트 설정(PPU 488, 피벗 0.5/0.1925)이
    // 선체를 가로 2유닛 / 세로 약 0.56유닛으로 만든다.
    private static readonly Vector2 HullSize = new Vector2(2f, 0.6f);

    [MenuItem("Tools/보트 프리팹 만들기", false, 60)]
    public static void Generate()
    {
        if (!EditorUIBuilder.EnsureFolder(Folder)) return;

        string path = $"{Folder}/{ItemID}.prefab";

        if (System.IO.File.Exists(path))
        {
            bool ok = EditorUtility.DisplayDialog(
                "보트 프리팹",
                $"이미 있습니다. 새로 만들면 손으로 꽂아둔 스프라이트나 수치가 사라집니다.\n\n{path}",
                "새로 만들기", "취소");
            if (!ok) return;
        }

        var root = new GameObject(ItemID);

        Sprite sprite = LoadBoatSprite();

        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;   // null이면 런타임에 플레이스홀더가 들어간다

        // 씬의 정렬: sea=1, lend=2, CropOverlay=3, Player=5.
        // 1로 두면 바닷물과 같은 순서라 물 밑에 그려져 보트가 아예 보이지 않는다.
        renderer.sortingOrder = 4;

        // 콜라이더는 "보이는 것"에 맞춘다. 이게 클릭 탑승 판정의 과녁이기도 하다.
        //  - 아트가 있으면 스케일이 1로 남으므로 선체 크기를 그대로 적는다.
        //  - 플레이스홀더면 BoatController가 스케일을 footprint만큼 늘리므로 1x1이어야 한다.
        // 트리거가 아니어야 보트 위에 다른 보트를 겹쳐 놓는 것이 막힌다
        // (PlacementValidator.IsBlockedByCollider가 트리거는 무시한다).
        var box = root.AddComponent<BoxCollider2D>();
        box.size = sprite != null ? HullSize : Vector2.one;
        box.isTrigger = false;

        var placeable = root.AddComponent<PlaceableFurniture>();
        placeable.footprintSize = Footprint;
        placeable.requiresWater = true;   // 물 위에만 진수할 수 있다

        var boat = root.AddComponent<BoatController>();
        boat.speed = 19f;                 // 바다 폭 약 45유닛 -> 약 2.4초

        var prefab = EditorUIBuilder.SaveAndDestroy(root, path);
        if (prefab == null)
        {
            Debug.LogError("[BoatPrefabGenerator] 프리팹 저장에 실패했습니다.");
            return;
        }

        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(prefab);

        Debug.Log($"<color=green>성공!</color> {path} 를 만들었습니다." +
                  (sprite != null ? $" (아트: {sprite.name})" : " (아트 없음 - 플레이스홀더로 동작합니다)") + "\n" +
                  "이어서 Tools/아이템 데이터 굽기(CSV -> SO) 와 Tools/레시피 데이터 굽기(CSV -> SO) 를 실행하세요.");
    }

    /// <summary>
    /// 시트에서 잘라낸 스프라이트를 꺼낸다.
    ///
    /// LoadAssetAtPath&lt;Sprite&gt;로는 못 가져온다. Multiple로 자른 시트의 주 애셋은
    /// Texture2D이고 스프라이트는 하위 애셋이라서, 전부 열어 첫 스프라이트를 집어야 한다.
    /// </summary>
    private static Sprite LoadBoatSprite()
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(SpritePath))
        {
            if (asset is Sprite found) return found;
        }
        return null;
    }
}
