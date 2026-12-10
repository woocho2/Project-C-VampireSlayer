using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 몬스터 한 종류의 데이터 (Create → TurnBased → Enemy Data).
/// 전투 스탯, 전투 공격 패턴 목록, 필드에서의 배회/추적 설정을 담습니다.
/// </summary>
[CreateAssetMenu(fileName = "New Enemy Data", menuName = "TurnBased/Enemy Data")]
public class EnemyDataSO : ScriptableObject
{
    [Header("기본 정보")]
    public int monsterID;
    public string monsterName;
    [Tooltip("전투 씬에서 적 스테이션 아래에 생성할 모델")]
    public GameObject monsterPrefab;
    [Tooltip("턴 순서 UI에 쓰는 초상화")]
    public Sprite monsterturnSprite;
    [SerializeField, Tooltip("작은 파티·전투 UI에 쓰는 얼굴 초상화입니다.")]
    private Sprite facePortrait;
    public Sprite FacePortrait => facePortrait != null ? facePortrait : monsterturnSprite;

    [Header("전투 스탯")]
    public int maxHealth;
    [Tooltip("현재 사용하지 않음 (전투마다 최대 체력으로 시작)")]
    public int currentHealth;
    [Tooltip("공격력: 패턴 타격 데미지 = 공격력 × 패턴 배율 × 마커 배율")]
    public int power;
    [Min(0f), Tooltip("기본 방어력 (0이면 방어력 감소 효과 적용 시 추가 피해를 입습니다)")]
    public float defense;
    [Tooltip("행동 속도: 행동값 = 10000 / 속도. 클수록 턴이 자주 옵니다.")]
    public int baseSpeed;
    [Min(0), Tooltip("전투에서 이 몬스터를 처치하고 승리했을 때 받는 경험치")]
    public int experienceReward = 10;

    [Header("전투 공격 패턴")]
    [Tooltip("적 턴마다 이 목록에서 조건과 가중치에 따라 하나를 골라 사용합니다. 비어 있으면 기본 공격(EnemyAttack 타임라인)으로 공격합니다.")]
    public List<EnemyAttackPattern> attackPatterns = new List<EnemyAttackPattern>();

    [Header("전투 모션 (몬스터 전투 애니메이터의 상태 이름, 비워 두면 생략)")]
    [Tooltip("공격 패턴에서 대상에게 달려들 때 재생할 상태")]
    public string approachRunState;
    [Tooltip("달려든 뒤·돌아온 뒤 돌아갈 대기 상태")]
    public string idleState;
    [Tooltip("HP가 0이 되면 재생할 상태. 끝나면 쓰러진 자세로 멈춥니다.")]
    public string deathState;
    [Tooltip("켜면 공격 전 접근·복귀 시 달리지 않고 그림자 잔상을 남기며 순간이동합니다. (뱀파이어 등)")]
    public bool useTeleportApproach;
    [Tooltip("순간이동 잔상 및 안개 이펙트 색")]
    public Color teleportColor = new Color(0.55f, 0.08f, 0.16f, 0.85f);

    [Header("필드 배회 / 추적")]
    [Tooltip("시작 위치 주변을 배회하는 반경 (m)")]
    public float patrolRadius = 10f;
    [Tooltip("배회할 때 이동 속도 (m/s)")]
    public float patrolSpeed = 3f;
    [Tooltip("플레이어를 쫓을 때 이동 속도 (m/s)")]
    public float chaseSpeed = 8f;
    [Tooltip("플레이어를 발견할 수 있는 거리 (m)")]
    public float detectionRadius = 10f;
    [Tooltip("시작 위치에서 이 거리(m)보다 멀어지면 추적을 포기하고 돌아갑니다.")]
    public float maxChaseDistance = 20f;
    [Tooltip("시야각 (도). 120이면 정면 기준 좌우 60도씩")]
    public float viewAngle = 120f;
    [Tooltip("시야 레이캐스트를 쏘는 눈 높이 (m). 발밑에서 쏘면 바닥에 막힙니다.")]
    public float eyeHeight = 1.5f;
}
