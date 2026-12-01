using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// 전투에서 적 한 마리의 턴을 처리합니다. (적 스테이션에 UnitController와 함께 붙어 있음)
///
/// 적 턴 흐름 (공격 패턴이 있는 몬스터):
///  1. 대상 선택(살아 있는 아군 중 무작위) → 패턴 선택(HP 조건 + 가중치, 같은 패턴 연속 방지)
///  2. 안내 문구 → 준비 시간(방어 버튼 표시) → 달려들기 → 숨 고르기
///     카메라는 이 동안 내내 대상 캐릭터 등 뒤에서 몬스터를 봄 (적 / 플레이어 / 카메라, Defend 샷)
///  3. 패턴 타임라인 재생. Enemy Hit 마커 0.35초 전 예고 섬광, 마커 순간 패링/회피 판정
///     패링한 순간: 칼이 맞부딪힌 자리에 타격 이펙트(SpaceCrackFx 또는 HitSparkFx) + 시간이 잠깐 느려짐(ParrySlowMotion)
///  4. 모든 타를 패링하면 시간이 길게 걸렸다가 즉시 반격(타격 이펙트 + 공간 뒤틀림 + 히트스톱) → 제자리 복귀
/// 마커에 "아군 전체"가 켜진 타는 살아 있는 아군 모두를 때리고, 방어 입력 한 번이 모두에게 적용됩니다.
/// 이런 패턴은 대상이 쓰러져도 다른 아군이 살아 있으면 대상을 바꿔 계속합니다.
/// 패턴이 없는 몬스터는 기본 공격(AttackRoutine)으로 공격합니다.
/// </summary>
[RequireComponent(typeof(UnitController))]
public class EnemyBattleController : MonoBehaviour
{
    private UnitController m_unitEnemy;
    private Animator m_ani;
    private EnemyAttackPattern m_lastPattern;
    private Coroutine m_hideNotice;

    public enum QTEResult { None, Dodged, Parried }

    [Header("공격 패턴 연출")]
    [SerializeField, Tooltip("타격 몇 초 전에 예고 섬광을 보여줄지 (현실 시간 기준, 슬로우 모션 패턴에서도 같음).\n" +
        "섬광이 켜진 순간 바로 눌러도 패링이 되도록, 대상의 패링 판정 시간(parryWindow)보다 길면 그 시간으로 줄여서 씁니다.")]
    private float telegraphLead = 0.35f;
    [SerializeField] private Color telegraphColor = new Color(1f, 0.35f, 0.25f);
    [SerializeField, Tooltip("대상에게 달려들고 돌아오는 데 걸리는 시간(초)")]
    private float approachDuration = 0.6f;
    [SerializeField, Tooltip("달려들 때 카메라 기준으로 옆으로 비켜서는 거리(m). 뒤에서 보는 카메라일 때 대상에 가려지는 것을 막는 용도입니다. 적 턴 카메라(Defend 샷)는 비스듬히 뒤에서 보므로 보통 0이면 되고, 그래도 가리면 0.5 정도로 올리세요.")]
    private float approachSideOffset = 0f;
    [Header("공격 전 템포 (플레이어가 인지할 시간)")]
    [SerializeField, Tooltip("'○○의 △△!' 안내 문구를 보여주는 시간(초)")]
    private float announceDuration = 1.2f;
    [SerializeField, Tooltip("안내가 사라지고 방어 버튼이 뜬 뒤, 몬스터가 움직이기 시작할 때까지 기다리는 시간(초)")]
    private float readyDelay = 1.0f;
    [SerializeField, Tooltip("몬스터가 대상 앞에 도착한 뒤 공격 모션을 시작하기까지 숨 고르는 시간(초)")]
    private float windupDelay = 0.3f;

    [Header("타격 연출 (마커의 effect)")]
    [SerializeField, Tooltip("공간 출렁임 세기 (0~1)")]
    private float rippleStrength = 0.35f;
    [SerializeField, Tooltip("공간 출렁임 길이(초)")]
    private float rippleDuration = 0.7f;
    [SerializeField, Tooltip("포효 음파 고리 색 (알파 = 진하기)")]
    private Color roarWaveColor = new Color(1f, 0.82f, 0.82f, 0.85f);
    [SerializeField, Tooltip("포효 음파가 나오는 입 높이(m)와 앞쪽 거리(m)")]
    private Vector2 roarMouthOffset = new Vector2(1.6f, 0.4f);

    public enum HitFxStyle
    {
        TimeWarp,   // 시공간이 잠깐 뒤틀림: 흑백 정지 + 소용돌이 → 튕기며 충격파, 칼날 베기 선, 시계 고리
        SpaceCrack, // 공간이 유리처럼 금 가고, 반격은 깨져 흩어짐
        Spark       // 섬광·십자 빛·불꽃
    }

