using System.Collections;
using UnityEngine;

/// <summary>
/// 필드 검 공격과 마법 발사를 관리합니다.
///
///   [칼집] --공격--> [뽑기 연출] --공격--> [베기] --(연타)--> [베기] ...
///                                            |
///   [칼집] <--(일정 시간 지나면)-- [넣기 연출] <-+
///
/// - 뽑기/넣기는 연출이므로 모션을 끝까지 재생합니다. (뽑는 도중 누른 공격은 뽑기가 끝난 뒤 이어서 실행)
/// - 애니메이터 트리거 대신 상태로 직접 크로스페이드하므로, 남아 있던 트리거가 늦게 발동하는 일이 없습니다.
/// - 실제 이동은 PlayerMoveController에 요청만 합니다. (Move 호출은 한 곳에서만)
/// </summary>
[DefaultExecutionOrder(-10)] // 이동보다 먼저 실행: 이번 프레임에 시작/취소한 액션이 같은 프레임 이동에 바로 반영됨
[RequireComponent(typeof(PlayerAniController))]
[RequireComponent(typeof(PlayerInputController))]
[RequireComponent(typeof(CharacterController))]
public class PlayerCombatController : MonoBehaviour
{
    public enum CombatAction { None, Drawing, Attacking, Sheathing, Casting }

    [Header("입력")]
    [SerializeField, Tooltip("공격 입력을 미리 눌러 둘 수 있는 시간(초)")]
    private float attackBufferTime = 0.2f;

    [Header("칼 뽑기 (연출)")]
    [SerializeField] private float drawFadeTime = 0.1f;
    [SerializeField, Tooltip("뽑는 도중 누른 공격을 뽑기 모션이 끝난 뒤 이어서 실행합니다. 뽑기 모션 자체는 끝까지 재생됩니다.")]
    private bool bufferAttackDuringDraw = true;

    [Header("베기")]
    [SerializeField] private float attackFadeTime = 0.08f;
    [SerializeField, Tooltip("베기 시작 후 이 시간(초)이 지나야 다음 베기 입력을 예약할 수 있습니다. 그 전 입력은 연타 방지를 위해 무시합니다.")]
    private float comboInputOpenTime = 0.3f;
    [SerializeField, Tooltip("예약된 다음 베기가 실제로 시작되는 시점(초). Attack 클립 1.3초 기준")]
    private float comboChainTime = 0.75f;

    [Header("베기 전진 스텝")]
    [SerializeField, Tooltip("베면서 앞으로 내딛는 거리(m)")]
    private float lungeDistance = 0.8f;
    [SerializeField, Tooltip("전진 스텝 시작까지 대기 시간(초). 칼을 휘두르는 타이밍에 맞춥니다.")]
    private float lungeDelay = 0.05f;
    [SerializeField, Tooltip("전진 스텝에 걸리는 시간(초)")]
    private float lungeDuration = 0.2f;

    [Header("자동 조준")]
    [SerializeField, Tooltip("이 반경 안의 Enemy 태그 대상 쪽으로 베기 방향을 보정합니다. 0이면 사용하지 않습니다.")]
    private float autoAimRadius = 3f;
    [SerializeField, Range(0f, 360f), Tooltip("입력 방향(없으면 정면) 기준으로 보정할 수 있는 각도")]
    private float autoAimAngle = 120f;
    [SerializeField, Tooltip("전진 스텝이 대상에게 이 거리(m) 이내로는 파고들지 않습니다.")]
    private float autoAimStopDistance = 1.2f;
    [SerializeField] private LayerMask autoAimLayers = ~0;

    [Header("필드 선제공격")]
    [SerializeField, Tooltip("필드 베기로 몬스터를 맞히면 아군이 먼저 행동하는 전투를 시작합니다.")]
    private bool enableFieldStrike = true;
    [SerializeField, Tooltip("베기 시작 후 타격 판정이 켜지는 시점(초). Attack 클립에서 칼이 나가는 순간에 맞춥니다.")]
    private float fieldHitStartTime = 0.2f;
    [SerializeField, Tooltip("타격 판정이 꺼지는 시점(초)")]
    private float fieldHitEndTime = 0.6f;
    [SerializeField, Tooltip("실제 칼날(WeaponController) 캡슐 판정 두께(m). 칼이 실제로 스칠 때만 맞도록 작게 유지합니다.")]
    private float bladeHitRadius = 0.10f;
    [SerializeField, Tooltip("무기 메시가 없을 때 사용하는 예비 타격 구 반지름(m)")]
    private float fieldHitRadius = 0.40f;
    [SerializeField, Tooltip("예비 타격 판정 구의 중심: 캐릭터 정면으로 이 거리(m)")]
    private float fieldHitForward = 0.70f;
    [SerializeField, Tooltip("예비 타격 판정 구의 중심 높이(m)")]
    private float fieldHitHeight = 1.0f;

