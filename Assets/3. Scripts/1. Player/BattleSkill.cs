using UnityEngine;

public enum BattleSkillDelivery
{
    Melee,
    Fireball,
    Lightning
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
    [Tooltip("데미지 = 공격력 × 이 값 (타이밍 성공 시 추가 배율)")]
    public float damageMultiplier = 2f;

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
