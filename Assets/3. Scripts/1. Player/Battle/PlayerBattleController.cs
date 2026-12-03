using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.InputSystem;

/// <summary>
/// 전투에서 아군 한 명의 행동을 처리합니다. (아군 스테이션에 UnitController와 함께 붙어 있음)
///  - 내 턴: 공격(F / 공격 버튼) → 몬스터를 보고 → 돌진 → 베기(타격 순간 데미지·히트스톱·몬스터 밀림) → 자세를 거두고 복귀
///          한 동작이 끝나면 바로 다음 동작으로 이어지도록 코드로 진행합니다. (예전 PlayerAttack 타임라인은 useAttackTimeline으로 켤 수 있음)
///          스킬 선택(E → Q·W·E, R로 페이지 전환) → AP 소모 → 돌진 → 스킬 모션 → 타격 → 복귀
///          스킬의 비용·배율·모션은 캐릭터 데이터(PlayerDataSO.battleSkills)에 있어, 어느 스테이션에 서든 같습니다.
///  - 적 턴: 패링(E / 패링 버튼), 회피(Q / 회피 버튼) 입력을 받아 적의 타격 순간에 판정
///
/// 방어 판정: 버튼을 누른 뒤 window초 안에 적의 타격이 들어오면 성공.
///  - 성공하면 바로 다시 누를 수 있어 연타 공격도 하나하나 막을 수 있습니다.
///  - 헛누르면(창 안에 타격이 없으면) lockout초 동안 다시 못 누릅니다. → 연타로 때우기 방지
/// </summary>
[RequireComponent(typeof(UnitController))]
public class PlayerBattleController : MonoBehaviour
{
    private UnitController m_unitPlayer;
    private UnitController m_unitEnemy;
    private BattleFreeAimController m_freeAim;
    private BattleDefenseMotion m_defenseMotion;
    private System.Action turnFinishedCallback;
    private bool isMyTurn = false;
    private bool m_waitFreeAimRelease = false;
    private BattleSkillTimingUI activeSkillTiming;

    [Header("방어 판정 (현실 시간/초)")]
    [Tooltip("패링: 타격 직전 이 시간 안에 눌러야 성공")]
    public float parryWindow = 0.3f;
    [Tooltip("회피: 타격 직전 이 시간 안에 눌러야 성공 (패링보다 넉넉함)")]
    public float dodgeWindow = 0.45f;
    [Tooltip("헛누른 뒤 다시 누를 수 없는 시간")]
    public float whiffLockout = 0.4f;

    [Header("일반 공격 흐름")]
    [Tooltip("켜면 예전처럼 PlayerAttack 타임라인(시그널 시간표)으로 공격합니다. 끄면 아래 수치로 동작이 끊김 없이 이어집니다.")]
    public bool useAttackTimeline = false;
    [Tooltip("몬스터 쪽으로 몸을 돌리고 돌진하기 전 잠깐의 틈(초)")]
    public float attackStartDelay = 0.15f;
    [Tooltip("몬스터 앞까지 돌진하는 시간(초)")]
    public float attackDashTime = 0.35f;
    [Tooltip("돌진 후 몬스터와의 거리(m)")]
    public float attackReach = 1.5f;
    [Tooltip("공격 모션 재생 속도. 1보다 크면 휘두르기 전 준비 동작이 짧아집니다.")]
    public float attackAnimSpeed = 1.25f;
    [Tooltip("공격 모션 시작부터 칼이 닿는 순간까지(초, 1배속 기준). 반격 연출과 같은 값")]
    public float attackHitDelay = 1.0f;
    [Tooltip("타격 후 자세를 거두는 시간(초, 1배속 기준)")]
    public float attackRecoverTime = 0.6f;
    [Tooltip("타격 순간 시간이 거의 멈추는 길이(현실 초). 손맛용")]
    public float attackHitStop = 0.06f;
    [Tooltip("제자리로 돌아가는 시간(초)")]
    public float attackReturnTime = 0.4f;