    [Header("패링 연출 (막은 순간 시간이 느려짐 + 타격 이펙트)")]
    [SerializeField, Tooltip("패링·반격 타격 이펙트의 스타일")]
    private HitFxStyle hitFxStyle = HitFxStyle.TimeWarp;
    [SerializeField, Tooltip("패링 순간 느려지는 정도 (지금 배속에 곱함, 0.1 = 10배 느리게)")]
    private float parrySlowScale = 0.1f;
    [SerializeField, Tooltip("느린 시간이 유지되는 길이(현실 초)")]
    private float parrySlowHold = 0.12f;
    [SerializeField, Tooltip("원래 속도로 돌아오는 데 걸리는 시간(현실 초)")]
    private float parrySlowRecover = 0.2f;
    [SerializeField, Tooltip("마지막 타까지 모두 패링했을 때(반격 직전) 느린 시간이 유지되는 길이(현실 초)")]
    private float finalParrySlowHold = 0.35f;
    [SerializeField, Tooltip("칼이 맞부딪히는 높이(m)와 막는 캐릭터 앞쪽 거리(m)")]
    private Vector2 parryClashOffset = new Vector2(1.3f, 0.6f);

    [Header("반격 (모든 타를 패링했을 때)")]
    [SerializeField, Tooltip("한 패턴의 모든 타를 패링하면, 마지막 패링 순간 바로 반격합니다.")]
    private bool counterOnPerfectParry = true;
    [SerializeField, Tooltip("반격 데미지 = 플레이어 공격력 × 이 값")]
    private float counterDamageMultiplier = 1.5f;
    [SerializeField, Tooltip("반격할 때 플레이어 공격 모션 재생 속도 (빠를수록 즉각적)")]
    private float counterAnimSpeed = 1.5f;
    [SerializeField, Tooltip("공격 모션 시작부터 타격까지 시간(초, 1배속 기준). PlayerAttack 타임라인의 DoAttack→데미지 간격과 같은 1초")]
    private float counterHitDelay = 1.0f;
    [SerializeField, Tooltip("타격 후 자세를 거두는 시간(초, 1배속 기준)")]
    private float counterRecoverTime = 0.6f;
    [SerializeField, Tooltip("이 거리(m)보다 멀면 반격 전에 순식간에 붙습니다.")]
    private float counterReach = 1.6f;
    [SerializeField, Tooltip("반격 타격 순간 시간이 거의 멈추는 길이(현실 초)")]
    private float counterHitStop = 0.12f;

    [Header("협공 (아군 전체 패턴의 모든 타를 패링했을 때)")]
    [SerializeField, Tooltip("아군 전체 공격(포효 등)을 모두 패링하면, 반격 대신 살아 있는 아군 모두가 함께 달려들어 벱니다. 데미지 = 각자의 반격 데미지 합")]
    private bool partyCounterOnPartyWide = true;
    [SerializeField, Tooltip("몬스터 앞에 나란히 설 때 캐릭터 사이 간격(m)")]
    private float partyCounterSpacing = 1.2f;
    [SerializeField, Tooltip("캐릭터마다 베기 시작을 이만큼씩 어긋나게 해서 '함께 몰아치는' 느낌을 냄(초)")]
    private float partyCounterStagger = 0.08f;
    [SerializeField, Tooltip("협공 타격 순간 시간이 거의 멈추는 길이(현실 초). 일반 반격보다 길게")]
    private float partyCounterHitStop = 0.2f;

    // 달리기·대기 모션은 몬스터마다 애니메이터가 다르므로 몬스터 데이터(EnemyDataSO)에서 읽습니다.
    private string ApproachRunState => m_unitEnemy.EnemyData != null ? m_unitEnemy.EnemyData.approachRunState : null;
    private string IdleState => m_unitEnemy.EnemyData != null ? m_unitEnemy.EnemyData.idleState : null;

    private void Awake()
    {
        m_unitEnemy = GetComponent<UnitController>();
    }

    private void OnDisable()
    {
        ParrySlowMotion.Stop();
        Time.timeScale = 1.0f;
    }

    public void ExecuteTurn(List<UnitController> playerUnits, System.Action onTurnFinished)
    {
        StartCoroutine(EnemyTurnRoutine(playerUnits, onTurnFinished));
    }

    private IEnumerator EnemyTurnRoutine(List<UnitController> playerUnits, System.Action onTurnFinished)
    {
        Debug.Log($"{m_unitEnemy.unitName}의 턴 시작!");
        List<UnitController> alivePlayers = playerUnits.FindAll(p => p.currentHP > 0);

        if (alivePlayers.Count > 0)
        {
            UnitController target = alivePlayers[Random.Range(0, alivePlayers.Count)];
            BattleManager.Instance.CurrentTarget = target;

            EnemyAttackPattern pattern = PickPattern();
            if (pattern != null)
            {
                yield return StartCoroutine(PatternRoutine(target, pattern));
            }
            else
            {
                // 패턴이 등록되지 않은 몬스터는 기본 공격(EnemyAttack 타임라인)으로 공격합니다.
                yield return new WaitForSeconds(2.0f);
                if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
                Debug.Log($"{m_unitEnemy.unitName}이(가) {target.unitName}에게 공격!");
                yield return StartCoroutine(AttackRoutine(target));
            }
        }
        onTurnFinished?.Invoke();
    }

