using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Timeline;

/// <summary>
/// 적 공격 타임라인의 "타격 순간" 마커. 타임라인 창 상단 마커 영역에 우클릭 → Enemy Hit 으로 추가합니다.
/// 이 시점에 플레이어의 패링/회피를 판정하고 데미지를 줍니다. 0.35초 전에는 예고 섬광이 번쩍입니다.
/// "아군 전체" 를 켜면 대상 한 명이 아니라 살아 있는 아군 모두가 맞습니다. (예: 포효)
/// "연출"로 이 타의 순간에 공간 뒤틀림이나 포효 음파를 띄울 수 있습니다. (방어 결과와 상관없이 나옴)
/// </summary>
[Serializable, DisplayName("Enemy Hit")]
public class EnemyHitMarker : Marker
{
    public enum HitEffect
    {
        None = 0,
        SpaceRipple = 1, // 공간이 물결처럼 출렁임 (강한 한 방에)
        RoarWave = 2     // 공간 출렁임 + 입 앞과 발밑에 퍼지는 음파 고리 (포효에)
    }

    [Tooltip("이 타의 데미지 배율 (패턴 배율과 곱해짐)")]
    public float damageMultiplier = 1f;
    [Tooltip("패링할 수 있는 공격인지")]
    public bool parryable = true;
    [Tooltip("회피할 수 있는 공격인지")]
    public bool dodgeable = true;
    [Tooltip("켜면 살아 있는 아군 전체가 맞습니다. 회피·패링은 한 번 입력으로 모두에게 적용됩니다.")]
    public bool hitsAllAllies = false;
    [Tooltip("이 타의 순간에 나오는 연출. SpaceRipple = 공간 출렁임, RoarWave = 공간 출렁임 + 음파 고리")]
    public HitEffect effect = HitEffect.None;
}