    private const float PerfectSkillDamageMultiplier = 1.5f;
    private const float SkillBlendTime = 0.12f;
    private const float MovingSkillHitDistance = 1.1f;
    private const float MinimumSkillDistance = 0.8f;
    private static readonly int DavidSkillDashState = Animator.StringToHash("Base Layer.David@SkillDash");
    private static readonly int DavidCombatIdleState = Animator.StringToHash("Base Layer.David@CombatIdle");
    private static readonly int TeresAttack1State = Animator.StringToHash("Base Layer.Teres@Attack1");
    private static readonly int TeresAttack2State = Animator.StringToHash("Base Layer.Teres@Attack2");

    private float m_parryPressTime = float.NegativeInfinity;
    private float m_dodgePressTime = float.NegativeInfinity;
    private float m_inputLockedUntil = float.NegativeInfinity;
    private bool isDefendingMode = false;
    private Transform m_defendAttacker;
    private bool m_defendPartyWide;

    private void Awake()
    {
        m_unitPlayer = GetComponent<UnitController>();
        m_freeAim = GetComponent<BattleFreeAimController>() ?? gameObject.AddComponent<BattleFreeAimController>();
        m_defenseMotion = GetComponent<BattleDefenseMotion>() ?? gameObject.AddComponent<BattleDefenseMotion>();
    }

    private void OnDisable()
    {
        m_freeAim?.ForceCancel();
        m_defenseMotion?.ResetImmediately();
        if (isMyTurn && BattleUIManager.Instance != null) BattleUIManager.Instance.ClosePlayerCommands();
        isMyTurn = false;
        if (activeSkillTiming != null) activeSkillTiming.Cancel();
        activeSkillTiming = null;
    }

    // ==========================================
    // [1] 내 턴
    // ==========================================
    /// <summary>BattleManager가 이 유닛의 차례에 호출합니다. 행동 패널을 열고 버튼을 이 유닛에 연결합니다.</summary>
    public void StartTurn(UnitController enemy, System.Action onTurnFinished)
    {
        m_defenseMotion?.ResetImmediately();
        m_unitEnemy = enemy;
        turnFinishedCallback = onTurnFinished;
        isMyTurn = true;

        if (BattleUIManager.Instance != null)
            BattleUIManager.Instance.OpenPlayerCommands(OnAttackCommand, OnSkillCommand);
    }

