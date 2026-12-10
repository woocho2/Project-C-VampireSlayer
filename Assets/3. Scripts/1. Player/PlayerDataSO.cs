using System.Collections.Generic;
using UnityEngine;

public enum FreeAimStyle
{
    Gun = 0,
    Icicle = 1
}

public enum CharacterStatType
{
    Vitality = 0, // 체력
    Power = 1,    // 무력
    Defense = 2,  // 방어력
    Luck = 3      // 행운 (크리티컬)
}

/// <summary>
/// 파티원 한 명의 데이터 (Create → TurnBased → Player Data).
/// 이름·프리팹·전투 스탯·필드 이동 수치를 캐릭터마다 에셋으로 관리합니다.
///
/// 주의: 플레이 중에는 이 에셋 값을 바꾸지 않습니다. (에디터에서 바꾸면 에셋 파일 자체가 바뀌어 플레이를 끝내도 남음)
/// 전투를 넘어 바뀌는 HP는 GameManager가 따로 보관하고, 여기 값은 "게임 시작 시 값"으로만 씁니다.
/// </summary>
[CreateAssetMenu(fileName = "New Player Data", menuName = "TurnBased/Player Data")]
public class PlayerDataSO : ScriptableObject
{
    [Header("기본 정보")]
    public string playerName = "Hero";
    [Tooltip("전투 씬에서 스테이션 아래에 생성할 모델 (전투용 애니메이터)")]
    public GameObject playerPrefab;
    [Tooltip("필드에서 플레이어 루트 아래에 생성할 모델 (필드용 애니메이터, WeaponController 포함)")]
    public GameObject fieldPlayerPrefab;
    [Tooltip("턴 순서 UI와 상태창에 쓰는 초상화")]
    public Sprite playerturnSprite;
    [SerializeField, Tooltip("작은 파티·전투 UI에 쓰는 얼굴 초상화입니다.")]
    private Sprite facePortrait;
    public Sprite FacePortrait => facePortrait != null ? facePortrait : playerturnSprite;
    [Tooltip("캐릭터 정보창에서 재생할 대기 Animator Controller")]
    public RuntimeAnimatorController previewAnimator;
    [SerializeField, Range(-75f, 75f), Tooltip("전투 대기 자세에서 고개를 돌리는 캐릭터의 스킬 선택 카메라 각도 보정값입니다.")]
    private float skillSelectionYawOffset;
    public float SkillSelectionYawOffset => skillSelectionYawOffset;

    [Tooltip("HP가 0이 되었을 때 재생할 전투 Animator 상태의 이름입니다.")]
    public string deathState;

    [Header("전투 스탯")]
    public int maxHealth = 100;
    [Tooltip("게임 시작 시 HP. 이후 전투 사이의 HP는 GameManager가 보관합니다.")]
    public int currentHealth = 100;
    [Tooltip("AP 최대치. 전투 화면 AP 바의 최대치도 이 값을 따릅니다.")]
    public int maxAP = 10;
    [Tooltip("전투 시작 시 AP")]
    public int currentAP = 2;
    [Tooltip("공격력: 일반 공격 데미지, 반격 데미지(× 배율)의 기준")]
    public int power = 15;
    [Tooltip("방어력: 받는 데미지 = 데미지 × 100 / (100 + 방어력)")]
    public int defense = 50;
    [Tooltip("행동 속도: 행동값 = 10000 / 속도. 클수록 턴이 자주 옵니다.")]
    public int baseSpeed = 5;

    [Header("초기 투자 스탯 (총합 10) & 캐릭터 가중치")]
    [SerializeField, Min(0)] public int baseVitality = 5;
    [SerializeField, Min(0)] public int basePower = 2;
    [SerializeField, Min(0)] public int baseDefense = 3;
    [SerializeField, Min(0)] public int baseLuck = 0;
    [SerializeField, Min(0.1f)] public float vitalityWeight = 1.25f;
    [SerializeField, Min(0.1f)] public float powerWeight = 1.0f;
    [SerializeField, Min(0.1f)] public float defenseWeight = 1.15f;
    [SerializeField, Min(0.1f)] public float luckWeight = 0.8f;

    public const int MaxStatValue = 300;

    public static int GetStatUpgradeCost(int currentStat) => 1;

    private static float LinearProgress(int stat) => Mathf.Clamp(stat, 0, MaxStatValue) / (float)MaxStatValue;

    public int GetBaseStat(CharacterStatType type) => type switch
    {
        CharacterStatType.Vitality => Mathf.Max(0, baseVitality),
        CharacterStatType.Power => Mathf.Max(0, basePower),
        CharacterStatType.Defense => Mathf.Max(0, baseDefense),
        CharacterStatType.Luck => Mathf.Max(0, baseLuck),
        _ => 0
    };