    // ==========================================
    // [공격 패턴] 선택 → 안내 → 준비 → 접근 → 타임라인 재생(예고 섬광 + 타격 판정) → 반격 → 복귀
    // ==========================================
    private EnemyAttackPattern PickPattern()
    {
        EnemyDataSO data = m_unitEnemy.EnemyData;
        if (data == null || data.attackPatterns == null) return null;

        float hpRatio = m_unitEnemy.maxHP > 0 ? (float)m_unitEnemy.currentHP / m_unitEnemy.maxHP : 1f;
        List<EnemyAttackPattern> usable = data.attackPatterns.Where(p => p != null && p.IsUsable(hpRatio)).ToList();
        if (usable.Count == 0) return null;
        if (usable.Count > 1) usable.Remove(m_lastPattern); // 같은 패턴이 연속으로 나오지 않게

        float roll = Random.value * usable.Sum(p => p.weight);
        foreach (EnemyAttackPattern p in usable)
        {
            roll -= p.weight;
            if (roll <= 0f) return m_lastPattern = p;
        }
        return m_lastPattern = usable[usable.Count - 1];
    }

    private IEnumerator PatternRoutine(UnitController target, EnemyAttackPattern pattern)
    {
        BattleUIManager ui = BattleUIManager.Instance;
        PlayableDirector director = BattleManager.Instance.enemyAttackDirector;
        PlayerBattleController defender = target.GetComponent<PlayerBattleController>();
        List<EnemyHitMarker> hits = pattern.GetHitMarkers();
        bool partyWide = hits.Exists(h => h.hitsAllAllies);
        Debug.Log($"[EnemyPattern] {m_unitEnemy.unitName} → {(partyWide ? "아군 전체" : target.unitName)} : {pattern.displayName} ({hits.Count}타)");

        BattleCameraManager cam = BattleCameraManager.Instance;

        // 1. 패턴 이름 안내. 카메라는 대상 캐릭터 등 뒤에서 몬스터를 바라봄 (적 / 플레이어 / 카메라)
        //    이 구도는 공격이 끝날 때까지 바뀌지 않아, 플레이어가 몬스터의 움직임을 계속 보면서 반응할 수 있습니다.
        if (cam != null) cam.ShowShot(BattleCameraManager.Shot.Defend, target.transform, transform);
        if (ui != null) ui.ShowActionNotification($"{m_unitEnemy.unitName}의 {pattern.displayName}!");
        yield return new WaitForSeconds(announceDuration);

        // 2. 준비: 방어 버튼을 띄우고 잠시 대기 (몬스터는 아직 가만히)
        if (ui != null)
        {
            ui.HideActionNotification();
            ui.ShowPlayerActionUI(true, false); // 회피/패링 버튼
        }
        yield return new WaitForSeconds(readyDelay);

        // 3. 대상 앞까지 달려들기 (달리기 모션, 대상을 바라봄. approachSideOffset > 0이면 옆으로 비켜섬)
        Vector3 home = m_unitEnemy.originalPosition;
        Quaternion homeRotation = transform.rotation;
        if (pattern.approachTarget)
        {
            Vector3 destination = GetApproachPosition(target.transform.position, pattern.approachDistance);
            Vector3 look = target.transform.position - destination;
            look.y = 0f;
            Quaternion face = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look) : transform.rotation;

            PlayEnemyState(ApproachRunState, 0.15f);
            transform.DORotateQuaternion(face, approachDuration * 0.5f);
            yield return transform.DOMove(destination, approachDuration).SetEase(Ease.InOutSine).WaitForCompletion();
            PlayEnemyState(IdleState, 0.2f);
        }
        yield return new WaitForSeconds(windupDelay);

        if (defender != null) defender.EnableDefenseMode();

        // 4. 타임라인 재생: 트랙은 종류별로 자동 연결, Enemy Hit 마커마다 예고 섬광 → 판정
        director.Stop();
        director.playableAsset = pattern.timeline;
        BindTracks(director, pattern.timeline, GetAnimator());
        Time.timeScale = pattern.playbackSpeed;
        director.time = 0;
        director.Play();