    /// <summary>일반 공격 (F 키 / 공격 버튼)</summary>
    public void OnAttackCommand()
    {
        // 행동 패널이 닫히는 0.2초 동안 버튼을 한 번 더 눌러도 턴이 두 번 실행되지 않도록 막습니다.
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }
        DisableButtonsAndHideUI();
        // 공격 동안은 옆에서 공격자와 대상을 함께 잡는 투샷 (돌진하면 카메라가 따라감)
        if (BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.TwoShot, m_unitPlayer.transform, m_unitEnemy.transform);
        StartCoroutine(AttackRoutine());
    }

    /// <summary>현재 캐릭터의 스킬 선택창을 엽니다.</summary>
    public void OnSkillCommand()
    {
        if (isMyTurn && BattleUIManager.Instance != null)
            BattleUIManager.Instance.OpenSkillMenu(m_unitPlayer, TryStartSkill);
    }

    /// <summary>지정한 전투 슬롯에 장착된 스킬을 사용합니다.</summary>
    public void TryStartSkill(int index)
    {
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }

        BattleSkill skill = GameManager.Instance?.GetEquippedSkill(m_unitPlayer.PlayerData, index);
        if (skill == null) return;

        // AP가 부족하면 턴을 소모하지 않고 알려만 줍니다.
        if (!m_unitPlayer.ConsumeAP(skill.apCost))
        {
            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowActionNotification($"AP가 부족합니다 ({skill.displayName}: 필요 {skill.apCost})");
                StartCoroutine(HideNotificationWhileMyTurn(1.2f));
            }
            return;
        }

        DisableButtonsAndHideUI();
        if (BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.TwoShot, m_unitPlayer.transform, m_unitEnemy.transform);
        StartCoroutine(SkillRoutine(skill));
    }

    /// <summary>
    /// 스킬: 몬스터를 봄 → 돌진 → 스킬 모션(데이터의 clip을 코드로 직접 재생) → 타격 → 복귀 → 턴 종료.
    /// 모션이 비어 있으면 일반 공격 모션으로 대신합니다. strongHit이면 타격 때 공간 뒤틀림이 함께 나옵니다.
    /// </summary>
    private IEnumerator SkillRoutine(BattleSkill skill)
    {
        AnimationClip clip = skill.clip;
        float[] hitPoints = skill.comboHitPoints is { Length: > 0 }
            ? (float[])skill.comboHitPoints.Clone()
            : new[] { skill.hitPoint };
        System.Array.Sort(hitPoints);
        float skillAnimSpeed = skill.animSpeed > 0f ? skill.animSpeed : 1f;
        int damage = BattleDamage.Outgoing(m_unitPlayer, skill.damageMultiplier, DamageSource.Skill);

        Vector3 home = m_unitPlayer.originalPosition;
        Quaternion homeRotation = transform.rotation;
        Animator anim = GetComponentInChildren<Animator>();
        int skillState = string.IsNullOrEmpty(skill.animatorState) ? 0 : Animator.StringToHash(skill.animatorState);
        bool useAnimatorState = clip != null && anim != null && skillState != 0 &&
            anim.HasState(0, skillState) && anim.HasState(0, DavidCombatIdleState);

        if (!useAnimatorState)
        {
            if (skill.delivery == BattleSkillDelivery.Melee) yield return FaceAndDash($"{skill.displayName}!", stopDistance: attackReach + skill.extraApproachDistance);
            else yield return FaceTarget($"{skill.displayName}!");
        }

        var ui = BattleUIManager.Instance;
        var timing = ui != null ? ui.SkillTiming : null;
        if (timing != null)
        {
            activeSkillTiming = timing;
            yield return timing.Play(skill);
            activeSkillTiming = null;
            if (timing != null && timing.Succeeded)
                damage = Mathf.RoundToInt(damage * PerfectSkillDamageMultiplier);
        }

        if (useAnimatorState)
        {
            // 타격 모션에서 내디딜 거리만큼 남겨 두고, 클립 재생 중 적과의 거리를 좁힙니다.
            float approachReach = skill.advanceOverClip is { length: > 0 }
                ? MovingSkillHitDistance + Mathf.Max(0f, skill.advanceOverClip.Evaluate(Mathf.Clamp01(hitPoints[0])))
                : attackReach;
            yield return FaceAndDash($"{skill.displayName}!", anim, approachReach + skill.extraApproachDistance);
            float previousSpeed = anim.speed;
            anim.speed = skillAnimSpeed;
            anim.CrossFadeInFixedTime(skillState, SkillBlendTime, 0, 0f);
            float duration = Mathf.Max(0.001f, clip.length / skillAnimSpeed);
            yield return PlaySkillHits(skill, duration, hitPoints, damage, skill.advanceOverClip);
            anim.speed = previousSpeed;
            anim.CrossFadeInFixedTime(DavidCombatIdleState, SkillBlendTime, 0, 0f);
        }
        else if (clip != null && anim != null)
        {
            // Animator에 스킬 상태가 없는 캐릭터는 등록된 클립을 직접 재생합니다.
            bool prevRootMotion = anim.applyRootMotion;
            anim.applyRootMotion = false; // 모션이 캐릭터를 엉뚱한 곳으로 옮기지 않게
            AnimationClipPlayable playable = AnimationPlayableUtilities.PlayClip(anim, clip, out PlayableGraph graph);
            playable.SetSpeed(skillAnimSpeed);

            float duration = Mathf.Max(0.001f, clip.length / skillAnimSpeed);
            yield return PlaySkillHits(skill, duration, hitPoints, damage);

            if (graph.IsValid()) graph.Destroy();
            anim.applyRootMotion = prevRootMotion;
        }
        else
        {
            // 스킬 모션이 없는 캐릭터: 일반 공격 모션으로 대신
            float prevSpeed = anim != null ? anim.speed : 1f;
            if (anim != null)
            {
                anim.speed = attackAnimSpeed;
                anim.SetTrigger("DoAttack");
            }
            yield return new WaitForSeconds(attackHitDelay / attackAnimSpeed);
            yield return ResolveSkillHit(skill, damage, finalHit: true);
            yield return new WaitForSeconds(attackRecoverTime / attackAnimSpeed * 0.6f);
            if (anim != null) anim.speed = prevSpeed;
        }

        yield return StartCoroutine(ReturnHome(home, homeRotation));

        yield return new WaitForSeconds(0.15f);
        EndTurn();
    }

    private IEnumerator PlaySkillHits(BattleSkill skill, float duration, float[] hitPoints, int totalDamage,
        AnimationCurve advance = null)
    {
        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;
        Vector3 direction = transform.forward;
        AnimationCurve yaw = skill.yawOverClip;
        float targetDistance = Vector3.Dot(m_unitEnemy.transform.position - startPosition, direction);
        float maxAdvance = Mathf.Max(0f, targetDistance - MinimumSkillDistance);
        float startTime = Time.time;
        float recoveryPoint = Mathf.Lerp(Mathf.Clamp01(hitPoints[^1]), 1f, 0.85f);
        bool pendingCharge = skill.delivery != BattleSkillDelivery.Melee;
        float chargeStart = Mathf.Max(0f, Mathf.Clamp01(hitPoints[0]) - 0.2f);

        // 타이밍 보너스까지 계산된 최종 피해를 나눠, 홀수 피해도 합계가 달라지지 않게 합니다.
        int damagePerHit = totalDamage / hitPoints.Length;
        int remainder = totalDamage % hitPoints.Length;
        int nextHit = 0;
        float progress;

        do
        {
            progress = Mathf.Min((Time.time - startTime) / duration, recoveryPoint);
            if (advance != null)
                transform.position = startPosition + direction * Mathf.Min(advance.Evaluate(progress), maxAdvance);
            if (yaw is { length: > 0 })
                transform.rotation = startRotation * Quaternion.AngleAxis(yaw.Evaluate(progress), Vector3.up);

            if (pendingCharge && progress >= chargeStart)
            {
                pendingCharge = false;
                var hand = GetCastHand(GetComponentInChildren<Animator>(), HumanBodyBones.RightHand);
                float chargeDuration = Mathf.Max(0.12f, duration * (Mathf.Clamp01(hitPoints[0]) - chargeStart));
                BattleMagicFx.Charge(GetCastOrigin(hand), hand, m_unitEnemy.transform, skill.delivery, chargeDuration);
            }

            while (nextHit < hitPoints.Length && progress >= Mathf.Clamp01(hitPoints[nextHit]))
            {
                int damage = damagePerHit + (nextHit >= hitPoints.Length - remainder ? 1 : 0);
                bool finalHit = ++nextHit == hitPoints.Length;
                if (damage > 0)
                    yield return ResolveSkillHit(skill, damage, finalHit);
            }

            if (progress < recoveryPoint) yield return null;
        }
        while (progress < recoveryPoint);
    }

    /// <summary>공격(흐름 또는 타임라인) → AP 획득 → 턴 종료</summary>
    private IEnumerator AttackRoutine()
    {
        if (m_unitPlayer.PlayerData?.twinEnergyBolts == true) yield return TwinEnergyAttack();
        else if (useAttackTimeline) yield return StartCoroutine(TimelineAttack());
        else yield return StartCoroutine(FlowAttack());

        // 일반 공격으로 AP를 모아 스킬을 쓰는 구조
        if (m_unitPlayer.PlayerData != null) m_unitPlayer.GainAP(m_unitPlayer.PlayerData.apGainOnAttack);

        yield return new WaitForSeconds(0.15f);
        EndTurn();
    }

    private IEnumerator TwinEnergyAttack()
    {
        Quaternion homeRotation = transform.rotation;
        yield return FaceTarget("공격!");

        Animator anim = GetComponentInChildren<Animator>();
        float previousSpeed = anim != null ? anim.speed : 1f;
        if (anim != null)
        {
            anim.speed = attackAnimSpeed;
            anim.SetTrigger("DoAttack");
        }

        int damage = BattleDamage.Outgoing(m_unitPlayer, 1f, DamageSource.Attack);
        int firstDamage = (damage + 1) / 2;
        yield return WaitForRelease(anim, TeresAttack1State, 0.4f);
        Coroutine first = StartCoroutine(FireEnergyBall(anim, HumanBodyBones.RightHand, firstDamage));
        yield return WaitForRelease(anim, TeresAttack2State, 0.4f);
        Coroutine second = StartCoroutine(FireEnergyBall(anim, HumanBodyBones.LeftHand, damage - firstDamage));
        yield return first;
        yield return second;

        if (anim != null) anim.speed = previousSpeed;
        yield return transform.DORotateQuaternion(GetHomeFacingRotation(transform.position, homeRotation), attackReturnTime).WaitForCompletion();
    }

    private static IEnumerator WaitForRelease(Animator anim, int stateHash, float releasePoint)
    {
        if (anim == null || !anim.HasState(0, stateHash)) yield break;
        float deadline = Time.time + 2f;
        while (anim != null && Time.time < deadline)
        {
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash == stateHash && state.normalizedTime >= releasePoint) yield break;
            if (anim.IsInTransition(0))
            {
                var next = anim.GetNextAnimatorStateInfo(0);
                if (next.fullPathHash == stateHash && next.normalizedTime >= releasePoint) yield break;
            }
            yield return null;
        }
    }

    private IEnumerator FireEnergyBall(Animator anim, HumanBodyBones hand, int damage)
    {
        UnitController target = m_unitEnemy;
        if (target == null) yield break;
        yield return BattleMagicFx.Fly(GetCastOrigin(GetCastHand(anim, hand)), target.transform, null);
        ApplyMagicDamage(target, damage, Color.white, 0.7f);
    }

    private static Transform GetCastHand(Animator anim, HumanBodyBones hand) =>
        anim != null && anim.isHuman ? anim.GetBoneTransform(hand) : null;

    private Vector3 GetCastOrigin(Transform hand)
    {
        Vector3 origin = hand != null ? hand.position : transform.position + Vector3.up * 1.2f;
        return origin + transform.forward * 0.15f;
    }

    private IEnumerator ResolveSkillHit(BattleSkill skill, int damage, bool finalHit)
    {
        if (skill.delivery == BattleSkillDelivery.Melee)
        {
            yield return HitEnemy(damage, skill.strongHit && finalHit, !finalHit);
            yield break;
        }

        UnitController target = m_unitEnemy;
        if (target == null || target.currentHP <= 0) yield break;
        if (skill.delivery == BattleSkillDelivery.Fireball)
        {
            Animator anim = GetComponentInChildren<Animator>();
            yield return BattleMagicFx.Fly(GetCastOrigin(GetCastHand(anim, HumanBodyBones.RightHand)), target.transform, skill.projectilePrefab);
            if (target == null || target.currentHP <= 0) yield break;
            BattleMagicFx.FireImpact(target.transform);
            if (ApplyMagicDamage(target, damage, BattleMagicFx.FireColor, 1.25f, spell: true))
                target.ApplyBurn(Mathf.Max(1, Mathf.RoundToInt(damage * 0.25f)), 3);
        }
        else if (skill.delivery == BattleSkillDelivery.Lightning)
        {
            BattleMagicFx.StrikeLightning(target.transform);
            if (ApplyMagicDamage(target, damage, BattleMagicFx.LightningColor, 1.6f))
            {
                target.ApplyShock();
                BattleManager.Instance?.RefreshTurnOrder();
            }
        }
    }

    private static bool ApplyMagicDamage(UnitController target, int damage, Color color, float scale, bool spell = false)
    {
        if (target == null || target.currentHP <= 0) return false;
        HitSparkFx.MagicImpact(BattleMagicFx.ImpactPoint(target.transform), color, scale, spell);
        BattleCameraManager.Instance?.Shake(0.09f * scale, 0.22f);
        return damage > 0 && !target.TakeDamage(damage);
    }

    /// <summary>
    /// 끊김 없는 일반 공격: 몬스터를 봄 → 돌진 → 베기 → 타격(데미지·흔들림·히트스톱·몬스터 밀림) → 자세를 거둠 → 복귀.
    /// 각 단계가 끝나는 순간 다음 단계가 시작되므로 멈춰 서 있는 구간이 없습니다.
    /// </summary>
    private IEnumerator FlowAttack()
    {
        Vector3 home = m_unitPlayer.originalPosition;
        Quaternion homeRotation = transform.rotation;

        // 1~2. 몬스터를 보고 돌진
        yield return StartCoroutine(FaceAndDash("공격!"));

        // 3. 베기: 도착하자마자 공격 모션 (조금 빠르게 재생해 준비 동작이 늘어지지 않게)
        Animator anim = GetComponentInChildren<Animator>();
        float prevSpeed = anim != null ? anim.speed : 1f;
        if (anim != null)
        {
            anim.speed = attackAnimSpeed;
            anim.SetTrigger("DoAttack");
        }
        yield return new WaitForSeconds(attackHitDelay / attackAnimSpeed);

        // 4. 타격 순간
        int damage = BattleDamage.Outgoing(m_unitPlayer, 1f, DamageSource.Attack);
        yield return StartCoroutine(HitEnemy(damage, strong: false));

        // 5. 자세를 거두며 복귀 (모션의 끝부분과 돌아가는 움직임이 겹치게 해서 멈춤 없이)
        yield return new WaitForSeconds(attackRecoverTime / attackAnimSpeed * 0.6f);
        yield return StartCoroutine(ReturnHome(home, homeRotation));
        if (anim != null) anim.speed = prevSpeed;
    }

    // ==========================================
    // 공격·스킬 공용 단계
    // ==========================================
    private IEnumerator FaceTarget(string notice)
    {
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.ShowActionNotification(notice);
            StartCoroutine(HideNotificationAfter(0.6f));
        }

        Vector3 toEnemy = m_unitEnemy.transform.position - transform.position;
        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude > 0.0001f)
            transform.DORotateQuaternion(Quaternion.LookRotation(toEnemy), attackStartDelay);
        yield return new WaitForSeconds(attackStartDelay);
    }

    /// <summary>적을 보고, 스킬이나 기본 공격에 맞는 거리까지 접근합니다.</summary>
    private IEnumerator FaceAndDash(string notice, Animator dashAnimator = null, float? stopDistance = null)
    {
        yield return FaceTarget(notice);

        Transform p = transform;
        Transform enemy = m_unitEnemy.transform;
        Vector3 toEnemy = enemy.position - p.position;
        toEnemy.y = 0f;
        float approachReach = stopDistance ?? attackReach;
        if (toEnemy.magnitude > approachReach)
        {
            if (dashAnimator != null && dashAnimator.HasState(0, DavidSkillDashState))
                dashAnimator.CrossFadeInFixedTime(DavidSkillDashState, SkillBlendTime, 0, 0f);

            Vector3 destination = enemy.position - toEnemy.normalized * approachReach;
            destination.y = p.position.y;
            yield return p.DOMove(destination, attackDashTime).SetEase(Ease.OutQuad).WaitForCompletion();
        }
    }

    /// <summary>
    /// 타격 순간: 계산한 피해 + 흔들림 + 몬스터 밀림 + 히트스톱.
    /// strong이면(스킬 2) 맞은 자리에서 공간 뒤틀림 고리가 터지고 흔들림·히트스톱이 커집니다.
    /// </summary>
    private IEnumerator HitEnemy(int damage, bool strong, bool lightImpact = false)
    {
        if (m_unitEnemy == null || m_unitEnemy.currentHP <= 0) yield break;

        Transform enemy = m_unitEnemy.transform;

        m_unitEnemy.TakeDamage(damage);
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.Shake(strong ? 0.25f : 0.12f, strong ? 0.4f : 0.25f);

        Vector3 push = enemy.position - transform.position;
        push.y = 0f;
        enemy.DOPunchPosition(push.normalized * (strong ? 0.4f : 0.2f), 0.3f, 6, 0.5f);

        if (strong)
        {
            BattleCameraManager.Instance?.PulseFov(-3.8f, 0.28f);
            Vector3 hitPoint = enemy.position + Vector3.up * 1.2f;
            SpaceWarpEffect.Ripple(Camera.main, hitPoint, 0.15f, 0.5f);
            DistortionWave.Play(hitPoint, DistortionWave.Facing.Camera, maxRadius: 4f, duration: 0.5f, strength: 0.09f, ringWidth: 0.14f);
        }

        Time.timeScale = 0.05f;
        float hitStop = attackHitStop;
        if (strong) hitStop *= 2f;
        else if (lightImpact) hitStop *= 0.5f;
        yield return new WaitForSecondsRealtime(hitStop);
        Time.timeScale = 1f;
    }

    /// <summary>제자리로 돌아가며, 적이 살아 있으면 허공이 아닌 적을 계속 바라봅니다.</summary>
    private IEnumerator ReturnHome(Vector3 home, Quaternion homeRotation)
    {
        transform.DORotateQuaternion(GetHomeFacingRotation(home, homeRotation), attackReturnTime);
        yield return transform.DOMove(home, attackReturnTime).SetEase(Ease.InOutQuad).WaitForCompletion();
    }

    private Quaternion GetHomeFacingRotation(Vector3 fromPos, Quaternion fallback)
    {
        UnitController target = m_unitEnemy != null && m_unitEnemy.currentHP > 0
            ? m_unitEnemy
            : BattleManager.Instance?.CurrentTarget;
        if (target != null && target.currentHP > 0)
        {
            Vector3 toTarget = target.transform.position - fromPos;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0001f)
                return Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        }
        return fallback;
    }

    /// <summary>예전 방식: "공격합니다!" 2초 → PlayerAttack 타임라인(돌진·공격·데미지·복귀 시그널)</summary>
    private IEnumerator TimelineAttack()
    {
        BattleUIManager.Instance.ShowActionNotification("공격합니다!");
        yield return new WaitForSeconds(2.0f);
        BattleUIManager.Instance.HideActionNotification();

        PlayableDirector attackTimeline = BattleManager.Instance.playerAttackDirector;
        if (attackTimeline != null && attackTimeline.playableAsset != null)
        {
            attackTimeline.Play();
            yield return null;
            yield return new WaitUntil(() => attackTimeline.state != PlayState.Playing);
        }
        else
        {
            Debug.LogError("플레이어 공격 타임라인이 연결되지 않았습니다.");
        }
    }

    private IEnumerator HideNotificationAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
    }

    // 안내 문구를 잠시 뒤 숨깁니다. 그 사이 행동을 골랐다면(다른 문구가 떠 있으므로) 건드리지 않습니다.
    private IEnumerator HideNotificationWhileMyTurn(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (isMyTurn && BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
    }

    private void DisableButtonsAndHideUI()
    {
        m_freeAim?.ForceCancel();
        isMyTurn = false;
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.ClosePlayerCommands();
    }

    /// <summary>BattleManager에 턴 종료를 알립니다. 콜백은 한 번만 호출되도록 비운 뒤 실행합니다.</summary>
    private void EndTurn()
    {
        m_freeAim?.ForceCancel();
        isMyTurn = false;
        System.Action callback = turnFinishedCallback;
        turnFinishedCallback = null;
        callback?.Invoke();
    }

    private void OnFreeAimTargetChanged(UnitController nextEnemy)
    {
        if (nextEnemy != null) m_unitEnemy = nextEnemy;
    }

    private void OnFreeAimAllEnemiesDefeated()
    {
        DisableButtonsAndHideUI();
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();
        EndTurn();
    }

    // ==========================================
    // [2] 키보드 입력 + 적 턴 방어
    // ==========================================
    private void Update()
    {
        if (isMyTurn)
        {
            var menu = BattleUIManager.Instance != null ? BattleUIManager.Instance.SkillMenu : null;
            if (menu != null && menu.IsOpen)
            {
                if (Keyboard.current != null) menu.ReadInput(Keyboard.current);
                return;
            }

            Mouse mouse = Mouse.current;
            if (m_freeAim != null && mouse != null)
            {
                bool rightHeld = mouse.rightButton.isPressed;
                if (!rightHeld) m_waitFreeAimRelease = false;

                bool escapePressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
                if (escapePressed && m_freeAim.IsAiming)
                {
                    m_waitFreeAimRelease = rightHeld;
                    m_freeAim.EndAim(restoreCommands: true);
                    return;
                }

                if (rightHeld && !m_waitFreeAimRelease)
                {
                    if (!m_freeAim.IsAiming && m_unitEnemy != null)
                        m_freeAim.BeginAim(m_unitEnemy);
                    if (m_freeAim.IsAiming)
                    {
                        m_freeAim.TickAim(mouse, OnFreeAimTargetChanged, OnFreeAimAllEnemiesDefeated);
                        return;
                    }
                }
                else if (m_freeAim.IsAiming)
                {
                    m_freeAim.EndAim(restoreCommands: true);
                    return;
                }
            }

            if (Keyboard.current == null) return;
            if (Keyboard.current.eKey.wasPressedThisFrame) OnSkillCommand();
            else if (Keyboard.current.fKey.wasPressedThisFrame) OnAttackCommand();
        }
        else if (isDefendingMode)
        {
            if (Keyboard.current == null) return;
            if (Keyboard.current.eKey.wasPressedThisFrame) OnParryCommand();
            else if (Keyboard.current.qKey.wasPressedThisFrame) OnDodgeCommand();
        }
    }

    /// <summary>패링 시도 (E 키 / 패링 버튼)</summary>
    public void OnParryCommand()
    {
        float now = Time.unscaledTime; // 배속(슬로우 모션)에 영향받지 않는 현실 시간 기준
        if (!isDefendingMode || now < m_inputLockedUntil) return;

        m_parryPressTime = now;
        m_dodgePressTime = float.NegativeInfinity;
        m_inputLockedUntil = now + parryWindow + whiffLockout; // 타격으로 소비되면 바로 풀림

        TriggerDefenseAttemptMotion(isParry: true);
    }

    /// <summary>회피 시도 (Q 키 / 회피 버튼)</summary>
    public void OnDodgeCommand()
    {
        float now = Time.unscaledTime;
        if (!isDefendingMode || now < m_inputLockedUntil) return;

        m_dodgePressTime = now;
        m_parryPressTime = float.NegativeInfinity;
        m_inputLockedUntil = now + dodgeWindow + whiffLockout;

        TriggerDefenseAttemptMotion(isParry: false);
    }

    private void TriggerDefenseAttemptMotion(bool isParry)
    {
        if (m_defendPartyWide && BattleManager.Instance != null)
        {
            foreach (UnitController ally in BattleManager.Instance.PlayerUnits)
            {
                if (ally == null || ally.currentHP <= 0) continue;
                var motion = ally.GetComponent<BattleDefenseMotion>();
                if (motion == null) continue;
                if (isParry) motion.PlayParryAttempt(m_defendAttacker);
                else motion.PlayDodge(m_defendAttacker);
            }
            return;
        }

        if (m_defenseMotion == null) return;
        if (isParry) m_defenseMotion.PlayParryAttempt(m_defendAttacker);
        else m_defenseMotion.PlayDodge(m_defendAttacker);
    }

    /// <summary>적이 공격을 시작할 때 호출합니다. 방어 입력을 받기 시작하고, 회피/패링 버튼을 이 유닛에 연결합니다.</summary>
    public void EnableDefenseMode() => EnableDefenseMode(null, false);

    /// <summary>공격하는 적과 전체 공격 여부를 함께 전달받아 방어 모션과 입력을 켭니다.</summary>
    public void EnableDefenseMode(Transform attacker, bool partyWide)
    {
        isDefendingMode = true;
        m_defendAttacker = attacker;
        m_defendPartyWide = partyWide;
        m_parryPressTime = float.NegativeInfinity;
        m_dodgePressTime = float.NegativeInfinity;
        m_inputLockedUntil = float.NegativeInfinity;

        if (BattleUIManager.Instance != null) BattleUIManager.Instance.BindDefenseCommands(OnParryCommand, OnDodgeCommand);
    }

    /// <summary>적의 공격이 끝나면 호출합니다. 방어 입력을 받지 않습니다.</summary>
    public void DisableDefenseMode()
    {
        isDefendingMode = false;
        m_defendAttacker = null;
        m_defendPartyWide = false;
    }

    /// <summary>패턴이 없는 몬스터의 기본 공격(EnemyAttack 타임라인)용: 패링·회피 모두 가능한 타격으로 판정합니다.</summary>
    public EnemyBattleController.QTEResult GetCurrentDefenseResult() => ResolveIncomingHit(true, true);

    /// <summary>
    /// 적의 타격 순간에 호출합니다. 직전에 누른 입력이 창 안에 있으면 성공으로 판정하고 그 입력을 소비합니다.
    /// 성공하면 입력 잠금이 풀려 다음 타를 바로 막을 수 있습니다.
    /// </summary>
    public EnemyBattleController.QTEResult ResolveIncomingHit(bool parryable, bool dodgeable)
    {
        float now = Time.unscaledTime;

        if (parryable && now - m_parryPressTime <= parryWindow)
        {
            m_parryPressTime = float.NegativeInfinity;
            m_inputLockedUntil = now;
            return EnemyBattleController.QTEResult.Parried;
        }
        if (dodgeable && now - m_dodgePressTime <= dodgeWindow)
        {
            m_dodgePressTime = float.NegativeInfinity;
            m_inputLockedUntil = now;
            return EnemyBattleController.QTEResult.Dodged;
        }
        return EnemyBattleController.QTEResult.None;
    }
}
