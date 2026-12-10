using UnityEngine;

public enum BattleSkillDelivery
{
    Melee = 0,
    Fireball = 1,
    Lightning = 2,
    SelfBuff = 3,
    AllyHeal = 4,
    EarthFury = 5
}

[System.Serializable]
public struct SkillTimingBeat
{
    [Min(.1f), Tooltip("바늘이 원을 한 바퀴 도는 시간(초)")]
    public float secondsPerTurn;
    [Range(0f, 360f), Tooltip("12시에서 시계 방향으로 잰 성공 구간의 시작 각도")]
    public float startDegrees;
    [Range(8f, 360f), Tooltip("성공 구간의 각도 너비")]
    public float sweepDegrees;
    [Tooltip("켜면 바늘이 반시계 방향으로 돕니다.")]
    public bool counterclockwise;
}

/// <summary>
/// 캐릭터가 배울 수 있는 전투 스킬 하나. 실제 장착 슬롯은 GameManager에서 관리합니다.
/// </summary>
[System.Serializable]
public class BattleSkill
{
    public const int SlotsPerPage = 3;
    public const int PageCount = 2;
    public const int SlotCount = SlotsPerPage * PageCount;
    [Tooltip("안내 문구에 표시되는 이름")]
    public string displayName = "스킬";
    [Min(0), Tooltip("사용에 필요한 AP")]
    public int apCost = 2;
    [Min(1), Tooltip("이 스킬을 장착할 수 있게 되는 파티 레벨")]
    public int requiredLevel = 1;

    public bool IsUnlockedAtLevel(int level) => level >= requiredLevel;
    [Tooltip("데미지 = 공격력 × 이 값")]
    public float damageMultiplier = 2f;

    [Header("완벽 타이밍 및 특수 효과")]
    [Min(1f), Tooltip("스킬 바를 전부 적중했을 때 적용할 데미지 배율 (1이면 추가 데미지 없음)")]
    public float perfectDamageMultiplier = 1f;
    [Min(0f), Tooltip("적이 감전 상태일 때 대신 적용할 데미지 배율 (0이면 기본 damageMultiplier 사용)")]
    public float shockedDamageMultiplier;
    [Min(0), Tooltip("전부 적중 시 추가로 회복하는 AP")]
    public int perfectApGain;
    [Min(0), Tooltip("화염 스킬 기본 화상 턴 수")]
    public int baseBurnTurns = 3;
    [Min(0), Tooltip("화염 스킬 전부 적중 시 적용할 화상 턴 수 (0이면 기본 턴 수 유지)")]
    public int perfectBurnTurns;
    [Range(0f, 1f), Tooltip("화상 턴마다 입히는 스킬 피해 비율 (0.10 = 10%)")]
    public float burnDamageRatio = 0.10f;
    [Min(0), Tooltip("번개 스킬 감전 지속 턴 수")]
    public int baseShockTurns = 3;
    [Tooltip("켜면 전부 적중 시 적에게 출혈 디버프를 부여합니다.")]
    public bool applyBleedOnPerfect;
    [Min(0), Tooltip("출혈 지속 턴 수")]
    public int bleedTurns = 3;
    [Range(0f, 1f), Tooltip("출혈 동안 적 방어력 감소 비율 (0.05 = 5% 감소)")]
    public float bleedDefenseReduction = 0f;
    [Range(0f, 1f), Tooltip("출혈 동안 적 턴마다 입히는 최대체력 비례 데미지 비율 (0.02 = 2%)")]
    public float bleedMaxHpDamageRatio = 0.02f;

    [Header("버프 / 회복 / 혼란 효과")]
    [Range(0f, 3f), Tooltip("자신 공격력 상승 비율 (0.3 = 30%)")]
    public float powerBuffRatio;
    [Min(0), Tooltip("기본 공격력 상승 턴 수")]
    public int powerBuffTurns;
    [Range(0f, 3f), Tooltip("전부 적중 시 공격력 상승 비율 (0.5 = 50%)")]
    public float perfectPowerBuffRatio;
    [Min(0), Tooltip("전부 적중 시 공격력 상승 턴 수")]
    public int perfectPowerBuffTurns;
    [Min(0), Tooltip("지속 회복 턴 수")]
    public int healTurns;
    [Range(0f, 1f), Tooltip("매 턴 최대체력 비례 회복 비율 (0.1 = 10%)")]
    public float healMaxHpRatio;
    [Range(0f, 1f), Tooltip("전부 적중 시 매 턴 최대체력 비례 회복 비율 (0.25 = 25%)")]
    public float perfectHealMaxHpRatio;
    [Tooltip("켜면 전부 적중 시 적에게 혼란 상태를 부여합니다.")]
    public bool applyConfusionOnPerfect;
    [Min(0), Tooltip("혼란 지속 턴 수 (행동 턴 시 50% 확률로 행동 불능)")]
    public int confusionTurns = 3;