    public float GetStatWeight(CharacterStatType type) => type switch
    {
        CharacterStatType.Vitality => Mathf.Max(0.1f, vitalityWeight),
        CharacterStatType.Power => Mathf.Max(0.1f, powerWeight),
        CharacterStatType.Defense => Mathf.Max(0.1f, defenseWeight),
        CharacterStatType.Luck => Mathf.Max(0.1f, luckWeight),
        _ => 1f
    };

    /// <summary>체력 0 = 100 → 300 = 2100 (스탯 1당 +6.67, 가중치 1.0 기준 균일 상승)</summary>
    public int ComputeMaxHealth(int vitalityStat) =>
        Mathf.Max(1, Mathf.RoundToInt((100f + 2000f * LinearProgress(vitalityStat)) * GetStatWeight(CharacterStatType.Vitality)));

    /// <summary>무력 0 = 10 → 300 = 640 (스탯 1당 +2.1, 가중치 1.0 기준 균일 상승)</summary>
    public int ComputeAttack(int powerStat) =>
        Mathf.Max(1, Mathf.RoundToInt((10f + 630f * LinearProgress(powerStat)) * GetStatWeight(CharacterStatType.Power)));

    /// <summary>방어력 0 = 0 → 300 = 210 (스탯 1당 +0.7, 가중치 1.0 기준 균일 상승)</summary>
    public int ComputeDefense(int defenseStat) =>
        Mathf.Max(0, Mathf.RoundToInt((210f * LinearProgress(defenseStat)) * GetStatWeight(CharacterStatType.Defense)));

    /// <summary>행운 0 = 0% → 300 = 40% (가중치 1.0 기준 균일 상승)</summary>
    public float ComputeCritChance(int luckStat) =>
        Mathf.Clamp01(0.40f * LinearProgress(luckStat) * GetStatWeight(CharacterStatType.Luck));

    public int MaxHealthAtLevel(int level) => ComputeMaxHealth(baseVitality);
    public int AttackAtLevel(int level) => ComputeAttack(basePower);
    public int DefenseAtLevel(int level) => ComputeDefense(baseDefense);

    [Header("전투 기본 공격")]
    [Tooltip("전투 기본 공격으로 두 발의 에너지볼을 발사합니다.")]
    public bool twinEnergyBolts;

    [Header("전투 자유 조준 (우클릭 조준 / 좌클릭 사격)")]
    [Tooltip("자유 조준 사격 방식 (Gun = 권총 사격, Icicle = 얼음 고드름 발사)")]
    public FreeAimStyle freeAimStyle = FreeAimStyle.Gun;
    [Min(0), Tooltip("자유 조준 사격 1발당 소모 AP")]
    public int freeAimApCost = 1;
    [Min(0.05f), Tooltip("자유 조준 사격 1발 피해 배율 (공격력 × 이 값)")]
    public float freeAimDamageMultiplier = 0.5f;
    [Min(0.05f), Tooltip("자유 조준 연사 간격(초)")]
    public float freeAimCooldown = 0.28f;
    [Tooltip("선택: 자유 조준 시 손에 들 무기 프리팹. 비워 두면 기본 권총/얼음 연출을 사용합니다.")]
    public GameObject freeAimWeaponPrefab;

    [Header("AP 획득")]
    [Tooltip("일반 공격 후 얻는 AP")]
    public int apGainOnAttack = 1;
    [Tooltip("패링 성공 시 얻는 AP")]
    public int apGainOnParry = 1;

    [Header("전투 스킬")]
    [Tooltip("캐릭터가 배울 수 있는 스킬 목록. 첫 스킬은 1페이지 Q에 기본 장착됩니다.")]
    public List<BattleSkill> battleSkills = new List<BattleSkill>();

    [Header("필드 이동")]
    [Tooltip("걷기 속도 (m/s)")]
    public float walkSpeed = 4f;
    [Tooltip("달리기 속도 (m/s, Shift)")]
    public float runSpeed = 10f;
    [Tooltip("점프 높이 (m)")]
    public float jumpHeight = 2f;
    [Tooltip("중력 가속도 (음수). 떨어질 때는 PlayerMoveController의 낙하 배수가 추가로 곱해집니다.")]
    public float gravity = -19.62f;
    [Tooltip("이동 방향으로 몸을 돌리는 빠르기")]
    public float rotationSpeed = 5f;

    [Header("필드 가감속")]
    [Tooltip("가속: 클수록 최고 속도에 빨리 도달")]
    public float acceleration = 15f;
    [Tooltip("감속: 작을수록 멈출 때 더 미끄러짐")]
    public float deceleration = 2f;

    [Header("필드 무기")]
    [Tooltip("칼을 뽑은 뒤 이 시간(초) 동안 행동이 없으면 칼을 넣습니다. (변수 이름을 바꾸면 에셋에 저장된 값이 끊기므로 startBattleTime 그대로 둠)")]
    public float startBattleTime = 10f;
}
