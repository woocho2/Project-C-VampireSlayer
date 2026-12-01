using UnityEngine;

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

    [Header("전투 스킬 모션 (비워 두면 일반 공격 모션으로 대신함)")]
    [Tooltip("스킬 1 (E / 스킬 버튼)에서 재생할 모션. 전투 애니메이터에 넣지 않아도 코드가 직접 재생합니다.")]
    public AnimationClip skill1Clip;
    [Tooltip("스킬 1의 타격 순간: 모션 길이 중 몇 % 지점에서 데미지가 들어갈지 (0~1)")]
    [Range(0f, 1f)] public float skill1HitPoint = 0.45f;
    [Tooltip("스킬 2 (R 키)에서 재생할 모션")]
    public AnimationClip skill2Clip;
    [Tooltip("스킬 2의 타격 순간: 모션 길이 중 몇 % 지점 (0~1)")]
    [Range(0f, 1f)] public float skill2HitPoint = 0.5f;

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
