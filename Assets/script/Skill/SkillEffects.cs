using UnityEngine;

/// <summary>
/// 스탯이 아닌 스킬 효과의 합계를 들고 있는 단일 창구.
///
/// 스탯 효과는 <see cref="PlayerStats"/>가 이미 "찍은 값 + 스킬 값"으로 합쳐주지만,
/// 경험치 배율이나 작물 성장 속도는 스탯이 아니라서 거기에 끼워 넣을 자리가 없다.
/// 그렇다고 각 시스템이 스킬 트리를 직접 뒤지게 하면 "해금됐는지" 판정이 여러 벌로 갈라진다.
/// 그래서 <see cref="SkillTreeManager"/>가 한 곳에서 계산해 여기로 밀어 넣고,
/// 각 시스템은 결과 숫자만 읽는다.
///
/// 더하기가 아니라 <b>덮어쓰기</b>다. 불러오기에서 합계를 0부터 다시 셀 때
/// 이전 값이 남아 보너스가 누적되는 일이 없다.
///
/// 읽는 쪽:
///   ExpMultiplier         PlayerMove.AddExp
///   CropGrowthMultiplier  landtiles.GrowCrop
///   CropYieldBonus        landtiles.HarvestCrop
/// </summary>
public static class SkillEffects
{
    /// <summary>경험치 획득 배율. 스킬이 없으면 1.</summary>
    public static float ExpMultiplier { get; private set; } = 1f;

    /// <summary>작물 성장 속도 배율. 스킬이 없으면 1. 성장 대기 시간을 이 값으로 나눈다.</summary>
    public static float CropGrowthMultiplier { get; private set; } = 1f;

    /// <summary>수확할 때 더해줄 개수. 스킬이 없으면 0.</summary>
    public static int CropYieldBonus { get; private set; }

    /// <summary>
    /// 합계를 통째로 설정한다. 퍼센트로 받아 배율로 바꿔 둔다 —
    /// 읽는 쪽이 매번 100으로 나누면 그 식이 소비처 수만큼 복사된다.
    ///
    /// 배율에 하한을 두는 이유: 음수 퍼센트가 들어와 배율이 0이나 음수가 되면
    /// 경험치가 영영 안 쌓이거나 성장 대기가 음수가 되어 멈춘다.
    /// </summary>
    public static void Set(float expPercent, float cropGrowthPercent, int cropYieldBonus)
    {
        ExpMultiplier = Mathf.Max(0.01f, 1f + expPercent / 100f);
        CropGrowthMultiplier = Mathf.Max(0.01f, 1f + cropGrowthPercent / 100f);
        CropYieldBonus = cropYieldBonus;
    }

    /// <summary>스킬 트리가 없는 상황(테스트 씬 등)에서 기본값으로 되돌린다.</summary>
    public static void Reset() => Set(0f, 0f, 0);
}