        int nextTelegraph = 0, nextHit = 0, parried = 0;
        double duration = pattern.timeline.duration;
        bool interrupted = false;
        bool counterNow = false;
        while (director.state == PlayState.Playing && director.time < duration)
        {
            double t = director.time;
            // 섬광 시점: 현실 시간의 lead초 전 = 타임라인 시간으로는 lead × 지금 배속 (0.5배속이면 절반, 패링 슬로우 중이면 더 짧게)
            double timelineLead = TelegraphLeadRealtime(defender) * Time.timeScale;
            while (nextTelegraph < hits.Count && t >= hits[nextTelegraph].time - timelineLead)
            {
                TelegraphFlash.Play(transform, telegraphColor);
                nextTelegraph++;
            }
            while (nextHit < hits.Count && t >= hits[nextHit].time)
            {
                if (ResolveHit(target, defender, pattern, hits[nextHit]) == QTEResult.Parried) parried++;
                nextHit++;
            }
            // 아군 전체 공격은 대상이 쓰러져도 남은 아군이 있으면 대상을 바꿔 계속합니다.
            if (partyWide && target.currentHP <= 0) SwitchToNextAlly(ref target, ref defender, cam);
            if (m_unitEnemy.currentHP <= 0 || target.currentHP <= 0) { interrupted = true; break; }
            if (IsPerfectParry(nextHit, parried, hits.Count)) { counterNow = true; break; } // 마지막 타까지 전부 패링 → 즉시 반격
            yield return null;
        }
        // 마지막 타가 타임라인 끝 프레임과 겹쳐 빠졌다면 마저 판정
        while (!interrupted && !counterNow && nextHit < hits.Count && m_unitEnemy.currentHP > 0 && target.currentHP > 0)
        {
            if (ResolveHit(target, defender, pattern, hits[nextHit]) == QTEResult.Parried) parried++;
            nextHit++;
        }
        counterNow |= !interrupted && IsPerfectParry(nextHit, parried, hits.Count);

        // 마지막 타까지 모두 막았다면: 시간이 거의 멈춘 듯 길게 걸렸다가 → 반격
        if (counterNow && counterOnPerfectParry && target.currentHP > 0)
        {
            ParrySlowMotion.Play(parrySlowScale, finalParrySlowHold, parrySlowRecover * 0.5f);
            yield return new WaitWhile(() => ParrySlowMotion.IsPlaying);
        }

        // 패턴 정리 (반격하는 경우 몬스터의 남은 회복 동작을 끊고 바로 넘어감)
        director.Stop();
        ParrySlowMotion.Stop();
        Time.timeScale = 1f;
        if (defender != null) defender.DisableDefenseMode();
        if (ui != null) ui.ShowPlayerActionUI(false, false);

        // 5. 모든 타를 패링했다면 그 자리에서 즉시 반격 (아군 전체 패턴이면 모두가 함께 협공)
        if (counterOnPerfectParry && counterNow && target.currentHP > 0 && m_unitEnemy.currentHP > 0)
        {
            if (partyWide && partyCounterOnPartyWide && AliveAllies().Count > 1)
                yield return StartCoroutine(PartyCounterRoutine());
            else
                yield return StartCoroutine(CounterRoutine(target));
        }

        // 6. 제자리로 복귀 (방향도 원래대로)
        if (pattern.approachTarget && m_unitEnemy.currentHP > 0)
        {
            PlayEnemyState(ApproachRunState, 0.15f);
            transform.DORotateQuaternion(homeRotation, approachDuration);
            yield return transform.DOMove(home, approachDuration).SetEase(Ease.InOutSine).WaitForCompletion();
            PlayEnemyState(IdleState, 0.2f);
        }
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();