    [Header("필드 에너지볼")]
    [SerializeField, Min(0.1f)] private float energyBallRange = 7f;
    [SerializeField, Min(0.1f)] private float energyBallSpeed = 17f;
    [SerializeField, Min(0.01f)] private float energyBallRadius = 0.30f;
    [SerializeField, Min(0f), Tooltip("에너지볼 유도 중 초당 회전 각도")]
    private float energyBallHomingTurnSpeed = 720f;
    [SerializeField, Range(0f, 0.85f)] private float energyBallReleaseTime = 0.4f;

    [Header("칼 넣기 (연출)")]
    [SerializeField] private float sheatheFadeTime = 0.15f;
    [SerializeField, Tooltip("켜면 멈춰 서 있을 때만 칼을 넣습니다. 끄면 이동 중이라도 시간이 되면 멈추고 넣습니다.")]
    private bool sheatheOnlyWhenIdle = true;
    [SerializeField, Tooltip("켜면 칼 넣는 도중 이동·점프·공격으로 취소할 수 있습니다. 끄면 넣기 연출이 끝까지 재생됩니다.")]
    private bool allowSheatheCancel = false;
    [SerializeField, Tooltip("칼 넣기를 취소할 때 Locomotion으로 돌아가는 블렌드 시간")]
    private float sheatheCancelFadeTime = 0.15f;

    [Header("안전장치")]
    [SerializeField, Tooltip("액션을 요청했는데 이 시간 안에 애니메이터가 액션 상태로 들어가지 않으면 강제로 종료합니다.")]
    private float actionConfirmTimeout = 0.3f;
    [SerializeField, Tooltip("어떤 이유로든 한 동작(뽑기·베기·넣기)이 이 시간(초)을 넘기면 강제로 끝냅니다. 이동이 영원히 잠기지 않게 하는 장치")]
    private float maxActionDuration = 4f;

    private PlayerDataSO m_cData;
    private PlayerAniController m_ani;
    private PlayerInputController m_input;
    private PlayerMoveController m_move;

    private CombatAction m_action = CombatAction.None;
    private float m_actionElapsed;
    private bool m_actionConfirmed;
    private bool m_attackQueued;
    private float m_armedIdleTime;
    private bool m_fallbackArmed; // WeaponController가 없는 캐릭터용 무장 상태
    private bool m_swingHitDone;  // 한 번 휘두를 때 타격은 한 번만
    private bool m_prevBladeValid;
    private Vector3 m_prevBladeStart;
    private Vector3 m_prevBladeEnd;

    private readonly Collider[] m_aimBuffer = new Collider[16];
    private readonly RaycastHit[] m_energyBallHits = new RaycastHit[16];
    private Coroutine m_energyBallFlight;
    private GameObject m_energyBallEffect;
    private Vector3 m_castFacing;
    private bool m_castReleased;

    public CombatAction CurrentAction => m_action;
    public bool IsBusy => m_action != CombatAction.None;

    /// <summary>칼이 실제로 손에 있는지. WeaponController(애니메이션 이벤트)가 기준입니다.</summary>
    public bool IsArmed
    {
        get
        {
            WeaponController weapon = m_ani != null ? m_ani.Weapon : null;
            return weapon != null ? weapon.IsDrawn : m_fallbackArmed;
        }
    }

    private void Awake()
    {
        m_ani = GetComponent<PlayerAniController>();
        m_input = GetComponent<PlayerInputController>();
        m_move = GetComponent<PlayerMoveController>();
    }

    /// <summary>PartyManager가 캐릭터를 바꿀 때 호출합니다. 새 캐릭터는 항상 칼집 상태에서 시작합니다.</summary>
    public void Setup(PlayerDataSO data)
    {
        m_cData = data;
        if (m_cData == null) Debug.LogError("[PlayerCombatController] 올바른 PlayerDataSO가 전달되지 않았습니다.", this);
        ResetCombatState();
    }

