using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 씬의 ObjectSpawner에 섬 프로필 3종을 채운다.
//
// 씬 YAML을 손으로 쓰지 않는 이유: islandProfiles는 리스트 안에 리스트가 들어가는
// 중첩 구조이고, 프리팹 참조는 {fileID, guid} 두 값이 모두 맞아야 한다. 이미 씬에
// 연결돼 있는 resourceRules의 프리팹을 그대로 집어 쓰는 쪽이 안전하다.
//
// 다시 돌려도 되게 만들었다. 수치를 조정하려면 이 파일의 표를 고치고 다시 실행한다.
public static class IslandProfileGenerator
{
    // 프로필 구성. 열 순서는 아래 RuleOrder와 같다.
    //
    // 합계를 60으로 맞춰 두었다(지금 씬의 15x4와 동일). 섬마다 자원의 "총량"이 아니라
    // "종류 비율"만 달라지게 하려는 것이다. 총량까지 다르면 좋은 섬/나쁜 섬이 되어버려
    // 고르는 재미가 아니라 정답 찾기가 된다.
    private static readonly string[] RuleOrder = { "tree", "tree2", "Rock1", "Rock2" };

    private static readonly ProfileSpec[] Specs =
    {
        //                이름            tree tree2 Rock1 Rock2
        new ProfileSpec("Forest",       22,  22,   12,    4),   // Wood 중심
        new ProfileSpec("Quarry",        8,   8,   36,    8),   // CutRock 중심
        new ProfileSpec("Gold Mine",     8,   8,   10,   34),   // Rock2만 Gold를 떨어뜨린다
    };

    private struct ProfileSpec
    {
        public readonly string Name;
        public readonly int[] Counts;

        public ProfileSpec(string name, params int[] counts)
        {
            Name = name;
            Counts = counts;
        }
    }

    [MenuItem("Tools/섬 프로필 채우기", false, 61)]
    public static void Fill()
    {
        var spawner = Object.FindFirstObjectByType<ObjectSpawner>(FindObjectsInactive.Include);
        if (spawner == null)
        {
            EditorUtility.DisplayDialog("섬 프로필",
                "씬에서 ObjectSpawner를 찾지 못했습니다. Main 씬을 열고 다시 실행하세요.", "확인");
            return;
        }

        // 이미 연결된 프리팹을 규칙 이름으로 찾아 쓴다.
        var prefabsByName = new Dictionary<string, GameObject[]>();
        if (spawner.resourceRules != null)
        {
            foreach (var rule in spawner.resourceRules)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.ruleName)) continue;
                prefabsByName[rule.ruleName.Trim().ToLowerInvariant()] = rule.prefabs;
            }
        }

        var missing = new List<string>();
        foreach (var name in RuleOrder)
        {
            if (!prefabsByName.TryGetValue(name.ToLowerInvariant(), out var prefabs)
                || prefabs == null || prefabs.Length == 0)
            {
                missing.Add(name);
            }
        }

        if (missing.Count > 0)
        {
            // 조용히 빈 규칙을 만들면 그 섬에는 아무것도 안 생기고, 원인을 찾기 어렵다.
            EditorUtility.DisplayDialog("섬 프로필",
                "ObjectSpawner.resourceRules에서 다음 규칙의 프리팹을 찾지 못했습니다:\n\n  "
                + string.Join(", ", missing)
                + "\n\n규칙 이름이 바뀌었다면 IslandProfileGenerator.RuleOrder도 맞춰야 합니다.",
                "확인");
            return;
        }

        if (spawner.islandProfiles != null && spawner.islandProfiles.Count > 0)
        {
            bool ok = EditorUtility.DisplayDialog("섬 프로필",
                $"이미 프로필 {spawner.islandProfiles.Count}개가 있습니다. 새로 만들면 지금 값이 사라집니다.",
                "새로 만들기", "취소");
            if (!ok) return;
        }

        Undo.RecordObject(spawner, "섬 프로필 채우기");

        var profiles = new List<ObjectSpawner.IslandProfile>(Specs.Length);

        foreach (var spec in Specs)
        {
            var profile = new ObjectSpawner.IslandProfile
            {
                profileName = spec.Name,
                rules = new List<ObjectSpawner.StaticResourceRule>(RuleOrder.Length)
            };

            for (int i = 0; i < RuleOrder.Length; i++)
            {
                profile.rules.Add(new ObjectSpawner.StaticResourceRule
                {
                    ruleName = RuleOrder[i],
                    prefabs = prefabsByName[RuleOrder[i].ToLowerInvariant()],
                    spawnCount = spec.Counts[i],
                });
            }

            profiles.Add(profile);
        }

        spawner.islandProfiles = profiles;
        spawner.homeProfileIndex = 0;   // 시작 섬은 Forest

        EditorUtility.SetDirty(spawner);
        EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        Selection.activeGameObject = spawner.gameObject;

        var summary = new System.Text.StringBuilder();
        foreach (var spec in Specs)
        {
            int total = 0;
            foreach (int c in spec.Counts) total += c;
            summary.Append($"\n  {spec.Name,-10} {string.Join(" / ", spec.Counts)}  (합계 {total})");
        }

        Debug.Log($"<color=green>성공!</color> 섬 프로필 {profiles.Count}개를 채웠습니다. "
                  + $"순서: {string.Join(" / ", RuleOrder)}{summary}\n"
                  + "시작 섬(0,0)은 Forest 고정입니다. Ctrl+S로 씬을 저장하세요.");
    }
}
