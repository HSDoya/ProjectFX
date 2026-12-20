using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// SkillDatabase.csv -> SkillData 에셋 + SkillDatabaseSO.
///
/// 아이템/레시피와 같은 방식으로 맞췄다. 스킬 수치는 20개를 인스펙터에서 하나씩 고치는 것보다
/// 표 한 장에서 보는 편이 균형을 잡기 쉽고, 어떤 스킬이 비어 있는지도 한눈에 보인다.
///
/// 굽는 위치가 Resources가 아니라 기존 폴더(All_Asset/.../SkillDataAssets)인 이유:
/// SkillDatabaseSO가 에셋 참조로 들고 있어서 경로를 옮기면 참조가 전부 끊긴다.
/// </summary>
public static class SkillDataBaker
{
    private const string BakerName = "SkillDataBaker";
    private const string CsvResourceName = "SkillDatabase";
    private const string AssetFolder = "Assets/All_Asset/asset/skill/SkillDataAssets";
    private const string DatabasePath = "Assets/All_Asset/asset/skill/SkillDatabase.asset";

    private static readonly string[] RequiredColumns =
    {
        "skillID", "Name", "Description", "category",
        "gridX", "gridY", "unlockedByDefault", "effectType", "bonusStat", "effectValue"
    };

    [MenuItem("Tools/스킬 데이터 굽기(CSV -> SO)", false, 3)]
    public static void Bake()
    {
        TextAsset csv = Resources.Load<TextAsset>(CsvResourceName);
        if (csv == null)
        {
            Debug.LogError($"[{BakerName}] Resources/{CsvResourceName}.csv 를 찾을 수 없습니다.");
            return;
        }

        string[] lines = csv.text.Split('\n');
        if (lines.Length < 2)
        {
            Debug.LogError($"[{BakerName}] CSV에 데이터 줄이 없습니다.");
            return;
        }

        var colIndex = CsvBakeUtils.ParseHeader(lines[0]);
        if (!CsvBakeUtils.HasRequiredColumns(colIndex, RequiredColumns, BakerName)) return;

        if (!AssetDatabase.IsValidFolder(AssetFolder))
        {
            Debug.LogError($"[{BakerName}] 폴더가 없습니다: {AssetFolder}");
            return;
        }

        var baked = new List<SkillData>();
        var seenIds = new HashSet<string>();
        var seenCells = new Dictionary<Vector2Int, string>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;

            string[] cols = lines[i].Split(',');
            if (cols.Length < colIndex.Count)
            {
                Debug.LogWarning($"[{BakerName}] CSV {i + 1}번째 줄의 컬럼 수가 부족합니다 " +
                                 $"(필요 {colIndex.Count}개, 실제 {cols.Length}개). 건너뜁니다.");
                continue;
            }

            string Col(string name) => cols[colIndex[name]].Trim();

            string skillID = Col("skillID");
            if (string.IsNullOrEmpty(skillID))
            {
                Debug.LogWarning($"[{BakerName}] CSV {i + 1}번째 줄의 skillID가 비어 있어 건너뜁니다.");
                continue;
            }

            // 중복 ID는 같은 .asset을 덮어써서 먼저 구운 것을 조용히 지운다.
            if (!seenIds.Add(skillID))
            {
                Debug.LogWarning($"[{BakerName}] 중복된 skillID '{skillID}' (CSV {i + 1}번째 줄)를 건너뜁니다.");
                continue;
            }

            var skill = CsvBakeUtils.GetOrCreateAsset<SkillData>($"{AssetFolder}/{skillID}.asset");

            skill.skillID = skillID;
            skill.displayName = Col("Name");
            skill.description = Col("Description");
            skill.category = CsvBakeUtils.ParseEnumOrWarn<SkillCategory>(
                Col("category"), skillID, "category", i + 1, BakerName);
            skill.gridX = CsvBakeUtils.ParseIntOrWarn(Col("gridX"), skillID, "gridX", i + 1, BakerName);
            skill.gridY = CsvBakeUtils.ParseIntOrWarn(Col("gridY"), skillID, "gridY", i + 1, BakerName);
            skill.unlockedByDefault = Col("unlockedByDefault").ToLower() == "true";
            skill.effectType = CsvBakeUtils.ParseEnumOrWarn<SkillEffectType>(
                Col("effectType"), skillID, "effectType", i + 1, BakerName);
            skill.bonusStat = CsvBakeUtils.ParseEnumOrWarn<StatType>(
                Col("bonusStat"), skillID, "bonusStat", i + 1, BakerName);
            skill.effectValue = CsvBakeUtils.ParseFloatOrWarn(
                Col("effectValue"), skillID, "effectValue", i + 1, BakerName);

            // 아이콘은 찾았을 때만 덮어쓴다. 없을 때 null을 넣으면 손으로 꽂아둔 아이콘이 사라진다.
            var icon = Resources.Load<Sprite>($"icon/skill/{skillID}");
            if (icon != null) skill.icon = icon;

            // 같은 칸에 두 스킬이 있으면 트리에서 하나가 다른 하나를 덮는다.
            var cell = new Vector2Int(skill.gridX, skill.gridY);
            if (seenCells.TryGetValue(cell, out string owner))
                Debug.LogWarning($"[{BakerName}] '{skillID}'가 '{owner}'와 같은 칸 ({cell.x}, {cell.y})을 쓰고 있습니다.");
            else
                seenCells[cell] = skillID;

            EditorUtility.SetDirty(skill);
            baked.Add(skill);
        }

        var database = CsvBakeUtils.GetOrCreateAsset<SkillDatabaseSO>(DatabasePath);
        database.allSkills = baked;
        EditorUtility.SetDirty(database);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int withEffect = 0;
        foreach (var s in baked) if (s.HasEffect) withEffect++;

        Debug.Log($"<color=green>성공!</color> 스킬 {baked.Count}개를 구웠습니다. " +
                  $"효과가 있는 스킬 {withEffect}개 / 효과 없음 {baked.Count - withEffect}개.");
    }
}