    public void ResetCombatState()
    {
        m_action = CombatAction.None;
        m_attackQueued = false;
        m_armedIdleTime = 0f;
        m_fallbackArmed = false;
        CancelEnergyBall();
        if (m_move != null) m_move.EndAction();
    }

    private void OnDisable() => CancelEnergyBall();

    // ==========================================
    // [1] 메인 루프
    // ==========================================
    private void Update()
    {
        if (m_cData == null || m_move == null) return;

        // 안전장치 1: 칼 동작이 없는데 이동 잠금만 남아 있으면 풉니다. (이동이 영원히 막히지 않게)
        if (m_action == CombatAction.None && m_move.IsActionLocked)
        {
            Debug.LogWarning("[PlayerCombatController] 칼 동작이 없는데 이동이 잠겨 있어 풀었습니다.", this);
            m_move.EndAction();
        }

        if (m_cData.twinEnergyBolts)
        {
            if (m_action != CombatAction.None) TickAction();
            if (m_action == CombatAction.None && m_energyBallFlight == null && m_move.IsGrounded &&
                GameManager.Instance?.IsTransitioningToBattle != true && m_input.TryConsumeCast(attackBufferTime))
                StartCast();
            return;
        }

        if (!m_ani.HasWeaponActions)
        {
            // 안전장치 2: 동작 도중 애니메이터를 쓸 수 없게 됐으면 동작을 끝냅니다.
            if (m_action != CombatAction.None)
            {
                Debug.LogWarning($"[PlayerCombatController] {m_action} 도중 애니메이터를 쓸 수 없어 동작을 끝냈습니다.", this);
                FinishAction();
            }
            // 무기 모션이 없는 캐릭터: 입력만 버려서 나중에 교체했을 때 묵은 입력이 발동하지 않게 합니다.
            m_input.TryConsumeAttack(attackBufferTime);
            return;
        }

        if (m_action != CombatAction.None) TickAction();
        HandleAttackInput();
        TickAutoSheathe();
    }

    private void TickAction()
    {
        m_actionElapsed += Time.deltaTime;

        // 안전장치 3: 어떤 이유로든 동작이 비정상적으로 길어지면 끝냅니다. (가장 긴 칼 넣기 모션도 2초 안팎)
        if (m_actionElapsed > maxActionDuration)
        {
            Debug.LogWarning($"[PlayerCombatController] {m_action}이(가) {maxActionDuration}초가 지나도 끝나지 않아 강제로 끝냈습니다. " +
                             $"(애니메이터 액션 상태 확인됨: {m_actionConfirmed}, 지금 액션 상태: {m_ani.IsInActionState()}, timeScale {Time.timeScale})", this);
            FinishAction();
            return;
        }

        // 애니메이터가 액션 상태에 들어간 것을 확인한 뒤, 빠져나가면 액션 종료
        if (m_ani.IsInActionState()) m_actionConfirmed = true;
        else if (m_actionConfirmed || m_actionElapsed > actionConfirmTimeout)
        {
            FinishAction();
            return;
        }

        switch (m_action)
        {
            case CombatAction.Attacking:
                if (enableFieldStrike && !m_swingHitDone && m_actionElapsed >= fieldHitStartTime && m_actionElapsed <= fieldHitEndTime)
                    TryFieldStrike();

                if (m_attackQueued && m_actionElapsed >= comboChainTime)
                {
                    if (m_move.IsGrounded) StartAttack();
                    else m_attackQueued = false;
                }
                break;

            case CombatAction.Casting:
                if (!m_castReleased && m_ani.HasReachedAttackTime(energyBallReleaseTime))
                {
                    m_castReleased = true;
                    m_energyBallFlight = StartCoroutine(FlyEnergyBall());
                }
                break;

            case CombatAction.Sheathing:
                // (옵션) 칼을 넣는 도중 움직이거나 점프하면 취소하고 조작을 돌려줍니다.
                if (allowSheatheCancel && (m_input.HasMoveInput || m_input.IsJumpBuffered(m_move.JumpBufferTime)))
                    CancelSheathe();
                break;
        }
    }

