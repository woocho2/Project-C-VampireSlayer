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
///          스킬 1(E / 스킬 버튼), 스킬 2(R) → AP 소모 → 돌진 → 스킬 모션 → 타격 → 복귀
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
    private System.Action turnFinishedCallback;
    private bool isMyTurn = false;
    private BattleSkillTimingUI activeSkillTiming;

    [Header("방어 판정 (현실 시간/초)")]
    [Tooltip("패링: 타격 직전 이 시간 안에 눌러야 성공")]
    public float parryWindow = 0.3f;
    [Tooltip("회피: 타격 직전 이 시간 안에 눌러야 성공 (패링보다 넉넉함)")]
    public float dodgeWindow = 0.45f;
    [Tooltip("헛누른 뒤 다시 누를 수 없는 시간")]
    public float whiffLockout = 0.4f;

    [Header("AP (행동력)")]
    [Tooltip("스킬 1(E / 스킬 버튼)에 필요한 AP")]
    public int skillAPCost = 2;
    [Tooltip("스킬 2(R 키)에 필요한 AP")]
    public int skill2APCost = 5;
    [Tooltip("일반 공격 후 얻는 AP")]
    public int apGainOnAttack = 1;
    [Tooltip("패링 성공 시 얻는 AP")]
    public int apGainOnParry = 1;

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

    [Header("스킬 (모션은 캐릭터 데이터의 skill1Clip / skill2Clip)")]
    [Tooltip("스킬 1 데미지 = 공격력 × 이 값")]
    public float skill1DamageMultiplier = 2f;
    [Tooltip("스킬 2 데미지 = 공격력 × 이 값")]
    public float skill2DamageMultiplier = 3.5f;
    [Tooltip("스킬 모션 재생 속도. 모션이 길어서 조금 빠르게")]
    public float skillAnimSpeed = 1.3f;

    private const float PerfectSkillDamageMultiplier = 1.5f;

    private bool CanUseSkill => m_unitPlayer != null && m_unitPlayer.currentAP >= skillAPCost;

    private float m_parryPressTime = float.NegativeInfinity;
    private float m_dodgePressTime = float.NegativeInfinity;
    private float m_inputLockedUntil = float.NegativeInfinity;
    private bool isDefendingMode = false;

    private void Awake()
    {
        m_unitPlayer = GetComponent<UnitController>();
    }

    private void OnDisable()
    {
        if (activeSkillTiming != null) activeSkillTiming.Cancel();
        activeSkillTiming = null;
    }

    // ==========================================
    // [1] 내 턴
    // ==========================================
    /// <summary>BattleManager가 이 유닛의 차례에 호출합니다. 행동 패널을 열고 버튼을 이 유닛에 연결합니다.</summary>
    public void StartTurn(UnitController enemy, System.Action onTurnFinished)
    {
        m_unitEnemy = enemy;
        turnFinishedCallback = onTurnFinished;
        isMyTurn = true;

        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.btn_attack.onClick.RemoveAllListeners();
            BattleUIManager.Instance.btn_attack.onClick.AddListener(OnAttackCommand);
            BattleUIManager.Instance.btn_attack.interactable = true;

            BattleUIManager.Instance.btn_skill.onClick.RemoveAllListeners();
            BattleUIManager.Instance.btn_skill.onClick.AddListener(OnSkillCommand);
            BattleUIManager.Instance.btn_skill.interactable = CanUseSkill; // AP가 부족하면 스킬 버튼 비활성화

            BattleUIManager.Instance.ShowPlayerActionUI(true, true);
        }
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

    /// <summary>스킬 1 (E 키 / 스킬 버튼)</summary>
    public void OnSkillCommand() => TryStartSkill(1);

    /// <summary>스킬 2 (R 키)</summary>
    public void OnSkill2Command() => TryStartSkill(2);

    private void TryStartSkill(int skill)
    {
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }

        // AP가 부족하면 턴을 소모하지 않고 알려만 줍니다.
        int cost = skill == 1 ? skillAPCost : skill2APCost;
        if (!m_unitPlayer.ConsumeAP(cost))
        {
            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowActionNotification($"AP가 부족합니다 (스킬 {skill}: 필요 {cost})");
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
    /// 스킬: 몬스터를 봄 → 돌진 → 스킬 모션(데이터의 skill1Clip / skill2Clip을 코드로 직접 재생) → 타격 → 복귀 → 턴 종료.
    /// 모션이 비어 있으면 일반 공격 모션으로 대신합니다. 스킬 2는 타격 때 공간 뒤틀림이 함께 나옵니다.
    /// </summary>
    private IEnumerator SkillRoutine(int skill)
    {
        PlayerDataSO data = m_unitPlayer.PlayerData;
        AnimationClip clip = data != null ? (skill == 1 ? data.skill1Clip : data.skill2Clip) : null;
        float hitPoint = data != null ? (skill == 1 ? data.skill1HitPoint : data.skill2HitPoint) : 0.5f;
        int damage = CalculateDamage(skill == 1 ? skill1DamageMultiplier : skill2DamageMultiplier);

        Vector3 home = m_unitPlayer.originalPosition;
        Quaternion homeRotation = transform.rotation;
        yield return StartCoroutine(FaceAndDash($"스킬 {skill}!"));

        var ui = BattleUIManager.Instance;
        var timing = ui != null ? ui.SkillTiming : null;
        if (timing != null)
        {
            activeSkillTiming = timing;
            yield return timing.Play();
            activeSkillTiming = null;
            if (timing != null && timing.Succeeded)
                damage = Mathf.RoundToInt(damage * PerfectSkillDamageMultiplier);
        }

        Animator anim = GetComponentInChildren<Animator>();
        if (clip != null && anim != null)
        {
            // 전투 애니메이터에 상태를 만들지 않고, 클립을 잠깐 덮어씌워 재생한 뒤 원래 애니메이터로 돌아갑니다.
            bool prevRootMotion = anim.applyRootMotion;
            anim.applyRootMotion = false; // 모션이 캐릭터를 엉뚱한 곳으로 옮기지 않게
            AnimationClipPlayable playable = AnimationPlayableUtilities.PlayClip(anim, clip, out PlayableGraph graph);
            playable.SetSpeed(skillAnimSpeed);

            float length = clip.length / skillAnimSpeed;
            yield return new WaitForSeconds(length * hitPoint);
            yield return StartCoroutine(HitEnemy(damage, strong: skill == 2));
            yield return new WaitForSeconds(length * (1f - hitPoint) * 0.85f); // 끝부분은 복귀와 겹침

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
            yield return StartCoroutine(HitEnemy(damage, strong: skill == 2));
            yield return new WaitForSeconds(attackRecoverTime / attackAnimSpeed * 0.6f);
            if (anim != null) anim.speed = prevSpeed;
        }

        yield return StartCoroutine(ReturnHome(home, homeRotation));

        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();
        yield return new WaitForSeconds(0.3f);
        EndTurn();
    }

    /// <summary>공격(흐름 또는 타임라인) → AP 획득 → 턴 종료</summary>
    private IEnumerator AttackRoutine()
    {
        if (useAttackTimeline) yield return StartCoroutine(TimelineAttack());
        else yield return StartCoroutine(FlowAttack());

        m_unitPlayer.GainAP(apGainOnAttack); // 일반 공격으로 AP를 모아 스킬을 쓰는 구조

        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.ResetToMainView();
        yield return new WaitForSeconds(0.3f);
        EndTurn();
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
        int damage = m_unitPlayer.ApplyRuneDamageMultiplier(RuneType.Impact, CalculateDamage(1f));
        yield return StartCoroutine(HitEnemy(damage, strong: false));

        // 5. 자세를 거두며 복귀 (모션의 끝부분과 돌아가는 움직임이 겹치게 해서 멈춤 없이)
        yield return new WaitForSeconds(attackRecoverTime / attackAnimSpeed * 0.6f);
        yield return StartCoroutine(ReturnHome(home, homeRotation));
        if (anim != null) anim.speed = prevSpeed;
    }

    // ==========================================
    // 공격·스킬 공용 단계
    // ==========================================
    /// <summary>짧은 안내 문구(동작을 막지 않음) → 몬스터 쪽으로 몸을 돌림 → 앞까지 돌진 (처음에 빠르고 도착할 때 감속)</summary>
    private IEnumerator FaceAndDash(string notice)
    {
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.ShowActionNotification(notice);
            StartCoroutine(HideNotificationAfter(0.6f));
        }

        Transform p = transform;
        Transform enemy = m_unitEnemy.transform;
        Vector3 toEnemy = enemy.position - p.position;
        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude > 0.0001f) p.DORotateQuaternion(Quaternion.LookRotation(toEnemy), attackStartDelay);
        yield return new WaitForSeconds(attackStartDelay);

        if (toEnemy.magnitude > attackReach)
        {
            Vector3 destination = enemy.position - toEnemy.normalized * attackReach;
            destination.y = p.position.y;
            yield return p.DOMove(destination, attackDashTime).SetEase(Ease.OutQuad).WaitForCompletion();
        }
    }

    private int CalculateDamage(float multiplier) => Mathf.Max(1, Mathf.RoundToInt(m_unitPlayer.power * multiplier));

    /// <summary>
    /// 타격 순간: 계산한 피해 + 흔들림 + 몬스터 밀림 + 히트스톱.
    /// strong이면(스킬 2) 맞은 자리에서 공간 뒤틀림 고리가 터지고 흔들림·히트스톱이 커집니다.
    /// </summary>
    private IEnumerator HitEnemy(int damage, bool strong)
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
            Vector3 hitPoint = enemy.position + Vector3.up * 1.2f;
            SpaceWarpEffect.Ripple(Camera.main, hitPoint, 0.15f, 0.5f);
            DistortionWave.Play(hitPoint, DistortionWave.Facing.Camera, maxRadius: 4f, duration: 0.5f, strength: 0.09f, ringWidth: 0.14f);
        }

        Time.timeScale = 0.05f;
        yield return new WaitForSecondsRealtime(strong ? attackHitStop * 2f : attackHitStop);
        Time.timeScale = 1f;
    }

    /// <summary>제자리·원래 방향으로 돌아갑니다.</summary>
    private IEnumerator ReturnHome(Vector3 home, Quaternion homeRotation)
    {
        transform.DORotateQuaternion(homeRotation, attackReturnTime);
        yield return transform.DOMove(home, attackReturnTime).SetEase(Ease.InOutQuad).WaitForCompletion();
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
        isMyTurn = false;
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.btn_attack.interactable = false;
            BattleUIManager.Instance.btn_skill.interactable = false;
            BattleUIManager.Instance.ShowPlayerActionUI(false);
        }
    }

    /// <summary>BattleManager에 턴 종료를 알립니다. 콜백은 한 번만 호출되도록 비운 뒤 실행합니다.</summary>
    private void EndTurn()
    {
        isMyTurn = false;
        System.Action callback = turnFinishedCallback;
        turnFinishedCallback = null;
        callback?.Invoke();
    }

    // ==========================================
    // [2] 키보드 입력 + 적 턴 방어
    // ==========================================
    private void Update()
    {
        if (Keyboard.current == null) return;

        if (isMyTurn)
        {
            if (Keyboard.current.fKey.wasPressedThisFrame) OnAttackCommand();
            else if (Keyboard.current.eKey.wasPressedThisFrame) OnSkillCommand();
            else if (Keyboard.current.rKey.wasPressedThisFrame) OnSkill2Command();
        }
        else if (isDefendingMode)
        {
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
    }

    /// <summary>회피 시도 (Q 키 / 회피 버튼)</summary>
    public void OnDodgeCommand()
    {
        float now = Time.unscaledTime;
        if (!isDefendingMode || now < m_inputLockedUntil) return;

        m_dodgePressTime = now;
        m_parryPressTime = float.NegativeInfinity;
        m_inputLockedUntil = now + dodgeWindow + whiffLockout;
    }

    /// <summary>적이 공격을 시작할 때 호출합니다. 방어 입력을 받기 시작하고, 회피/패링 버튼을 이 유닛에 연결합니다.</summary>
    public void EnableDefenseMode()
    {
        isDefendingMode = true;
        m_parryPressTime = float.NegativeInfinity;
        m_dodgePressTime = float.NegativeInfinity;
        m_inputLockedUntil = float.NegativeInfinity;

        BattleUIManager ui = BattleUIManager.Instance;
        if (ui != null)
        {
            if (ui.btn_parrying != null)
            {
                ui.btn_parrying.onClick.RemoveAllListeners();
                ui.btn_parrying.onClick.AddListener(OnParryCommand);
                ui.btn_parrying.interactable = true;
            }
            if (ui.btn_evasion != null)
            {
                ui.btn_evasion.onClick.RemoveAllListeners();
                ui.btn_evasion.onClick.AddListener(OnDodgeCommand);
                ui.btn_evasion.interactable = true;
            }
        }
    }

    /// <summary>적의 공격이 끝나면 호출합니다. 방어 입력을 받지 않습니다.</summary>
    public void DisableDefenseMode()
    {
        isDefendingMode = false;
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