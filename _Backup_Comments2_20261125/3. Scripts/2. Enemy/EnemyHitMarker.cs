using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Timeline;

/// <summary>
/// 적 공격 타임라인의 "타격 순간" 마커. 타임라인 창 상단 마커 영역에 우클릭 → Enemy Hit 으로 추가합니다.
/// 이 시점에 플레이어의 패링/회피를 판정하고 데미지를 줍니다. 0.35초 전에는 예고 섬광이 번쩍입니다.
/// </summary>
[Serializable, DisplayName("Enemy Hit")]
public class EnemyHitMarker : Marker
{
    [Tooltip("이 타의 데미지 배율 (패턴 배율과 곱해짐)")]
    public float damageMultiplier = 1f;
    [Tooltip("패링할 수 있는 공격인지")]
    public bool parryable = true;
    [Tooltip("회피할 수 있는 공격인지")]
    public bool dodgeable = true;
}