    private void HandleAttackInput()
    {
        // 공중에서는 입력을 소비하지 않고 남겨 둡니다. → 착지 직전에 누른 공격이 착지하자마자 나감
        if (!m_move.IsGrounded) return;
        if (!m_input.TryConsumeAttack(attackBufferTime)) return;

        switch (m_action)
        {
            case CombatAction.None:
                if (IsArmed) StartAttack();
                else StartDraw();
                break;

            case CombatAction.Drawing:
                // 뽑기 연출은 끊지 않고, 끝난 뒤 베기를 실행하도록 예약만 합니다.
                if (bufferAttackDuringDraw) m_attackQueued = true;
                break;

            case CombatAction.Attacking:
                if (m_actionElapsed >= comboInputOpenTime) m_attackQueued = true;
                break;

            case CombatAction.Sheathing:
                // 취소를 허용한 경우에만: 아직 칼이 손에 있으면 바로 베고, 이미 넣었으면 다시 뽑습니다.
                if (!allowSheatheCancel) break;
                if (IsArmed) StartAttack();
                else StartDraw();
                break;
        }
    }

    private void TickAutoSheathe()
    {
        if (m_action != CombatAction.None || !IsArmed)
        {
            m_armedIdleTime = 0f;
            return;
        }

        m_armedIdleTime += Time.deltaTime;

        if (m_armedIdleTime < m_cData.startBattleTime || !m_move.IsGrounded) return;

        // 기본값: 이동 중에는 기다렸다가 멈춰 섰을 때 넣습니다. (달리다가 갑자기 멈춰 서지 않게)
        bool standingStill = !m_input.HasMoveInput && m_move.CurrentHorizontalSpeed < 0.2f;
        if (!sheatheOnlyWhenIdle || standingStill) StartSheathe();
    }

    // ==========================================
    // [2] 액션 시작 / 종료
    // ==========================================
    private void BeginActionState(CombatAction action)
    {
        m_action = action;
        m_actionElapsed = 0f;
        m_actionConfirmed = false;
        m_armedIdleTime = 0f;
    }

    private void StartDraw()
    {
        BeginActionState(CombatAction.Drawing);
        m_attackQueued = false; // 첫 입력은 뽑기만. 베기는 다음 입력부터

        m_ani.PlayAction(PlayerAniController.ActionType.DrawSword, drawFadeTime);
        m_move.BeginAction(ResolveAttackFacing(GetAttackDirection(), autoAimRadius, out _, out _));
    }

    private void StartAttack()
    {
        BeginActionState(CombatAction.Attacking);
        m_attackQueued = false;
        m_swingHitDone = false;
        m_prevBladeValid = false;

        Vector3 facing = ResolveAttackFacing(GetAttackDirection(), autoAimRadius, out float targetDistance, out _);

        // 대상이 가까우면 파고들지 않도록 전진 거리를 줄입니다.
        float distance = lungeDistance;
        if (targetDistance < float.PositiveInfinity)
            distance = Mathf.Clamp(targetDistance - autoAimStopDistance, 0f, lungeDistance);

        m_ani.PlayAction(PlayerAniController.ActionType.Attack, attackFadeTime);
        m_move.BeginAction(facing, distance, lungeDuration, lungeDelay);
        if (m_cData == null || !m_cData.twinEnergyBolts)
            BattleSwordFx.AttachBladeTrail(transform, 0.38f, empowered: false);
    }

    private void StartCast()
    {
        if (!m_ani.PlayAction(PlayerAniController.ActionType.Attack, attackFadeTime)) return;

        BeginActionState(CombatAction.Casting);
        m_castReleased = false;
        m_castFacing = GetAttackDirection();
        m_move.BeginAction(m_castFacing);
    }

    private void StartSheathe()
    {
        BeginActionState(CombatAction.Sheathing);
        m_attackQueued = false;

        m_ani.PlayAction(PlayerAniController.ActionType.PutSword, sheatheFadeTime);
        m_move.BeginAction(transform.forward);
    }

    private void CancelSheathe()
    {
        m_ani.ReturnToLocomotion(sheatheCancelFadeTime);
        m_action = CombatAction.None;
        m_armedIdleTime = 0f;
        m_move.EndAction();
    }

    private void FinishAction()
    {
        CombatAction finished = m_action;
        m_action = CombatAction.None;
        m_move.EndAction();

        // 애니메이션 이벤트가 없거나 이벤트 전에 끊겼을 때 칼 표시 상태를 맞춥니다.
        if (finished == CombatAction.Drawing && !IsArmed) SetArmed(true);
        else if (finished == CombatAction.Sheathing && IsArmed) SetArmed(false);

        // 뽑기 연출이 끝났고 그 사이 공격을 눌러 뒀다면 이어서 벱니다.
        if (finished == CombatAction.Drawing && m_attackQueued && m_move.IsGrounded) StartAttack();
        else m_attackQueued = false;
    }

