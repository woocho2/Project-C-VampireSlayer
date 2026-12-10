using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Timeline;

/// <summary>
/// 적의 공격 패턴 하나. 타임라인 하나 + 이 패턴을 언제, 얼마나 자주 쓰는지에 대한 설정입니다.
///
/// [타임라인 만드는 규칙]
///  - Animation Track : 몬스터 모션. 실행할 때 자동으로 이번 몬스터의 Animator에 연결됩니다.
///  - Cinemachine Track : (선택) 카메라 컷. 기본은 규칙 카메라(BattleCameraManager)가 화면을 잡으므로 쓰이지 않고,
///                        BattleCameraManager의 useTimelineCameras를 켜면 메인 카메라의 CinemachineBrain에 연결됩니다.
///  - 타임라인 상단 마커 영역의 "Enemy Hit" 마커 : 타격 순간. 마커 하나 = 패링/회피 판정 한 번
/// 새 패턴 추가 = 위 규칙대로 타임라인을 만들고, 이 에셋을 만들어 EnemyDataSO.attackPatterns에 넣기 (코드 수정 없음)
/// </summary>
[CreateAssetMenu(fileName = "New Attack Pattern", menuName = "TurnBased/Enemy Attack Pattern")]
public class EnemyAttackPattern : ScriptableObject
{
    [Header("기본")]
    [Tooltip("안내 문구에 표시되는 이름")]
    public string displayName = "공격";
    public TimelineAsset timeline;

    [Header("선택 조건")]
    [Min(0f), Tooltip("뽑힐 확률 가중치")]
    public float weight = 1f;
    [Range(0f, 1f), Tooltip("적 HP 비율이 이 값 이상일 때만 사용")]
    public float minHpRatio = 0f;
    [Range(0f, 1f), Tooltip("적 HP 비율이 이 값 이하일 때만 사용 (예: 0.6 → 체력 60% 이하에서 등장)")]
    public float maxHpRatio = 1f;

    [Header("전투 수치")]
    [Tooltip("타 하나의 데미지 = 적 공격력 × 이 값 × 마커 배율")]
    public float damageMultiplier = 1f;

    [Header("연출")]
    [Tooltip("이 패턴 타임라인의 재생 속도. 패링 판정 시간은 현실 시간으로 계산합니다.")]
    [Range(0.1f, 2f)] public float playbackSpeed = 1f;
    [Tooltip("공격 전에 대상 앞까지 달려들고, 끝나면 제자리로 돌아갑니다.")]
    public bool approachTarget = true;
    [Tooltip("달려들었을 때 대상과의 거리(m)")]
    public float approachDistance = 1.6f;

    public bool IsUsable(float hpRatio) => timeline != null && weight > 0f && hpRatio >= minHpRatio && hpRatio <= maxHpRatio;

    /// <summary>타임라인 마커 영역의 타격 마커들을 시간순으로 돌려줍니다.</summary>
    public List<EnemyHitMarker> GetHitMarkers()
    {
        var result = new List<EnemyHitMarker>();
        if (timeline == null || timeline.markerTrack == null) return result;

        foreach (IMarker marker in timeline.markerTrack.GetMarkers())
        {
            if (marker is EnemyHitMarker hitMarker)
                result.Add(hitMarker);
        }
        result.Sort((a, b) => a.time.CompareTo(b.time));
        return result;
    }
}