    public string GetPerfectBonusText()
    {
        bool hasDamage = perfectDamageMultiplier > 1.001f;
        string damageText = hasDamage ? $"스킬 피해 {perfectDamageMultiplier:0.##}배" : string.Empty;

        if (delivery == BattleSkillDelivery.SelfBuff && perfectPowerBuffTurns > 0)
            return $"공격력 +{Mathf.RoundToInt(perfectPowerBuffRatio * 100f)}% ({perfectPowerBuffTurns}턴)";
        if (delivery == BattleSkillDelivery.AllyHeal && healTurns > 0)
            return $"최대체력 {Mathf.RoundToInt(perfectHealMaxHpRatio * 100f)}% 회복 ({healTurns}턴)";
        if (perfectApGain > 0)
            return hasDamage ? $"{damageText} · AP +{perfectApGain}" : $"AP +{perfectApGain} 회복";
        if (applyConfusionOnPerfect && confusionTurns > 0)
            return hasDamage ? $"{damageText} · 혼란({confusionTurns}턴)" : $"혼란({confusionTurns}턴)";
        if (applyBleedOnPerfect && bleedTurns > 0)
            return hasDamage ? $"피해 {perfectDamageMultiplier:0.##}배 · 출혈({bleedTurns}턴)" : $"출혈({bleedTurns}턴)";
        if (delivery == BattleSkillDelivery.Fireball && perfectBurnTurns > 0)
            return hasDamage ? $"{damageText} · 화상 {perfectBurnTurns}턴" : $"화상 {perfectBurnTurns}턴 강화";
        return hasDamage ? damageText : "완벽 적중!";
    }

    public string GetSummaryLabel(float power, float perfect = 1f)
    {
        if (delivery == BattleSkillDelivery.SelfBuff)
            return $"공격력 +{Mathf.RoundToInt(powerBuffRatio * 100f)}% ({powerBuffTurns}턴)";
        if (delivery == BattleSkillDelivery.AllyHeal)
            return $"최대체력 {Mathf.RoundToInt(healMaxHpRatio * 100f)}% 회복 ({healTurns}턴)";
        int baseDmg = BattleDamage.BaseDamage(power, damageMultiplier * perfect);
        return $"기본 피해 {baseDmg}";
    }

    public string GetDetailedDescription(float power)
    {
        string baseLine;
        int pct = Mathf.RoundToInt(damageMultiplier * 100f);
        int baseDmg = BattleDamage.BaseDamage(power, damageMultiplier);

        switch (delivery)
        {
            case BattleSkillDelivery.SelfBuff:
                baseLine = $"자신의 공격력을 {powerBuffTurns}턴간 {Mathf.RoundToInt(powerBuffRatio * 100f)}% 상승시킵니다.";
                break;
            case BattleSkillDelivery.AllyHeal:
                baseLine = $"선택한 아군의 체력을 {healTurns}턴간 매 턴 최대체력의 {Mathf.RoundToInt(healMaxHpRatio * 100f)}% 회복시킵니다.";
                break;
            case BattleSkillDelivery.Fireball:
                baseLine = $"대상에게 공격력 {pct}% 피해 (약 {baseDmg}) 및 {baseBurnTurns}턴간 화상(피해 {Mathf.RoundToInt(burnDamageRatio * 100f)}%)을 부여합니다.";
                break;
            case BattleSkillDelivery.Lightning:
                baseLine = $"대상에게 공격력 {pct}% 번개 피해 (약 {baseDmg}) 및 {baseShockTurns}턴간 감전(속도 -20%)을 부여합니다.";
                break;
            default:
                baseLine = $"대상에게 공격력 {pct}% 피해 (약 {baseDmg})를 입힙니다.";
                if (shockedDamageMultiplier > 0f)
                    baseLine += $"\n감전 대상에게는 {Mathf.RoundToInt(shockedDamageMultiplier * 100f)}% 피해.";
                break;
        }

        string perfectBonus = GetPerfectBonusText();
        return string.IsNullOrEmpty(perfectBonus)
            ? baseLine
            : $"{baseLine}\n<color=#E0C37C>올 퍼펙트</color> · {perfectBonus}";
    }

    [Header("스킬 타이밍")]
    [Tooltip("배열 순서대로 원이 하나씩 재생됩니다. 비우면 전투 씬의 기본 패턴을 사용합니다.")]
    public SkillTimingBeat[] timingPattern = System.Array.Empty<SkillTimingBeat>();

    [Header("공격 방식")]
    public BattleSkillDelivery delivery;
    [Tooltip("화염구 투사체에 사용할 효과 프리팹")]
    public GameObject projectilePrefab;
    [Min(0f), Tooltip("이 스킬의 돌진을 적에게서 추가로 멈추는 거리(m)")]
    public float extraApproachDistance;

    [Header("모션 (비워 두면 일반 공격 모션으로 대신함)")]
    [Tooltip("재생할 모션. 전투 애니메이터에 넣지 않아도 코드가 직접 재생합니다.")]
    public AnimationClip clip;
    [Tooltip("전투 Animator에 클립을 배치한 경우 상태의 전체 경로. 비워 두면 클립을 직접 재생합니다.")]
    public string animatorState;
    [Range(0f, 1f), Tooltip("모션 진행도(0~1) 중 타격하거나 투사체를 발사하는 시점")]
    public float hitPoint = 0.5f;
    [Tooltip("연타 스킬 각 타격의 클립 진행도(0~1). 비워 두면 위의 단일 타격 시점을 사용합니다.")]
    public float[] comboHitPoints = System.Array.Empty<float>();
    [Tooltip("모션 재생 속도. 모션이 길면 조금 빠르게")]
    public float animSpeed = 1.3f;
    [Tooltip("스킬 재생 중 적을 향해 이동하는 거리(m). 가로축은 클립 진행도 0~1입니다.")]
    public AnimationCurve advanceOverClip;
    [Tooltip("스킬 재생 중 적을 보는 방향에서 수평으로 도는 각도. 가로축은 클립 진행도 0~1입니다.")]
    public AnimationCurve yawOverClip;

    [Header("연출")]
    [Tooltip("근접 스킬 타격 때 공간 뒤틀림이 나오고 흔들림·히트스톱이 커집니다.")]
    public bool strongHit;
}
