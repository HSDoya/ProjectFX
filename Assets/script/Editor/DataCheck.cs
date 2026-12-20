using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 데이터 에셋을 한 번에 점검한다. <c>Tools > 데이터 점검</c>.
///
/// 눈으로 보는 점검을 대신하려고 만들었다. 지금까지 조용히 넘어간 것들이
/// 하나같이 "코드는 맞는데 데이터가 비어 있는" 종류였다 —
/// 스킬 20개가 전부 효과 0이라 스킬 트리가 아무 일도 안 하던 것처럼.
///
/// 고치지는 않는다. 어디가 비었는지만 알려준다. 자동으로 채우면
/// 무엇이 의도된 공백이고 무엇이 실수인지 구분할 수 없게 된다.
/// </summary>
public static class DataCheck
{
    private const string FurniturePrefabFolder = "Assets/Resources/FurniturePrefabs";

    private static List<string> problems;
    private static int checkedCount;

    [MenuItem("Tools/데이터 점검", false, 1)]
    public static void Run()
    {
        problems = new List<string>();
        checkedCount = 0;

        var report = new StringBuilder();
        report.AppendLine("<b>데이터 점검</b>");

        report.AppendLine(CheckItems());
        report.AppendLine(CheckRecipes());
        report.AppendLine(CheckSkills());
        report.AppendLine(CheckFurniturePrefabs());

        report.AppendLine();
        if (problems.Count == 0)
            report.AppendLine($"<color=green>문제 없음</color> — 항목 {checkedCount}개를 확인했습니다.");
        else
            report.AppendLine($"<color=orange>문제 {problems.Count}건</color> / 항목 {checkedCount}개. 아래 경고를 보세요.");

        Debug.Log(report.ToString());
    }

    // 경고는 한 건씩 따로 남긴다. 콘솔에서 클릭하면 해당 에셋으로 바로 갈 수 있다.
    private static void Problem(string message, Object context = null)
    {
        problems.Add(message);
        Debug.LogWarning($"[데이터 점검] {message}", context);
    }

    /// <summary>타입으로 에셋을 하나 찾는다. 여러 개면 알려준다 — 어느 쪽이 쓰이는지 알 수 없게 된다.</summary>
    private static T FindSingle<T>() where T : ScriptableObject
    {
        string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
        if (guids.Length == 0) return null;

        if (guids.Length > 1)
        {
            var paths = new List<string>();
            foreach (var g in guids) paths.Add(AssetDatabase.GUIDToAssetPath(g));
            Problem($"{typeof(T).Name}이 {guids.Length}개입니다. 어느 것이 쓰이는지 알 수 없습니다:\n  "
                    + string.Join("\n  ", paths));
        }

        return AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }

    // ───────────────────────── 아이템 ─────────────────────────

    private static string CheckItems()
    {
        var db = FindSingle<ItemDatabaseSO>();
        if (db == null) { Problem("ItemDatabaseSO를 찾을 수 없습니다."); return "아이템   : DB 없음"; }

        var seen = new HashSet<string>();
        int placeable = 0;

        for (int i = 0; i < db.allItems.Count; i++)
        {
            var item = db.allItems[i];
            if (item == null) { Problem($"ItemDatabase의 {i}번 항목이 비어 있습니다.", db); continue; }

            checkedCount++;

            if (string.IsNullOrEmpty(item.itemID)) { Problem($"'{item.name}'의 itemID가 비어 있습니다.", item); continue; }
            if (!seen.Add(item.itemID)) Problem($"itemID '{item.itemID}'가 중복입니다.", item);
            if (item.name != item.itemID)
                Problem($"'{item.itemID}'의 파일 이름이 '{item.name}'입니다. 굽기가 다른 파일을 만들 수 있습니다.", item);

            if (item.icon == null) Problem($"'{item.itemID}'에 아이콘이 없습니다.", item);

            bool needsPrefab = item.itemType == ItemType.Furniture || item.itemType == ItemType.Blueprint;
            if (!needsPrefab) continue;

            placeable++;
            if (item.placedPrefab == null)
            {
                Problem($"설치물 '{item.itemID}'에 placedPrefab이 없습니다. 설치가 아예 안 됩니다.", item);
                continue;
            }

            // PlaceableFurniture가 없으면 설치는 되지만 회수도 저장도 안 된다
            // (PlayerMove와 PlacedObjects가 이 컴포넌트를 표식으로 쓴다).
            if (item.placedPrefab.GetComponent<PlaceableFurniture>() == null)
                Problem($"'{item.itemID}'의 프리팹에 PlaceableFurniture가 없습니다. " +
                        "설치해도 회수되지 않고 세이브에도 안 담깁니다.", item.placedPrefab);
        }

        return $"아이템   : {db.allItems.Count}개 (설치물 {placeable}개)";
    }

    // ───────────────────────── 레시피 ─────────────────────────