    private void SetArmed(bool armed)
    {
        m_fallbackArmed = armed;
        WeaponController weapon = m_ani.Weapon;
        if (weapon != null) weapon.SetDrawn(armed);
    }

    // ==========================================
    // [3] 필드 선제공격
    // ==========================================
    private Vector3 FieldHitCenter => transform.position + transform.forward * fieldHitForward + Vector3.up * fieldHitHeight;

    /// <summary>
    /// 휘두르는 동안 실제 칼날이 몬스터에 닿았을 때만 선제공격 전투를 시작합니다.
    /// 전투 후에는 이 자리로 돌아오고, 이기면 그 몬스터는 필드에서 사라집니다.
    /// </summary>
    private void TryFieldStrike()
    {
        if (GameManager.Instance == null) return;

        WeaponController weapon = m_ani != null ? m_ani.Weapon : null;
        if (weapon != null && weapon.TryGetBladeSegmentWorld(out Vector3 bladeStart, out Vector3 bladeEnd))
        {
            float r = Mathf.Max(0.03f, bladeHitRadius);
            if (TryOverlapBladeCapsule(bladeStart, bladeEnd, r))
            {
                m_prevBladeValid = false;
                return;
            }

            // 프레임 사이에 빠른 스윙이 적을 뛰어넘지 않도록 직전 프레임 칼날 위치 사이를 보간해 한 번 더 확인합니다.
            if (m_prevBladeValid)
            {
                for (int step = 1; step <= 2; step++)
                {
                    float t = step / 3f;
                    Vector3 s = Vector3.Lerp(m_prevBladeStart, bladeStart, t);
                    Vector3 e = Vector3.Lerp(m_prevBladeEnd, bladeEnd, t);
                    if (TryOverlapBladeCapsule(s, e, r))
                    {
                        m_prevBladeValid = false;
                        return;
                    }
                }
            }

            m_prevBladeStart = bladeStart;
            m_prevBladeEnd = bladeEnd;
            m_prevBladeValid = true;
            return;
        }

        // 무기 메시가 없는 예외 캐릭터만 축소된 정면 구 판정 사용
        float fallbackRadius = Mathf.Min(fieldHitRadius, 0.45f);
        float fallbackForward = Mathf.Min(fieldHitForward, 0.75f);
        Vector3 fallbackCenter = transform.position + transform.forward * fallbackForward + Vector3.up * fieldHitHeight;
        int count = Physics.OverlapSphereNonAlloc(fallbackCenter, fallbackRadius, m_aimBuffer, autoAimLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (TryTriggerFieldStrikeHit(m_aimBuffer[i])) return;
        }
    }

    private bool TryOverlapBladeCapsule(Vector3 pointA, Vector3 pointB, float radius)
    {
        int count = Physics.OverlapCapsuleNonAlloc(pointA, pointB, radius, m_aimBuffer, autoAimLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (TryTriggerFieldStrikeHit(m_aimBuffer[i])) return true;
        }
        return false;
    }

    private bool TryTriggerFieldStrikeHit(Collider col)
    {
        if (col == null || !col.CompareTag("Enemy")) return false;
        EnemyController enemy = col.GetComponentInParent<EnemyController>();
        if (enemy == null || enemy.m_eData == null) return false;

        m_swingHitDone = true;
        BattleSwordFx.SlashImpact(transform.position, enemy.transform.position, comboIndex: 0, strong: false, empowered: true);
        GameManager.Instance.StartBattleTransition(enemy, transform, true);
        return true;
    }

    private IEnumerator FlyEnergyBall()
    {
        Animator animator = m_ani.Animator;
        Transform hand = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        Vector3 origin = hand != null ? hand.position : transform.position + Vector3.up * 1.2f;
        Vector3 direction = m_castFacing;
        ResolveAttackFacing(direction, energyBallRange, out _, out Collider target);

        Vector3 point = origin;
        m_energyBallEffect = BattleMagicFx.LaunchEnergyBall(point, out TrailRenderer trail);
        // 발사 프레임에 손이 이미 적의 콜라이더에 닿아 있을 수 있습니다.
        Collider obstacle = FindEnergyBallOverlap(point);
        float remaining = energyBallRange;
        while (obstacle == null && remaining > 0f)
        {
            yield return null;
            if (GameManager.Instance?.IsTransitioningToBattle == true) break;
            float step = Mathf.Min(remaining, energyBallSpeed * Time.deltaTime);
            if (step <= 0f) continue;

            if (target != null && target.enabled && target.gameObject.activeInHierarchy)
            {
                Vector3 towardTarget = target.bounds.center - point;
                if (Vector3.Dot(direction, towardTarget) > 0f)
                {
                    float turn = energyBallHomingTurnSpeed * Mathf.Deg2Rad * Time.deltaTime;
                    direction = Vector3.RotateTowards(direction, towardTarget.normalized, turn, 0f);
                }
                else target = null; // 지나친 대상으로 되돌아가지 않습니다.
            }

            int count = Physics.SphereCastNonAlloc(point, energyBallRadius, direction, m_energyBallHits, step,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = step;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = m_energyBallHits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.distance > nearest) continue;
                nearest = hit.distance;
                obstacle = hit.collider;
            }

            point += direction * nearest;
            remaining -= step;
            if (m_energyBallEffect != null) m_energyBallEffect.transform.position = point;
        }

