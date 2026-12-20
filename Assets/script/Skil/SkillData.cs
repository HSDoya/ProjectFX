using UnityEngine;

public enum SkillCategory
{
    Experience,   // 경험치
    Combat,       // 전투
    Farming,      // 농사
    Development   // 발전 (테크트리/장비 등)
}

/// <summary>
/// 스킬이 해금될 때 주는 효과의 종류.
///
/// <b>읽는 시스템이 있는 것만 넣는다.</b> 소비처 없는 종류를 미리 만들어두면
/// CSV에는 값이 있는데 게임에서는 아무 일도 안 일어나는, 지금 스킬 20개가 빠져 있던
/// 바로 그 상태가 된다. 새 종류는 그 효과를 읽을 코드를 함께 붙일 때 추가한다.
/// </summary>
public enum SkillEffectType
{
    None,               // 효과 없음 (각 사분면의 진입점 스킬)
    StatBonus,          // bonusStat을 effectValue만큼. PlayerStats.Effective로 합산된다
    ExpGainPercent,     // 경험치 획득 +effectValue %
    CropGrowthPercent,  // 작물 성장 속도 +effectValue %
    CropYieldBonus      // 수확 개수 +effectValue 개
}

[CreateAssetMenu(fileName = "NewSkillData", menuName = "SkillTree/Skill Data")]
public class SkillData : ScriptableObject
{
    public string skillID;
    public string displayName;
    [TextArea]
    public string description;
    public SkillCategory category;
    public Sprite icon;

    [Header("Grid Position")]
    public int gridX;
    public int gridY;

    // 각 카테고리(사분면)의 진입점 스킬은 true - 게임 시작 시 포인트 소모 없이 자동 해금됨
    public bool unlockedByDefault;

    // ───────────────────────── 해금 효과 ─────────────────────────
    //
    // StatBonus는 스탯 포인트를 찍은 것과 같은 경로로 합산된다(PlayerStats.Effective).
    // 그 외 종류는 SkillEffects가 합계를 들고 있고, 각 시스템이 그걸 읽는다.
    // 합산 지점을 둘로 나눈 이유: 스탯은 이미 "찍은 값 + 스킬 값"이라는 한 벌의 계산식이
    // 있어서 거기에 얹는 게 맞고, 경험치 배율 같은 건 스탯이 아니라서 끼워 넣을 자리가 없다.
    [Header("해금 효과")]
    [Tooltip("효과 종류. None이면 아무 일도 하지 않는다(진입점 스킬 등).")]
    public SkillEffectType effectType = SkillEffectType.None;

    [Tooltip("StatBonus면 올려줄 포인트 수, ...Percent면 퍼센트, CropYieldBonus면 개수.")]
    public float effectValue = 0f;

    [Tooltip("effectType이 StatBonus일 때만 쓴다.")]
    public StatType bonusStat = StatType.STR;

    /// <summary>실제로 무언가 해주는 스킬인지. 종류만 정하고 값이 0이면 효과가 없다.</summary>
    public bool HasEffect => effectType != SkillEffectType.None && effectValue != 0f;
}