        yield return new WaitForSeconds(0.3f);
        if (ui != null) ui.HideActionNotification();
    }

    /// <summary>몬스터 애니메이터의 상태로 바로 전환합니다. 해당 상태가 없는 몬스터면 아무것도 하지 않습니다.</summary>
    private void PlayEnemyState(string stateName, float fade)
    {
        Animator anim = GetAnimator();
        if (anim == null || string.IsNullOrEmpty(stateName)) return;
        int hash = Animator.StringToHash(stateName);
        if (anim.HasState(0, hash)) anim.CrossFadeInFixedTime(hash, fade, 0);
    }

    private bool IsPerfectParry(int resolvedHits, int parried, int totalHits) =>
        counterOnPerfectParry && totalHits > 0 && resolvedHits == totalHits && parried == totalHits &&
        m_unitEnemy.currentHP > 0;

    /// <summary>
    /// 대상 앞 distance 위치를 구하되, 카메라→대상 시선에서 옆으로 비켜서서 공격 모션이 가려지지 않게 합니다.
    /// 대상이 화면 오른쪽에 있으면 왼쪽(화면 중앙 쪽)으로 비켜섭니다.
    /// </summary>
    private Vector3 GetApproachPosition(Vector3 targetPos, float distance)
    {
        Vector3 away = transform.position - targetPos;
        away.y = 0f;
        Vector3 destination = targetPos + away.normalized * distance;

        Camera cam = Camera.main;
        if (cam != null && approachSideOffset > 0f)
        {
            Vector3 right = cam.transform.right;
            right.y = 0f;
            right.Normalize();
            float side = Vector3.Dot(targetPos - cam.transform.position, right) >= 0f ? -1f : 1f;
            Vector3 offset = targetPos + (destination - targetPos + right * side * approachSideOffset).normalized * distance;
            destination = offset;
        }

        destination.y = transform.position.y;
        return destination;
    }

    /// <summary>
    /// 예고 섬광을 타격 몇 초 전(현실 시간)에 띄울지. 섬광이 켜진 순간 눌러도 패링 판정 안에 들도록
    /// 대상의 패링 판정 시간보다 조금 짧게 맞춥니다. (섬광 = "지금부터 누르면 된다"는 신호)
    /// </summary>
    private float TelegraphLeadRealtime(PlayerBattleController defender)
    {
        if (defender == null) return telegraphLead;
        return Mathf.Min(telegraphLead, defender.parryWindow - 0.02f);
    }

    /// <summary>타격 마커에 지정된 연출 (공간 출렁임, 포효 음파). 방어 결과와 상관없이 그 순간에 나옵니다.</summary>
    private void PlayHitEffect(EnemyHitMarker.HitEffect effect)
    {
        if (effect == EnemyHitMarker.HitEffect.None) return;

        Vector3 mouth = transform.position + Vector3.up * roarMouthOffset.x + transform.forward * roarMouthOffset.y;
        // 화면 전체는 아주 살짝만 출렁이고, 실제 뒤틀림은 충격파 고리(DistortionWave)가 그 자리에서 만듭니다.
        SpaceWarpEffect.Ripple(Camera.main, mouth, rippleStrength * 0.35f, rippleDuration);
        if (effect == EnemyHitMarker.HitEffect.RoarWave)
            RoarShockwave.Play(mouth, transform.position, roarWaveColor);
        else
            DistortionWave.Play(mouth, DistortionWave.Facing.Camera, maxRadius: 3f, duration: rippleDuration * 0.7f, strength: 0.07f, ringWidth: 0.12f);
    }

    private void PlayParryFx(Vector3 clashPoint)
    {
        switch (hitFxStyle)
        {
            case HitFxStyle.TimeWarp: TimeWarpFx.Parry(clashPoint); break;
            case HitFxStyle.SpaceCrack: SpaceCrackFx.Parry(clashPoint); break;
            default: HitSparkFx.Parry(clashPoint); break;
        }
    }

    /// <summary>
    /// 반격 타격 연출. TimeWarp는 화면 비틀기·충격파까지 직접 하므로 그것만 쓰고,
    /// 다른 스타일은 원래의 공간 뒤틀림(렌즈 + 굴절 고리)에 이펙트를 더합니다. (scale 1보다 크면 협공)
    /// </summary>
    private void PlayCounterFx(Vector3 hitPoint, float scale, Vector3 groundPos)
    {
        if (hitFxStyle == HitFxStyle.TimeWarp)
        {
            TimeWarpFx.Counter(hitPoint, scale);
            return;
        }

        bool party = scale > 1f;
        SpaceWarpEffect.Play(Camera.main, hitPoint, party ? 0.75f : 0.6f, party ? 0.6f : 0.5f);
        DistortionWave.Play(hitPoint, DistortionWave.Facing.Camera, maxRadius: party ? 4.5f : 3.5f, duration: party ? 0.5f : 0.45f, strength: party ? 0.11f : 0.09f, ringWidth: party ? 0.16f : 0.14f);
        DistortionWave.Play(hitPoint, DistortionWave.Facing.Camera, maxRadius: party ? 6.5f : 5f, duration: party ? 0.7f : 0.6f, strength: party ? 0.06f : 0.05f, ringWidth: 0.08f, delay: party ? 0.1f : 0.08f);
        if (party)
            DistortionWave.Play(groundPos + Vector3.up * 0.05f, DistortionWave.Facing.Ground, maxRadius: 7f, duration: 0.7f, strength: 0.04f, ringWidth: 0.06f, delay: 0.05f);

        if (hitFxStyle == HitFxStyle.SpaceCrack) SpaceCrackFx.Counter(hitPoint, scale);
        else HitSparkFx.Counter(hitPoint, scale);
    }

    /// <summary>막는 캐릭터 앞, 몬스터 쪽으로 칼이 맞부딪히는 자리</summary>
    private Vector3 ParryClashPoint(Transform defender)
    {
        Vector3 toEnemy = transform.position - defender.position;
        toEnemy.y = 0f;
        Vector3 forward = toEnemy.sqrMagnitude > 0.0001f ? toEnemy.normalized : defender.forward;
        return defender.position + Vector3.up * parryClashOffset.x + forward * parryClashOffset.y;
    }

    /// <summary>살아 있는 아군 목록</summary>
    private static List<UnitController> AliveAllies()
    {
        BattleManager bm = BattleManager.Instance;
        return bm != null ? bm.PlayerUnits.FindAll(p => p != null && p.currentHP > 0) : new List<UnitController>();
    }

    /// <summary>대상이 쓰러졌을 때 살아 있는 다른 아군으로 대상과 방어 입력, 카메라를 옮깁니다.</summary>
    private void SwitchToNextAlly(ref UnitController target, ref PlayerBattleController defender, BattleCameraManager cam)
    {
        List<UnitController> alive = AliveAllies();
        if (alive.Count == 0) return;

        if (defender != null) defender.DisableDefenseMode();
        target = alive[0];
        BattleManager.Instance.CurrentTarget = target;
        defender = target.GetComponent<PlayerBattleController>();
        if (defender != null) defender.EnableDefenseMode();
        if (cam != null) cam.ShowShot(BattleCameraManager.Shot.Defend, target.transform, transform);
    }

    private QTEResult ResolveHit(UnitController target, PlayerBattleController defender, EnemyAttackPattern pattern, EnemyHitMarker hit)
    {
        QTEResult result = defender != null ? defender.ResolveIncomingHit(hit.parryable, hit.dodgeable) : QTEResult.None;
        float multiplier = pattern.damageMultiplier * hit.damageMultiplier;
        PlayHitEffect(hit.effect);

        // 맞는 쪽: 보통은 대상 한 명, "아군 전체" 타는 살아 있는 아군 모두. 방어 결과(입력 한 번)는 모두에게 같이 적용됩니다.
        List<UnitController> victims = hit.hitsAllAllies ? AliveAllies() : new List<UnitController> { target };

        switch (result)
        {
            case QTEResult.Parried:
                // 패링 순간에는 막기만 합니다. 적에게 주는 데미지는 반격 연출(CounterRoutine)의 타격 순간에 들어갑니다.
                if (defender != null)
                    foreach (UnitController v in victims) v.GainAP(v.ApGainOnParry);
                foreach (UnitController v in victims) PlayParryFx(ParryClashPoint(v.transform));
                ParrySlowMotion.Play(parrySlowScale, parrySlowHold, parrySlowRecover);
                ShowBriefNotice(hit.hitsAllAllies ? "전원 패링!" : "패링!");
                break;
            case QTEResult.Dodged:
                ShowBriefNotice(hit.hitsAllAllies ? "전원 회피!" : "회피!");
                break;
            default:
                int damage = BattleDamage.Outgoing(m_unitEnemy, multiplier, DamageSource.EnemyAttack);
                foreach (UnitController v in victims) v.TakeDamage(damage);
                break;
        }

        // 화면 흔들림: 맞으면 크게, 패링은 짧고 약하게
        BattleCameraManager cam = BattleCameraManager.Instance;
        if (cam != null)
        {
            if (result == QTEResult.None) cam.Shake(0.12f, 0.3f);
            else if (result == QTEResult.Parried) cam.Shake(0.06f, 0.15f);
        }
        Debug.Log($"[EnemyPattern] {pattern.displayName} 타격 t={hit.time:F2} → {result}");
        return result;
    }

    /// <summary>
    /// 마지막 패링 순간 바로 이어지는 반격.
    /// (멀면 순식간에 붙기) → 빠른 베기 → 타격 순간 공간 뒤틀림 + 히트스톱 + 몬스터 밀려남 → 제자리 복귀
    /// </summary>
    private IEnumerator CounterRoutine(UnitController player)
    {
        Debug.Log($"[EnemyPattern] 반격! {player.unitName} → {m_unitEnemy.unitName}");
        ShowBriefNotice("반격!");
        BattleCameraManager cam = BattleCameraManager.Instance;
        if (cam != null) cam.ShowShot(BattleCameraManager.Shot.Counter, player.transform, transform);

        Transform p = player.transform;
        Vector3 playerHome = player.originalPosition;
        Quaternion playerHomeRotation = p.rotation;

        // 1. 몬스터를 바라보고, 멀면 순식간에 붙기
        Vector3 toEnemy = transform.position - p.position;
        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude > 0.0001f) p.DORotateQuaternion(Quaternion.LookRotation(toEnemy), 0.1f);
        if (toEnemy.magnitude > counterReach)
        {
            Vector3 dest = transform.position - toEnemy.normalized * counterReach;
            dest.y = p.position.y;
            yield return p.DOMove(dest, 0.15f).SetEase(Ease.OutExpo).WaitForCompletion();
        }

        // 2. 빠른 베기 (각 캐릭터 전투 애니메이터의 DoAttack = 평소 공격 모션)
        Animator anim = player.GetComponentInChildren<Animator>();
        float prevSpeed = anim != null ? anim.speed : 1f;
        if (anim != null)
        {
            anim.speed = counterAnimSpeed;
            anim.SetTrigger("DoAttack");
        }
        yield return new WaitForSeconds(counterHitDelay / counterAnimSpeed);

        // 3. 타격: 공간 뒤틀림 + 히트스톱 + 몬스터가 뒤로 밀려남
        if (m_unitEnemy.currentHP > 0)
        {
            m_unitEnemy.TakeDamage(GetCounterDamage(player));
            Vector3 hitPoint = transform.position + Vector3.up * 1.2f;
            PlayCounterFx(hitPoint, 1f, transform.position);
            if (cam != null) cam.Shake(0.25f, 0.4f);
            Vector3 push = transform.position - p.position;
            push.y = 0f;
            transform.DOPunchPosition(push.normalized * 0.35f, 0.35f, 6, 0.4f);

            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(counterHitStop);
            Time.timeScale = 1f;
        }

        // 4. 자세를 거두고 제자리로
        yield return new WaitForSeconds(counterRecoverTime / counterAnimSpeed);
        if (anim != null) anim.speed = prevSpeed;
        p.DORotateQuaternion(playerHomeRotation, 0.25f);
        yield return p.DOMove(playerHome, 0.3f).SetEase(Ease.InOutQuad).WaitForCompletion();
    }

    /// <summary>
    /// 아군 전체 패턴을 모두 패링했을 때의 협공.
    /// 살아 있는 아군이 몬스터 앞에 나란히 달려듦 → 조금씩 어긋나게 베기 시작 → 마지막 칼이 닿는 순간
    /// 모두의 반격 데미지(각자 공격력 × 반격 배율)를 합쳐 한 번에 + 큰 공간 뒤틀림·히트스톱 → 함께 제자리로.
    /// </summary>
    private IEnumerator PartyCounterRoutine()
    {
        List<UnitController> party = AliveAllies();
        int total = 0;
        foreach (UnitController member in party) total += GetCounterDamage(member);
        Debug.Log($"[EnemyPattern] 협공! {party.Count}명 → {m_unitEnemy.unitName}, 합산 {total}");
        ShowBriefNotice("협공!");

        // 1. 나란히 설 자리: 아군 무리 쪽에서 몬스터 앞 counterReach 거리, 옆으로 간격을 두고
        Vector3 enemyPos = transform.position;
        Vector3 center = Vector3.zero;
        foreach (UnitController member in party) center += member.transform.position;
        center /= party.Count;
        Vector3 dir = center - enemyPos;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : -transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir);

        // 카메라는 협공하는 무리의 가운데와 몬스터를 함께 잡음
        var anchor = new GameObject("PartyCounterAnchor").transform;
        anchor.position = enemyPos + dir * counterReach;
        BattleCameraManager cam = BattleCameraManager.Instance;
        if (cam != null) cam.ShowShot(BattleCameraManager.Shot.Counter, anchor, transform);

        var homes = new Vector3[party.Count];
        var homeRotations = new Quaternion[party.Count];
        var animators = new Animator[party.Count];
        var prevSpeeds = new float[party.Count];
        for (int i = 0; i < party.Count; i++)
        {
            Transform p = party[i].transform;
            homes[i] = party[i].originalPosition;
            homeRotations[i] = p.rotation;

            float offset = (i - (party.Count - 1) * 0.5f) * partyCounterSpacing;
            Vector3 dest = enemyPos + dir * counterReach + right * offset;
            dest.y = p.position.y;
            Vector3 face = enemyPos - dest;
            face.y = 0f;
            if (face.sqrMagnitude > 0.0001f) p.DORotateQuaternion(Quaternion.LookRotation(face), 0.1f);
            p.DOMove(dest, 0.18f).SetEase(Ease.OutExpo).SetDelay(i * 0.04f);
        }
        yield return new WaitForSeconds(0.18f + 0.04f * (party.Count - 1));

        // 2. 베기: 한 명씩 조금 어긋나게 시작해 몰아치는 느낌
        for (int i = 0; i < party.Count; i++)
        {
            animators[i] = party[i].GetComponentInChildren<Animator>();
            prevSpeeds[i] = animators[i] != null ? animators[i].speed : 1f;
            if (animators[i] != null)
            {
                animators[i].speed = counterAnimSpeed;
                animators[i].SetTrigger("DoAttack");
            }
            if (i < party.Count - 1) yield return new WaitForSeconds(partyCounterStagger);
        }
        yield return new WaitForSeconds(counterHitDelay / counterAnimSpeed);

        // 3. 마지막 칼이 닿는 순간: 합산 데미지 한 번 + 큰 연출
        if (m_unitEnemy.currentHP > 0)
        {
            m_unitEnemy.TakeDamage(total);
            ShowBriefNotice($"협공! {total}");

            Vector3 hitPoint = enemyPos + Vector3.up * 1.2f;
            PlayCounterFx(hitPoint, 1.4f, enemyPos);
            if (cam != null) cam.Shake(0.35f, 0.5f);
            transform.DOPunchPosition(-dir * 0.5f, 0.4f, 6, 0.4f);

            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(partyCounterHitStop);
            Time.timeScale = 1f;
        }

        // 4. 자세를 거두고 함께 제자리로
        yield return new WaitForSeconds(counterRecoverTime / counterAnimSpeed);
        Tween last = null;
        for (int i = 0; i < party.Count; i++)
        {
            if (animators[i] != null) animators[i].speed = prevSpeeds[i];
            party[i].transform.DORotateQuaternion(homeRotations[i], 0.25f);
            last = party[i].transform.DOMove(homes[i], 0.3f).SetEase(Ease.InOutQuad);
        }
        if (last != null) yield return last.WaitForCompletion();
        Destroy(anchor.gameObject);
    }

    private void ShowBriefNotice(string message)
    {
        BattleUIManager ui = BattleUIManager.Instance;
        if (ui == null) return;
        ui.ShowActionNotification(message);
        if (m_hideNotice != null) StopCoroutine(m_hideNotice);
        m_hideNotice = StartCoroutine(HideNoticeAfter(0.5f));
    }

    private IEnumerator HideNoticeAfter(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
        m_hideNotice = null;
    }

    /// <summary>
    /// 패턴 타임라인의 트랙을 종류별로 연결합니다. (애니메이션 → 이 몬스터)
    /// 시네머신 트랙은 규칙 카메라를 끈 경우(BattleCameraManager.useTimelineCameras)에만 메인 카메라에 연결합니다.
    /// </summary>
    private static void BindTracks(PlayableDirector director, TimelineAsset timeline, Animator enemyAnim)
    {
        bool useTimelineCameras = BattleCameraManager.Instance == null || BattleCameraManager.Instance.UseTimelineCameras;
        CinemachineBrain brain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is AnimationTrack) director.SetGenericBinding(track, enemyAnim);
            else if (track is CinemachineTrack) director.SetGenericBinding(track, useTimelineCameras ? brain : null);
        }
    }

    // ==========================================
    // [기본 공격] 공격 패턴이 없는 몬스터용: EnemyAttack 타임라인을 0.5배속으로 재생하고 시그널로 판정
    // ==========================================
    private IEnumerator AttackRoutine(UnitController target)
    {
        string message = $"{m_unitEnemy.unitName}가 {target.unitName}에게 강력한 발차기 공격을 합니다.";
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.ShowActionNotification(message);

        yield return new WaitForSeconds(2f);
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();

        Time.timeScale = 0.5f;

        if (BattleUIManager.Instance != null)
            BattleUIManager.Instance.ShowPlayerActionUI(true, false);
        if (BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.Defend, target.transform, transform);

        PlayerBattleController playerController = target.GetComponent<PlayerBattleController>();
        if (playerController != null) playerController.EnableDefenseMode();

        PlayableDirector attackTimeline = BattleManager.Instance.enemyAttackDirector;

        if (attackTimeline != null && attackTimeline.playableAsset != null)
        {
            attackTimeline.Play();
            yield return null;

            yield return new WaitUntil(() => attackTimeline.state != PlayState.Playing);
        }
        else
        {
            Debug.LogError("적 공격 타임라인이 없습니다.");
            Time.timeScale = 1.0f;
            target.TakeDamage(BattleDamage.Outgoing(m_unitEnemy, 1f, DamageSource.EnemyAttack));
            yield return new WaitForSeconds(1.0f);
        }

        if (playerController != null) playerController.DisableDefenseMode();

        ParrySlowMotion.Stop();
        Time.timeScale = 1.0f;
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.HideActionNotification();
            BattleUIManager.Instance.ShowPlayerActionUI(false, false);
        }
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();

        yield return new WaitForSeconds(0.5f);
    }

    /// <summary>
    /// 기본 공격의 타격 판정. EnemyAttack 타임라인의 ApplyDamageToPlayer 시그널(TimeLineController)에서 호출됩니다.
    /// 참고: 기본 공격은 패링하면 바로 데미지를 되돌려 줍니다. (패턴 공격은 반격 연출에서만 데미지)
    /// </summary>
    public void ResolveEnemyAttack(UnitController target)
    {
        Time.timeScale = 1.0f;

        QTEResult defenseResult = QTEResult.None;
        PlayerBattleController playerController = target.GetComponent<PlayerBattleController>();

        if (playerController != null)
        {
            defenseResult = playerController.GetCurrentDefenseResult();
            playerController.DisableDefenseMode();
        }

        if (defenseResult == QTEResult.Parried)
        {
            m_unitEnemy.TakeDamage(BattleDamage.Outgoing(target, 1f, DamageSource.Counter));
            if (playerController != null) target.GainAP(target.ApGainOnParry); // 패링 성공 보상
            PlayParryFx(ParryClashPoint(target.transform));
            ParrySlowMotion.Play(parrySlowScale, parrySlowHold, parrySlowRecover);
            if (BattleUIManager.Instance != null) BattleUIManager.Instance.ShowActionNotification("패링 성공!");
        }
        else if (defenseResult == QTEResult.Dodged)
        {
            if (BattleUIManager.Instance != null) BattleUIManager.Instance.ShowActionNotification("회피 성공!");
        }
        else
        {
            target.TakeDamage(BattleDamage.Outgoing(m_unitEnemy, 1f, DamageSource.EnemyAttack));
        }
    }

    private int GetCounterDamage(UnitController member) =>
        BattleDamage.Outgoing(member, counterDamageMultiplier, DamageSource.Counter);

    private Animator GetAnimator()
    {
        if (m_ani == null) m_ani = m_unitEnemy.GetComponentInChildren<Animator>();
        return m_ani;
    }
}