using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.EventSystems;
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

    private const float SkillBlendTime = 0.12f;
    private const float MovingSkillHitDistance = 1.1f;
    private const float MinimumSkillDistance = 0.8f;
    private static readonly int DavidSkillDashState = Animator.StringToHash("Base Layer.David@SkillDash");
    private static readonly int DavidCombatIdleState = Animator.StringToHash("Base Layer.David@CombatIdle");
    private static readonly int TeresAttack1State = Animator.StringToHash("Base Layer.Teres@Attack1");
    private static readonly int TeresAttack2State = Animator.StringToHash("Base Layer.Teres@Attack2");

    private enum PendingActionKind { None, Attack, Skill, Item }

    private float m_parryPressTime = float.NegativeInfinity;
    private float m_dodgePressTime = float.NegativeInfinity;
    private float m_inputLockedUntil = float.NegativeInfinity;
    private bool isDefendingMode = false;
    private Transform m_defendAttacker;
    private bool m_defendPartyWide;

    private PendingActionKind m_pendingKind = PendingActionKind.None;
    private BattleSkill m_pendingSkill;
    private BattleItemType m_pendingItem;
    private bool m_pendingAllyTarget;
    private Color m_pendingAccent = Color.white;
    private int m_targetIndex;
    private int m_targetOpenedFrame = -1;
    private readonly List<UnitController> m_targetCandidates = new List<UnitController>(4);
    private readonly RaycastHit[] m_targetPickHits = new RaycastHit[16];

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
        ClearTargetSelectionState();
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
            BattleUIManager.Instance.OpenPlayerCommands(OnAttackCommand, OnSkillCommand, OnItemCommand);
    }

    /// <summary>전투 아이템 선택창을 엽니다 (Q 키 / 아이템 버튼).</summary>
    public void OnItemCommand()
    {
        if (!isMyTurn || BattleUIManager.Instance == null) return;
        BattleUIManager.Instance.OpenItemMenu(OnBattleItemPicked, OnSubMenuCancelled);
    }

    private void OnSubMenuCancelled()
    {
        if (!isMyTurn) return;
        if (BattleCameraManager.Instance != null && m_unitEnemy != null)
            BattleCameraManager.Instance.SetPlayerBackView(m_unitPlayer.transform, m_unitEnemy.transform);
        BattleUIManager.Instance?.OpenPlayerCommands(OnAttackCommand, OnSkillCommand, OnItemCommand);
    }

    private void OnBattleItemPicked(BattleItemType itemType)
    {
        if (!isMyTurn) return;
        bool needDead = BattleItemCatalog.TargetsDeadAlly(itemType);
        CollectAllyCandidates(needDead);
        if (m_targetCandidates.Count == 0)
        {
            OnSubMenuCancelled();
            return;
        }

        int preferredIndex = FindPreferredItemTargetIndex(itemType);
        int count = GameManager.Instance != null ? GameManager.Instance.GetItemCount(itemType) : 0;
        string summary = $"{BattleItemCatalog.GetDisplayName(itemType)}  ·  남은 수량 x{count}";
        BeginTargetSelection(
            PendingActionKind.Item,
            summary,
            BattleItemCatalog.GetAccentColor(itemType),
            allySide: true,
            preferredIndex,
            skill: null,
            itemType: itemType);
    }

    private void UseBattleItem(BattleItemType itemType, UnitController target)
    {
        if (!isMyTurn || target == null) return;
        bool needDead = BattleItemCatalog.TargetsDeadAlly(itemType);
        if (needDead ? target.currentHP > 0 : target.currentHP <= 0) return;

        var gm = GameManager.Instance;
        if (gm == null || !gm.TryConsumeItem(itemType)) return;

        DisableButtonsAndHideUI();

        string notice = string.Empty;
        switch (itemType)
        {
            case BattleItemType.HealPotion:
            {
                int amount = Mathf.Max(1, Mathf.RoundToInt(target.maxHP * 0.50f));
                target.Heal(amount);
                BattleMagicFx.HealPulse(target.transform);
                notice = $"{target.unitName} 체력 +{amount} 회복!";
                break;
            }
            case BattleItemType.RevivePotion:
            {
                int amount = Mathf.Max(1, Mathf.RoundToInt(target.maxHP * 0.30f));
                target.Revive(amount);
                BattleMagicFx.HealPulse(target.transform, revive: true);
                notice = $"{target.unitName} 부활! (HP +{amount})";
                break;
            }
            case BattleItemType.ManaPotion:
            {
                target.GainAP(5);
                BattleMagicFx.ManaPulse(target.transform);
                BattleUIManager.Instance?.ShowWorldPopup(target, "+5 AP", BattlePopupKind.Mana);
                notice = $"{target.unitName} AP +5 회복!";
                break;
            }
        }

        if (BattleCameraManager.Instance != null)
        {
            Transform enemyRef = m_unitEnemy != null ? m_unitEnemy.transform : transform;
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.AllyTarget, target.transform, enemyRef);
        }
        if (BattleUIManager.Instance != null && !string.IsNullOrEmpty(notice))
            BattleUIManager.Instance.ShowActionNotification(notice);

        StartCoroutine(FinishTimedActionRoutine(0.6f));
    }

    private IEnumerator FinishTimedActionRoutine(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (BattleUIManager.Instance != null)
            BattleUIManager.Instance.HideActionNotification();
        EndTurn();
    }

    /// <summary>일반 공격 (F 키 / 공격 버튼 → 적 대상 선택 진입)</summary>
    public void OnAttackCommand()
    {
        if (!isMyTurn || m_pendingKind != PendingActionKind.None) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }

        CollectEnemyCandidates();
        if (m_targetCandidates.Count == 0) { EndTurn(); return; }

        int preferred = Mathf.Max(0, m_targetCandidates.IndexOf(m_unitEnemy));
        BeginTargetSelection(
            PendingActionKind.Attack,
            $"일반 공격  ·  기본 피해 {BattleDamage.Outgoing(m_unitPlayer, 1f, DamageSource.Attack)}",
            new Color(0.92f, 0.34f, 0.36f, 1f),
            allySide: false,
            preferred,
            skill: null,
            itemType: default);
    }

    /// <summary>현재 캐릭터의 스킬 선택창을 엽니다.</summary>
    public void OnSkillCommand()
    {
        if (isMyTurn && m_pendingKind == PendingActionKind.None && BattleUIManager.Instance != null)
            BattleUIManager.Instance.OpenSkillMenu(m_unitPlayer, TryStartSkill);
    }

    /// <summary>지정한 전투 슬롯에 장착된 스킬을 대상으로 지정합니다.</summary>
    public void TryStartSkill(int index)
    {
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }

        BattleSkill skill = GameManager.Instance?.GetEquippedSkill(m_unitPlayer.PlayerData, index);
        if (skill == null) return;

        if (m_unitPlayer.currentAP < skill.apCost)
        {
            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowActionNotification($"AP가 부족합니다 ({skill.displayName}: 필요 {skill.apCost})");
                StartCoroutine(HideNotificationWhileMyTurn(1.2f));
            }
            return;
        }

        bool isSelf = skill.delivery == BattleSkillDelivery.SelfBuff;
        bool isAllyHeal = skill.delivery == BattleSkillDelivery.AllyHeal;
        bool allySide = isSelf || isAllyHeal;

        m_targetCandidates.Clear();
        int preferredIndex = 0;
        if (isSelf)
        {
            m_targetCandidates.Add(m_unitPlayer);
        }
        else if (isAllyHeal)
        {
            CollectAllyCandidates(needDead: false);
            preferredIndex = FindLowestHpAllyIndex();
        }
        else
        {
            CollectEnemyCandidates();
            preferredIndex = Mathf.Max(0, m_targetCandidates.IndexOf(m_unitEnemy));
        }

        if (m_targetCandidates.Count == 0) return;

        BattleUIManager.Instance?.SkillMenu?.Close();
        BeginTargetSelection(
            PendingActionKind.Skill,
            $"{skill.displayName}  ·  AP {skill.apCost}",
            GetSkillTargetColor(skill),
            allySide,
            preferredIndex,
            skill,
            itemType: default);
    }

    private void StartAllyHealSkill(BattleSkill skill, UnitController ally)
    {
        if (!isMyTurn || ally == null || ally.currentHP <= 0) return;
        if (!m_unitPlayer.ConsumeAP(skill.apCost)) return;

        DisableButtonsAndHideUI();
        if (BattleCameraManager.Instance != null)
        {
            Transform enemyRef = m_unitEnemy != null ? m_unitEnemy.transform : transform;
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.AllyTarget, ally.transform, enemyRef);
        }
        StartCoroutine(AllyHealRoutine(skill, ally));
    }

    private IEnumerator AllyHealRoutine(BattleSkill skill, UnitController ally)
    {
        Quaternion homeRotation = transform.rotation;
        if (ally != m_unitPlayer)
        {
            Vector3 dir = ally.transform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                yield return transform.DORotateQuaternion(Quaternion.LookRotation(dir), 0.2f).WaitForCompletion();
        }

        BattleUIManager.Instance?.ShowActionNotification($"{skill.displayName}!");

        var ui = BattleUIManager.Instance;
        var timing = ui != null ? ui.SkillTiming : null;
        bool perfectTiming = false;
        if (timing != null)
        {
            activeSkillTiming = timing;
            yield return timing.Play(skill);
            activeSkillTiming = null;
            perfectTiming = timing.Succeeded;
        }

        float ratio = perfectTiming && skill.perfectHealMaxHpRatio > 0f ? skill.perfectHealMaxHpRatio : skill.healMaxHpRatio;
        int turns = skill.healTurns > 0 ? skill.healTurns : 3;
        ally.ApplyRegen(turns, ratio);
        BattleMagicFx.HealPulse(ally.transform);
        BattleUIManager.Instance?.ShowActionNotification($"{ally.unitName} 지속 회복 ({turns}턴 · 매 턴 {Mathf.RoundToInt(ratio * 100f)}%)");

        yield return transform.DORotateQuaternion(GetHomeFacingRotation(transform.position, homeRotation), 0.25f).WaitForCompletion();
        yield return new WaitForSeconds(0.55f);
        BattleUIManager.Instance?.HideActionNotification();
        EndTurn();
    }

    /// <summary>
    /// 스킬: 몬스터를 봄 → 돌진 → 스킬 모션(데이터의 clip을 코드로 직접 재생) → 타격 → 복귀 → 턴 종료.
    /// 모션이 비어 있으면 일반 공격 모션으로 대신합니다. strongHit이면 타격 때 공간 뒤틀림이 함께 나옵니다.
    /// </summary>
    private IEnumerator SkillRoutine(BattleSkill skill)
    {
        if (skill.delivery == BattleSkillDelivery.SelfBuff)
        {
            BattleUIManager.Instance?.ShowActionNotification($"{skill.displayName}!");
            var buffUi = BattleUIManager.Instance;
            var buffTiming = buffUi != null ? buffUi.SkillTiming : null;
            bool buffPerfect = false;
            if (buffTiming != null)
            {
                activeSkillTiming = buffTiming;
                yield return buffTiming.Play(skill);
                activeSkillTiming = null;
                buffPerfect = buffTiming.Succeeded;
            }

            float ratio = buffPerfect && skill.perfectPowerBuffRatio > 0f ? skill.perfectPowerBuffRatio : skill.powerBuffRatio;
            int turns = buffPerfect && skill.perfectPowerBuffTurns > 0 ? skill.perfectPowerBuffTurns : skill.powerBuffTurns;
            m_unitPlayer.ApplyAttackBuff(ratio, turns);
            BattleSwordFx.FlameBodyBuff(m_unitPlayer.transform);
            BattleUIManager.Instance?.ShowActionNotification($"{skill.displayName}! 공격력 +{Mathf.RoundToInt(ratio * 100f)}% ({turns}턴)");
            yield return new WaitForSeconds(0.75f);
            BattleUIManager.Instance?.HideActionNotification();
            EndTurn();
            yield break;
        }

        AnimationClip clip = skill.clip;
        float[] hitPoints = skill.comboHitPoints is { Length: > 0 }
            ? (float[])skill.comboHitPoints.Clone()
            : new[] { skill.hitPoint };
        System.Array.Sort(hitPoints);
        float skillAnimSpeed = skill.animSpeed > 0f ? skill.animSpeed : 1f;
        float activeMultiplier = skill.damageMultiplier;
        if (skill.shockedDamageMultiplier > activeMultiplier && m_unitEnemy != null && m_unitEnemy.IsShocked)
            activeMultiplier = skill.shockedDamageMultiplier;
        int damage = BattleDamage.Outgoing(m_unitPlayer, activeMultiplier, DamageSource.Skill, out bool skillCrit);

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
        bool perfectTiming = false;
        if (timing != null)
        {
            activeSkillTiming = timing;
            yield return timing.Play(skill);
            activeSkillTiming = null;
            perfectTiming = timing != null && timing.Succeeded;
            if (perfectTiming && skill.perfectDamageMultiplier > 1f)
                damage = Mathf.RoundToInt(damage * skill.perfectDamageMultiplier);
            if (perfectTiming && skill.perfectApGain > 0)
                m_unitPlayer.GainAP(skill.perfectApGain);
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
            yield return PlaySkillHits(skill, duration, hitPoints, damage, skill.advanceOverClip, perfectTiming, skillCrit);
            anim.speed = previousSpeed;
            if (BattleManager.Instance?.IsVictoryTriggered == true)
            {
                EndTurn();
                yield break;
            }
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
            yield return PlaySkillHits(skill, duration, hitPoints, damage, perfectTiming: perfectTiming, isCritical: skillCrit);

            if (graph.IsValid()) graph.Destroy();
            anim.applyRootMotion = prevRootMotion;
            if (BattleManager.Instance?.IsVictoryTriggered == true)
            {
                EndTurn();
                yield break;
            }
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
            yield return ResolveSkillHit(skill, damage, finalHit: true, perfectTiming: perfectTiming, isCritical: skillCrit);
            if (BattleManager.Instance?.IsVictoryTriggered == true)
            {
                if (anim != null) anim.speed = prevSpeed;
                EndTurn();
                yield break;
            }
            yield return new WaitForSeconds(attackRecoverTime / attackAnimSpeed * 0.6f);
            if (anim != null) anim.speed = prevSpeed;
        }

        yield return StartCoroutine(ReturnHome(home, homeRotation));

        if (BattleManager.Instance?.IsVictoryTriggered != true)
            yield return new WaitForSeconds(0.15f);
        EndTurn();
    }

    private IEnumerator PlaySkillHits(BattleSkill skill, float duration, float[] hitPoints, int totalDamage,
        AnimationCurve advance = null, bool perfectTiming = false, bool isCritical = false)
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
        bool isMeleeSkill = skill.delivery == BattleSkillDelivery.Melee && m_unitPlayer.PlayerData?.twinEnergyBolts != true;
        if (isMeleeSkill)
        {
            Color trailColor = skill.strongHit ? BattleSwordFx.SkillCrimsonColor : BattleSwordFx.SkillGoldColor;
            BattleSwordFx.BladeIgnite(transform, skill.strongHit);
            BattleSwordFx.AttachBladeTrail(transform, duration * recoveryPoint, empowered: true, trailColor, BattleSwordFx.SteelCoreColor);
        }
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
                int hitIndex = nextHit;
                int damage = damagePerHit + (hitIndex >= hitPoints.Length - remainder ? 1 : 0);
                bool finalHit = ++nextHit == hitPoints.Length;
                if (damage > 0)
                    yield return ResolveSkillHit(skill, damage, finalHit, hitIndex, perfectTiming, isCritical);
                if (BattleManager.Instance?.IsVictoryTriggered == true) yield break;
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

        if (BattleManager.Instance?.IsVictoryTriggered != true)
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

        int damage = BattleDamage.Outgoing(m_unitPlayer, 1f, DamageSource.Attack, out bool attackCrit);
        int firstDamage = (damage + 1) / 2;
        yield return WaitForRelease(anim, TeresAttack1State, 0.4f);
        Coroutine first = StartCoroutine(FireEnergyBall(anim, HumanBodyBones.RightHand, firstDamage, attackCrit));
        yield return WaitForRelease(anim, TeresAttack2State, 0.4f);
        Coroutine second = StartCoroutine(FireEnergyBall(anim, HumanBodyBones.LeftHand, damage - firstDamage, attackCrit));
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

    private IEnumerator FireEnergyBall(Animator anim, HumanBodyBones hand, int damage, bool isCritical = false)
    {
        UnitController target = m_unitEnemy;
        if (target == null) yield break;
        yield return BattleMagicFx.Fly(GetCastOrigin(GetCastHand(anim, hand)), target.transform, null);
        ApplyMagicDamage(target, damage, Color.white, 0.7f, spell: false, isCritical: isCritical);
    }

    private static Transform GetCastHand(Animator anim, HumanBodyBones hand) =>
        anim != null && anim.isHuman ? anim.GetBoneTransform(hand) : null;

    private Vector3 GetCastOrigin(Transform hand)
    {
        Vector3 origin = hand != null ? hand.position : transform.position + Vector3.up * 1.2f;
        return origin + transform.forward * 0.15f;
    }

    private IEnumerator ResolveSkillHit(BattleSkill skill, int damage, bool finalHit, int hitIndex = 0, bool perfectTiming = false, bool isCritical = false)
    {
        if (skill.delivery == BattleSkillDelivery.Melee)
        {
            bool shockedBonus = skill.shockedDamageMultiplier > skill.damageMultiplier && m_unitEnemy != null && m_unitEnemy.IsShocked;
            yield return HitEnemy(damage, skill.strongHit && finalHit, !finalHit, hitIndex, empowered: true, crimsonAccent: skill.strongHit, isCritical: isCritical);
            if (skill.perfectApGain > 0 && finalHit && m_unitEnemy != null)
                BattleSwordFx.ElectricThrustImpact(transform.position, m_unitEnemy.transform.position, shockedBonus);
            if (perfectTiming && skill.applyBleedOnPerfect && hitIndex == 0 && m_unitEnemy != null && m_unitEnemy.currentHP > 0)
            {
                m_unitEnemy.ApplyBleed(skill.bleedTurns, skill.bleedDefenseReduction, skill.bleedMaxHpDamageRatio);
                BattleSwordFx.BleedPulse(m_unitEnemy.transform);
            }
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
            if (ApplyMagicDamage(target, damage, BattleMagicFx.FireColor, 1.25f, spell: true, isCritical: isCritical))
            {
                int burnTurns = perfectTiming && skill.perfectBurnTurns > 0
                    ? skill.perfectBurnTurns
                    : (skill.baseBurnTurns > 0 ? skill.baseBurnTurns : 3);
                float burnRatio = skill.burnDamageRatio > 0f ? skill.burnDamageRatio : 0.10f;
                target.ApplyBurn(Mathf.Max(1, Mathf.RoundToInt(damage * burnRatio)), burnTurns);
            }
        }
        else if (skill.delivery == BattleSkillDelivery.Lightning)
        {
            BattleMagicFx.StrikeLightning(target.transform);
            if (ApplyMagicDamage(target, damage, BattleMagicFx.LightningColor, 1.6f, spell: false, isCritical: isCritical))
            {
                target.ApplyShock(skill.baseShockTurns > 0 ? skill.baseShockTurns : 3);
                BattleManager.Instance?.RefreshTurnOrder();
            }
        }
        else if (skill.delivery == BattleSkillDelivery.EarthFury)
        {
            BattleMagicFx.EarthFury(target.transform);
            if (ApplyMagicDamage(target, damage, new Color(0.95f, 0.62f, 0.20f, 1f), 1.9f, spell: true, isCritical: isCritical) &&
                perfectTiming && skill.applyConfusionOnPerfect)
            {
                target.ApplyConfusion(skill.confusionTurns > 0 ? skill.confusionTurns : 3);
                BattleMagicFx.ConfusionPulse(target.transform);
            }
        }
    }

    private static bool ApplyMagicDamage(UnitController target, int damage, Color color, float scale, bool spell = false, bool isCritical = false)
    {
        if (target == null || target.currentHP <= 0) return false;
        HitSparkFx.MagicImpact(BattleMagicFx.ImpactPoint(target.transform), color, scale, spell);
        BattleCameraManager.Instance?.Shake(0.09f * scale, 0.22f);
        return damage > 0 && !target.TakeDamage(damage, ignoreDefense: false, isCritical: isCritical);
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
        BattleSwordFx.AttachBladeTrail(transform, (attackHitDelay + attackRecoverTime * 0.45f) / attackAnimSpeed, empowered: false);
        yield return new WaitForSeconds(attackHitDelay / attackAnimSpeed);

        // 4. 타격 순간
        int damage = BattleDamage.Outgoing(m_unitPlayer, 1f, DamageSource.Attack, out bool flowCrit);
        yield return StartCoroutine(HitEnemy(damage, strong: false, isCritical: flowCrit));
        if (BattleManager.Instance?.IsVictoryTriggered == true)
        {
            if (anim != null) anim.speed = prevSpeed;
            yield break;
        }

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
            if (m_unitPlayer.PlayerData?.twinEnergyBolts != true)
                BattleSwordFx.DashBurst(p);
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
    private IEnumerator HitEnemy(int damage, bool strong, bool lightImpact = false, int comboIndex = 0, bool empowered = false, bool crimsonAccent = false, bool isCritical = false)
    {
        if (m_unitEnemy == null || m_unitEnemy.currentHP <= 0) yield break;

        Transform enemy = m_unitEnemy.transform;

        m_unitEnemy.TakeDamage(damage, ignoreDefense: false, isCritical: isCritical);
        BattleSwordFx.SlashImpact(transform.position, enemy.position, comboIndex, strong, empowered, crimsonAccent);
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

        if (BattleManager.Instance?.IsVictoryTriggered == true)
            yield break; // 막타 직후에는 히트스톱 급정지 대신 BattleManager의 서서히 멈추는 연출로 바로 넘깁니다.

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
        ClearTargetSelectionState();
        isMyTurn = false;
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.ClosePlayerCommands();
    }

    /// <summary>BattleManager에 턴 종료를 알립니다. 콜백은 한 번만 호출되도록 비운 뒤 실행합니다.</summary>
    private void EndTurn()
    {
        m_freeAim?.ForceCancel();
        ClearTargetSelectionState();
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
        if (BattleManager.Instance?.IsVictoryTriggered != true && BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ResetToMainView();
        EndTurn();
    }

    // ==========================================
    // [2] 키보드 입력 + 적 턴 방어
    // ==========================================
    private void Update()
    {
        if (isMyTurn)
        {
            var itemMenu = BattleUIManager.Instance != null ? BattleUIManager.Instance.ItemMenu : null;
            if (itemMenu != null && itemMenu.IsOpen)
            {
                if (Keyboard.current != null) itemMenu.ReadInput(Keyboard.current);
                return;
            }

            var menu = BattleUIManager.Instance != null ? BattleUIManager.Instance.SkillMenu : null;
            if (menu != null && menu.IsOpen)
            {
                if (Keyboard.current != null) menu.ReadInput(Keyboard.current);
                return;
            }

            if (m_pendingKind != PendingActionKind.None)
            {
                TickTargetSelection();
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
            else if (Keyboard.current.qKey.wasPressedThisFrame) OnItemCommand();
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

    // ==========================================
    // [3] 3D 전장 대상 선택 (공격 · 스킬 · 아이템 공용)
    // ==========================================
    private void BeginTargetSelection(
        PendingActionKind kind, string actionSummary, Color accent,
        bool allySide, int preferredIndex, BattleSkill skill, BattleItemType itemType)
    {
        m_pendingKind = kind;
        m_pendingSkill = skill;
        m_pendingItem = itemType;
        m_pendingAllyTarget = allySide;
        m_pendingAccent = accent;
        m_targetOpenedFrame = Time.frameCount;
        m_targetIndex = Mathf.Clamp(preferredIndex, 0, Mathf.Max(0, m_targetCandidates.Count - 1));

        BattleUIManager.Instance?.ShowPlayerActionUI(false);
        UnitController current = m_targetCandidates[m_targetIndex];
        BattleUIManager.Instance?.ShowTargetPrompt(
            actionSummary, current, m_targetCandidates.Count, accent,
            ConfirmTargetSelection, CancelTargetSelection);
        ApplyTargetSelectionVisuals(current);
    }

    private void TickTargetSelection()
    {
        if (Time.frameCount == m_targetOpenedFrame || m_targetCandidates.Count == 0) return;

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
            (mouse != null && mouse.rightButton.wasPressedThisFrame))
        {
            CancelTargetSelection();
            return;
        }

        if (kb != null)
        {
            if (kb.fKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame ||
                kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            {
                ConfirmTargetSelection();
                return;
            }

            if (m_targetCandidates.Count > 1)
            {
                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame)
                    SetSelectedTargetIndex((m_targetIndex - 1 + m_targetCandidates.Count) % m_targetCandidates.Count);
                else if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
                    SetSelectedTargetIndex((m_targetIndex + 1) % m_targetCandidates.Count);
                else if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                    TrySetTargetIndex(0);
                else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
                    TrySetTargetIndex(1);
                else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
                    TrySetTargetIndex(2);
            }
        }

        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            UnitController clicked = TryPickUnitUnderCursor(mouse);
            int idx = clicked != null ? m_targetCandidates.IndexOf(clicked) : -1;
            if (idx >= 0)
            {
                if (idx == m_targetIndex) ConfirmTargetSelection();
                else SetSelectedTargetIndex(idx);
            }
        }
    }

    private void TrySetTargetIndex(int index)
    {
        if (index >= 0 && index < m_targetCandidates.Count)
            SetSelectedTargetIndex(index);
    }

    private void SetSelectedTargetIndex(int index)
    {
        if (index < 0 || index >= m_targetCandidates.Count) return;
        m_targetIndex = index;
        UnitController current = m_targetCandidates[m_targetIndex];
        BattleUIManager.Instance?.UpdateTargetPromptTarget(current, m_targetCandidates.Count, m_pendingAccent);
        ApplyTargetSelectionVisuals(current);
    }

    private void ApplyTargetSelectionVisuals(UnitController target)
    {
        if (target == null) return;
        BattleMagicFx.ShowTargetIndicator(target, m_pendingAccent);

        if (m_pendingAllyTarget)
        {
            if (BattleCameraManager.Instance != null)
            {
                Transform enemyRef = m_unitEnemy != null ? m_unitEnemy.transform : transform;
                BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.AllyTarget, target.transform, enemyRef);
            }
        }
        else
        {
            m_unitEnemy = target;
            if (BattleManager.Instance != null) BattleManager.Instance.CurrentTarget = target;
            BattleUIManager.Instance?.TrackEnemy(target);
            if (BattleCameraManager.Instance != null)
                BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.EnemyTarget, m_unitPlayer.transform, target.transform);
        }
    }

    private void ConfirmTargetSelection()
    {
        if (!isMyTurn || m_pendingKind == PendingActionKind.None || m_targetCandidates.Count == 0) return;

        PendingActionKind kind = m_pendingKind;
        BattleSkill skill = m_pendingSkill;
        BattleItemType item = m_pendingItem;
        UnitController target = m_targetCandidates[Mathf.Clamp(m_targetIndex, 0, m_targetCandidates.Count - 1)];

        ClearTargetSelectionState();
        BattleUIManager.Instance?.HideTargetPrompt();

        if (target == null)
        {
            OnSubMenuCancelled();
            return;
        }

        switch (kind)
        {
            case PendingActionKind.Attack:
                m_unitEnemy = target;
                DisableButtonsAndHideUI();
                BattleCameraManager.Instance?.ShowShot(BattleCameraManager.Shot.TwoShot, m_unitPlayer.transform, target.transform);
                StartCoroutine(AttackRoutine());
                break;

            case PendingActionKind.Skill:
                if (skill == null) { OnSubMenuCancelled(); return; }
                if (skill.delivery == BattleSkillDelivery.AllyHeal)
                {
                    StartAllyHealSkill(skill, target);
                    return;
                }
                if (!m_unitPlayer.ConsumeAP(skill.apCost)) { OnSubMenuCancelled(); return; }
                DisableButtonsAndHideUI();
                if (skill.delivery == BattleSkillDelivery.SelfBuff)
                {
                    Transform refEnemy = m_unitEnemy != null ? m_unitEnemy.transform : transform;
                    BattleCameraManager.Instance?.ShowShot(BattleCameraManager.Shot.SkillSelection, m_unitPlayer.transform, refEnemy);
                }
                else
                {
                    m_unitEnemy = target;
                    BattleCameraManager.Instance?.ShowShot(BattleCameraManager.Shot.TwoShot, m_unitPlayer.transform, target.transform);
                }
                StartCoroutine(SkillRoutine(skill));
                break;

            case PendingActionKind.Item:
                UseBattleItem(item, target);
                break;
        }
    }

    private void CancelTargetSelection()
    {
        if (!isMyTurn || m_pendingKind == PendingActionKind.None) return;

        PendingActionKind previousKind = m_pendingKind;
        ClearTargetSelectionState();
        BattleUIManager.Instance?.HideTargetPrompt();

        if (previousKind == PendingActionKind.Skill)
            OnSkillCommand();
        else if (previousKind == PendingActionKind.Item)
            OnItemCommand();
        else
            OnSubMenuCancelled();
    }

    private void ClearTargetSelectionState()
    {
        m_pendingKind = PendingActionKind.None;
        m_pendingSkill = null;
        m_targetCandidates.Clear();
        BattleMagicFx.HideTargetIndicator();
    }

    private void CollectEnemyCandidates()
    {
        m_targetCandidates.Clear();
        var enemies = BattleManager.Instance != null ? BattleManager.Instance.EnemyUnits : null;
        if (enemies != null)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] != null && enemies[i].currentHP > 0)
                    m_targetCandidates.Add(enemies[i]);
            }
        }
        if (m_targetCandidates.Count == 0 && m_unitEnemy != null && m_unitEnemy.currentHP > 0)
            m_targetCandidates.Add(m_unitEnemy);
    }

    private void CollectAllyCandidates(bool needDead)
    {
        m_targetCandidates.Clear();
        var party = BattleManager.Instance != null ? BattleManager.Instance.PlayerUnits : null;
        if (party == null) return;
        for (int i = 0; i < party.Count; i++)
        {
            UnitController ally = party[i];
            if (ally != null && needDead == (ally.currentHP <= 0))
                m_targetCandidates.Add(ally);
        }
    }

    private int FindPreferredItemTargetIndex(BattleItemType itemType)
    {
        if (itemType == BattleItemType.HealPotion) return FindLowestHpAllyIndex();
        if (itemType == BattleItemType.ManaPotion)
        {
            int best = 0;
            float bestRatio = float.MaxValue;
            for (int i = 0; i < m_targetCandidates.Count; i++)
            {
                UnitController u = m_targetCandidates[i];
                float ratio = u.maxAP > 0 ? (float)u.currentAP / u.maxAP : 1f;
                if (ratio < bestRatio) { bestRatio = ratio; best = i; }
            }
            return best;
        }
        return 0;
    }

    private int FindLowestHpAllyIndex()
    {
        int best = 0;
        float bestRatio = float.MaxValue;
        for (int i = 0; i < m_targetCandidates.Count; i++)
        {
            UnitController u = m_targetCandidates[i];
            float ratio = u.maxHP > 0 ? (float)u.currentHP / u.maxHP : 1f;
            if (ratio < bestRatio) { bestRatio = ratio; best = i; }
        }
        return best;
    }

    private static Color GetSkillTargetColor(BattleSkill skill)
    {
        if (skill == null) return Color.white;
        if (skill.shockedDamageMultiplier > 0f || skill.delivery == BattleSkillDelivery.Lightning)
            return new Color(0.40f, 0.78f, 1.00f, 1f);
        if (skill.delivery == BattleSkillDelivery.Fireball || skill.delivery == BattleSkillDelivery.SelfBuff)
            return new Color(1.00f, 0.56f, 0.22f, 1f);
        if (skill.delivery == BattleSkillDelivery.AllyHeal)
            return new Color(0.38f, 0.90f, 0.64f, 1f);
        if (skill.delivery == BattleSkillDelivery.EarthFury)
            return new Color(0.92f, 0.76f, 0.36f, 1f);
        return new Color(0.91f, 0.30f, 0.38f, 1f);
    }

    private UnitController TryPickUnitUnderCursor(Mouse mouse)
    {
        Camera cam = Camera.main;
        if (cam == null) return null;

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        int hitCount = Physics.RaycastNonAlloc(ray, m_targetPickHits, 100f);
        float bestColliderDist = float.MaxValue;
        UnitController colliderUnit = null;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = m_targetPickHits[i].collider;
            if (col == null) continue;
            UnitController uc = col.GetComponentInParent<UnitController>();
            if (uc != null && m_targetCandidates.Contains(uc) && m_targetPickHits[i].distance < bestColliderDist)
            {
                bestColliderDist = m_targetPickHits[i].distance;
                colliderUnit = uc;
            }
        }
        if (colliderUnit != null) return colliderUnit;

        // 콜라이더가 없는 캐릭터 모델용 거리 기반 보조 판정
        float bestRayDist = 0.85f;
        UnitController best = null;
        for (int i = 0; i < m_targetCandidates.Count; i++)
        {
            UnitController u = m_targetCandidates[i];
            if (u == null) continue;
            Vector3 center = u.transform.position + Vector3.up * 0.95f;
            float along = Vector3.Dot(center - ray.origin, ray.direction);
            if (along < 0f) continue;
            float dist = Vector3.Distance(center, ray.origin + ray.direction * along);
            if (dist < bestRayDist)
            {
                bestRayDist = dist;
                best = u;
            }
        }
        return best;
    }
}