        // 첫 틱에서 즉시 맞아도 StartCoroutine이 핸들을 저장한 뒤 정리합니다.
        if (obstacle != null && point == origin) yield return null;
        if (obstacle != null)
        {
            HitSparkFx.MagicImpact(point, Color.white, 0.7f);
            EnemyController enemy = obstacle.GetComponentInParent<EnemyController>();
            if (enableFieldStrike && enemy != null && enemy.isActiveAndEnabled && enemy.m_eData != null)
                GameManager.Instance?.StartBattleTransition(enemy, transform, true);
        }

        BattleMagicFx.FinishProjectile(m_energyBallEffect, trail);
        m_energyBallFlight = null;
        m_energyBallEffect = null;
    }

    private Collider FindEnergyBallOverlap(Vector3 point)
    {
        int count = Physics.OverlapSphereNonAlloc(point, energyBallRadius, m_aimBuffer,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!m_aimBuffer[i].transform.IsChildOf(transform)) return m_aimBuffer[i];
        }
        return null;
    }

    private void CancelEnergyBall()
    {
        if (m_energyBallFlight != null) StopCoroutine(m_energyBallFlight);
        if (m_energyBallEffect != null) Destroy(m_energyBallEffect);
        m_energyBallFlight = null;
        m_energyBallEffect = null;
    }

    // ==========================================
    // [4] 방향 결정 (입력 방향 + 자동 조준)
    // ==========================================
    private Vector3 GetAttackDirection()
    {
        Vector3 desired = m_move.GetDesiredMoveDirection();
        return desired != Vector3.zero ? desired : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
    }

    /// <summary>입력 방향 근처의 적을 찾습니다. 대상이 없으면 입력 방향을 반환합니다.</summary>
    private Vector3 ResolveAttackFacing(Vector3 desired, float radius, out float targetDistance, out Collider target)
    {
        targetDistance = float.PositiveInfinity;
        target = null;
        if (radius <= 0f) return desired;

        Vector3 origin = transform.position;
        int count = Physics.OverlapSphereNonAlloc(origin, radius, m_aimBuffer, autoAimLayers, QueryTriggerInteraction.Ignore);
        float minDot = Mathf.Cos(autoAimAngle * 0.5f * Mathf.Deg2Rad);
        float bestScore = float.PositiveInfinity;
        Vector3 bestDirection = desired;

        for (int i = 0; i < count; i++)
        {
            Collider col = m_aimBuffer[i];
            if (!col.CompareTag("Enemy")) continue;

            Vector3 toTarget = col.transform.position - origin;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance < 0.01f) continue;

            Vector3 direction = toTarget / distance;
            float dot = Vector3.Dot(desired, direction);
            if (dot < minDot) continue;

            // 가깝고, 입력 방향과 비슷할수록 우선
            float score = distance * (2f - dot);
            if (score < bestScore)
            {
                bestScore = score;
                bestDirection = direction;
                targetDistance = distance;
                target = col;
            }
        }

        return bestDirection;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (autoAimRadius > 0f)
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, autoAimRadius);
        }
        if (enableFieldStrike)
        {
            Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.8f); // 선제공격 타격 범위
            WeaponController weapon = m_ani != null ? m_ani.Weapon : null;
            if (weapon != null && weapon.TryGetBladeSegmentWorld(out Vector3 s, out Vector3 e))
                Gizmos.DrawLine(s, e);
            else
                Gizmos.DrawWireSphere(FieldHitCenter, Mathf.Min(fieldHitRadius, 0.45f));
        }
    }
#endif
}