    private static string CheckRecipes()
    {
        var db = FindSingle<RecipeDatabaseSO>();
        if (db == null) { Problem("RecipeDatabaseSO를 찾을 수 없습니다."); return "레시피   : DB 없음"; }

        var itemDb = FindSingle<ItemDatabaseSO>();
        var knownItems = new HashSet<string>();
        if (itemDb != null)
            foreach (var it in itemDb.allItems)
                if (it != null && !string.IsNullOrEmpty(it.itemID)) knownItems.Add(it.itemID);

        var seen = new HashSet<string>();

        for (int i = 0; i < db.allRecipes.Count; i++)
        {
            var recipe = db.allRecipes[i];
            if (recipe == null) { Problem($"RecipeDatabase의 {i}번 항목이 비어 있습니다.", db); continue; }

            checkedCount++;

            if (string.IsNullOrEmpty(recipe.recipeID)) { Problem($"'{recipe.name}'의 recipeID가 비어 있습니다.", recipe); continue; }
            if (!seen.Add(recipe.recipeID)) Problem($"recipeID '{recipe.recipeID}'가 중복입니다.", recipe);

            if (recipe.resultItem == null)
                Problem($"'{recipe.recipeID}'의 결과 아이템이 비어 있습니다. 만들어도 아무것도 안 나옵니다.", recipe);
            else if (knownItems.Count > 0 && !knownItems.Contains(recipe.resultItem.itemID))
                Problem($"'{recipe.recipeID}'의 결과 '{recipe.resultItem.itemID}'가 아이템 DB에 없습니다.", recipe);

            if (recipe.resultAmount <= 0)
                Problem($"'{recipe.recipeID}'의 결과 개수가 {recipe.resultAmount}입니다.", recipe);

            if (recipe.ingredients == null || recipe.ingredients.Count == 0)
            {
                Problem($"'{recipe.recipeID}'에 재료가 없습니다. 비용 없이 만들어집니다.", recipe);
                continue;
            }

            foreach (var ing in recipe.ingredients)
            {
                if (ing == null || ing.item == null)
                {
                    Problem($"'{recipe.recipeID}'의 재료 하나가 비어 있습니다. 그 재료는 검사되지 않습니다.", recipe);
                    continue;
                }

                if (ing.amount <= 0)
                    Problem($"'{recipe.recipeID}'의 재료 '{ing.item.itemID}' 개수가 {ing.amount}입니다.", recipe);

                if (knownItems.Count > 0 && !knownItems.Contains(ing.item.itemID))
                    Problem($"'{recipe.recipeID}'의 재료 '{ing.item.itemID}'가 아이템 DB에 없습니다.", recipe);
            }
        }

        return $"레시피   : {db.allRecipes.Count}개";
    }

    // ───────────────────────── 스킬 ─────────────────────────

    private static string CheckSkills()
    {
        var db = FindSingle<SkillDatabaseSO>();
        if (db == null) { Problem("SkillDatabaseSO를 찾을 수 없습니다."); return "스킬     : DB 없음"; }

        var seen = new HashSet<string>();
        var cells = new Dictionary<Vector2Int, string>();
        int noEffect = 0;

        for (int i = 0; i < db.allSkills.Count; i++)
        {
            var skill = db.allSkills[i];
            if (skill == null) { Problem($"SkillDatabase의 {i}번 항목이 비어 있습니다.", db); continue; }

            checkedCount++;

            if (string.IsNullOrEmpty(skill.skillID)) { Problem($"'{skill.name}'의 skillID가 비어 있습니다.", skill); continue; }
            if (!seen.Add(skill.skillID)) Problem($"skillID '{skill.skillID}'가 중복입니다.", skill);

            var cell = new Vector2Int(skill.gridX, skill.gridY);
            if (cells.TryGetValue(cell, out string owner))
                Problem($"'{skill.skillID}'가 '{owner}'와 같은 칸 ({cell.x}, {cell.y})을 씁니다. 트리에서 하나가 가려집니다.", skill);
            else
                cells[cell] = skill.skillID;

            // 진입점 스킬은 효과가 없어도 된다. 나머지는 찍어도 아무 일이 없다는 뜻이다.
            if (!skill.HasEffect && !skill.unlockedByDefault)
            {
                noEffect++;
                string why = skill.effectType == SkillEffectType.None
                    ? "effectType이 None입니다"
                    : $"effectType은 {skill.effectType}인데 effectValue가 0입니다";
                Problem($"'{skill.skillID}'({skill.displayName})의 {why}. 찍어도 효과가 없습니다.", skill);
            }
        }

        return $"스킬     : {db.allSkills.Count}개 (효과 없음 {noEffect}개)";
    }

    // ───────────────────────── 설치물 프리팹 ─────────────────────────

    private static string CheckFurniturePrefabs()
    {
        if (!AssetDatabase.IsValidFolder(FurniturePrefabFolder))
            return $"설치물   : 폴더 없음 ({FurniturePrefabFolder})";

        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { FurniturePrefabFolder });

        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            checkedCount++;

            if (prefab.GetComponent<PlaceableFurniture>() == null)
                Problem($"'{prefab.name}' 프리팹에 PlaceableFurniture가 없습니다.", prefab);

            // ItemDataBaker가 파일 이름으로 찾는다. 이름이 itemID와 다르면 연결되지 않는다.
            string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (Resources.Load<GameObject>($"FurniturePrefabs/{fileName}") == null)
                Problem($"'{fileName}' 프리팹을 Resources에서 불러올 수 없습니다. 경로를 확인하세요.", prefab);
        }

        return $"설치물   : 프리팹 {guids.Length}개";
    }
}
