using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 전투에서 아군 턴 중 우클릭 자유 조준 및 좌클릭 히트스캔 사격을 처리합니다.
/// - 우클릭 유지: 품에서 실제 권총을 뽑아 올려 겨누는 모션(또는 테레스 시전 자세) → 숄더 줌 + 점 크로스헤어
/// - 좌클릭 사격: AP 소모(기본 1) → 화면 중앙 히트스캔 판정 → 소량 피해 + 캐릭터별 연출 (턴은 유지)
/// - 우클릭 해제: 총을 다시 품에 집어넣고 원래 카메라·커서·무기 상태와 명령 패널로 복귀
/// </summary>
[RequireComponent(typeof(UnitController))]
public sealed class BattleFreeAimController : MonoBehaviour
{
    private enum AimPhase { Idle, Drawing, Aiming, Holstering }

    private const float MaxRayDistance = 60f;
    private const float GunDrawDuration = 0.30f;
    private const float GunHolsterDuration = 0.26f;
    private const float GunGrabNormalizedTime = 0.42f;
    private const float GunStowNormalizedTime = 0.55f;
    private const float MagicDrawDuration = 0.22f;
    private const float MagicHolsterDuration = 0.20f;

    private UnitController m_unit;
    private readonly RaycastHit[] m_rayHits = new RaycastHit[32];

    private AimPhase m_phase = AimPhase.Idle;
    private float m_phaseTime;
    private float m_nextFireTime;
    private float m_recoilAngle;
    private Vector3 m_aimWorldPoint;

    private Quaternion m_savedRotation;
    private WeaponController m_weaponController;
    private bool m_swordWasDrawn;
    private readonly List<(GameObject go, bool wasActive)> m_beltPistols = new();
    private SkinnedMeshRenderer m_beltPistolSmr;
    private Vector3 m_holsterLocalPos = new Vector3(-0.08f, 1.05f, 0.18f);
    private bool m_weaponInHand;

    private GameObject m_activeProp;
    private Transform m_muzzleTransform;

    private Animator m_animator;
    private Transform m_chest;
    private Transform m_rightUpperArm;
    private Transform m_rightLowerArm;
    private Transform m_rightHand;

    /// <summary>조준 입력을 받고 있는 상태인지 (꺼내기 중 + 조준 중)</summary>
    public bool IsAiming => m_phase == AimPhase.Drawing || m_phase == AimPhase.Aiming;

    private FreeAimStyle Style => m_unit.PlayerData != null ? m_unit.PlayerData.freeAimStyle : FreeAimStyle.Gun;
    private int ApCost => m_unit.PlayerData != null ? Mathf.Max(0, m_unit.PlayerData.freeAimApCost) : 1;
    private float DamageMultiplier => m_unit.PlayerData != null ? Mathf.Max(0.05f, m_unit.PlayerData.freeAimDamageMultiplier) : 0.5f;
    private float Cooldown => m_unit.PlayerData != null ? Mathf.Max(0.05f, m_unit.PlayerData.freeAimCooldown) : 0.28f;

    private void Awake()
    {
        m_unit = GetComponent<UnitController>();
    }

    private void OnDisable()
    {
        ForceCancel();
    }

    /// <summary>우클릭을 눌렀을 때 총 꺼내기/조준 모드로 진입합니다.</summary>
    public void BeginAim(UnitController initialTarget)
    {
        if (IsAiming || initialTarget == null) return;

        // 집어넣기 도중 다시 우클릭했으면 기존 수납 상태를 깔끔히 정리한 뒤 바로 다시 뽑음
        if (m_phase == AimPhase.Holstering)
        {
            FinishHolsterImmediate();
        }
        else
        {
            m_savedRotation = transform.rotation;
        }

        m_phase = AimPhase.Drawing;
        m_phaseTime = 0f;
        m_recoilAngle = 0f;
        m_weaponInHand = false;
        m_aimWorldPoint = initialTarget.transform.position + Vector3.up * 1.15f;

        CacheRig();
        PrepareWeaponsForDraw();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.ShowPlayerActionUI(false);
            BattleUIManager.Instance.FreeAimUI?.Show(Style, m_unit.currentAP, m_unit.maxAP, ApCost);
        }

        if (BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.EnterFreeAim(transform, initialTarget.transform);
    }

    /// <summary>조준 중 매 프레임 마우스 시선 이동, 타겟 탐지, 좌클릭 히트스캔 사격을 처리합니다.</summary>
    public void TickAim(Mouse mouse, Action<UnitController> onTargetChanged, Action onAllEnemiesDefeated)
    {
        if (!IsAiming || mouse == null) return;

        BattleCameraManager cam = BattleCameraManager.Instance;
        if (cam != null)
        {
            Vector2 delta = mouse.delta.ReadValue();
            if (delta.sqrMagnitude > 0f) cam.UpdateFreeAimLook(delta);
        }

        Ray aimRay = GetAimRay();
        bool hitFound = TryHitscan(aimRay, out UnitController hoveredEnemy, out Vector3 hitPoint, out Vector3 hitNormal);
        m_aimWorldPoint = hitFound ? hitPoint : aimRay.origin + aimRay.direction * 35f;

        // 캐릭터 몸을 조준 수평 방향으로 부드럽게 회전
        Vector3 flatDir = Vector3.ProjectOnPlane(m_aimWorldPoint - transform.position, Vector3.up);
        if (flatDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-16f * Time.deltaTime));
        }

        if (hoveredEnemy != null && BattleUIManager.Instance != null)
            BattleUIManager.Instance.TrackEnemy(hoveredEnemy);

        BattleFreeAimUI ui = BattleUIManager.Instance != null ? BattleUIManager.Instance.FreeAimUI : null;
        ui?.UpdateStatus(m_unit.currentAP, m_unit.maxAP, ApCost, hoveredEnemy != null);

        // 꺼내기 동작이 거의 완료되었거나 조준 상태일 때 좌클릭 사격 허용
        bool readyToShoot = m_phase == AimPhase.Aiming
            || (m_phase == AimPhase.Drawing && m_phaseTime >= GetDrawDuration() * 0.72f);

        if (readyToShoot && mouse.leftButton.wasPressedThisFrame && Time.unscaledTime >= m_nextFireTime)
        {
            if (m_phase == AimPhase.Drawing)
            {
                if (!m_weaponInHand) GrabWeaponIntoHand();
                m_phase = AimPhase.Aiming;
            }
            TryFireShot(hoveredEnemy, m_aimWorldPoint, hitNormal, onTargetChanged, onAllEnemiesDefeated);
        }
    }

    /// <summary>우클릭을 떼거나 취소할 때 총을 품에 집어넣으며 자유 조준을 종료합니다.</summary>
    public void EndAim(bool restoreCommands)
    {
        if (!IsAiming) return;

        RestoreCursor();

        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.FreeAimUI?.Hide();
            if (restoreCommands) BattleUIManager.Instance.ShowPlayerActionUI(true, true);
        }

        if (restoreCommands && BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ExitFreeAim();

        transform.DOKill();
        transform.DORotateQuaternion(m_savedRotation, 0.24f).SetEase(Ease.OutQuad);

        if (restoreCommands)
        {
            // 아직 손에 총을 잡기 전에 취소했다면 바로 복구
            if (Style == FreeAimStyle.Gun && !m_weaponInHand)
            {
                FinishHolsterImmediate();
            }
            else
            {
                m_phase = AimPhase.Holstering;
                m_phaseTime = 0f;
            }
        }
        else
        {
            FinishHolsterImmediate();
        }
    }

    /// <summary>턴 강제 종료나 공격/스킬 실행, 비활성화 시 커서와 무기를 즉시 복구합니다.</summary>
    public void ForceCancel()
    {
        if (m_phase == AimPhase.Idle) return;
        RestoreCursor();
        FinishHolsterImmediate();
        transform.DOKill();
        transform.rotation = m_savedRotation;
        if (BattleUIManager.Instance != null) BattleUIManager.Instance.FreeAimUI?.Hide();
    }

    // ==========================================
    // [1] 히트스캔 발사 및 피해 처리
    // ==========================================
    private void TryFireShot(UnitController hitEnemy, Vector3 hitPoint, Vector3 hitNormal,
        Action<UnitController> onTargetChanged, Action onAllEnemiesDefeated)
    {
        BattleFreeAimUI ui = BattleUIManager.Instance != null ? BattleUIManager.Instance.FreeAimUI : null;

        if (!m_unit.ConsumeAP(ApCost))
        {
            ui?.ShowNoApWarning();
            return;
        }

        m_nextFireTime = Time.unscaledTime + Cooldown;
        m_recoilAngle = Style == FreeAimStyle.Gun ? 17f : 10f;

        Vector3 muzzlePos = GetMuzzleWorldPosition();
        bool landedOnEnemy = hitEnemy != null && hitEnemy.currentHP > 0;

        if (Style == FreeAimStyle.Icicle)
            BattleFreeAimFx.FireIcicleShot(muzzlePos, hitPoint, landedOnEnemy, hitNormal);
        else
            BattleFreeAimFx.FireGunShot(muzzlePos, hitPoint, landedOnEnemy, hitNormal);

        ui?.OnShotFired(landedOnEnemy);
        ui?.UpdateStatus(m_unit.currentAP, m_unit.maxAP, ApCost, landedOnEnemy);

        BattleCameraManager.Instance?.Shake(landedOnEnemy ? 0.06f : 0.03f, 0.13f);

        if (!landedOnEnemy) return;

        int damage = BattleDamage.Outgoing(m_unit, DamageMultiplier, DamageSource.FreeAim, out bool isCrit);
        BattleManager bm = BattleManager.Instance;
        if (bm != null) bm.CurrentTarget = hitEnemy;
        BattleUIManager.Instance?.TrackEnemy(hitEnemy);

        bool died = hitEnemy.TakeDamage(damage, ignoreDefense: false, isCritical: isCrit);

        Vector3 pushDir = hitPoint - muzzlePos;
        pushDir.y = 0f;
        if (pushDir.sqrMagnitude > 0.0001f)
            hitEnemy.transform.DOPunchPosition(pushDir.normalized * 0.12f, 0.18f, 4, 0.5f);

        if (!died) return;

        List<UnitController> aliveEnemies = bm != null ? bm.GetAliveEnemies() : null;
        if (aliveEnemies == null || aliveEnemies.Count == 0)
        {
            EndAim(restoreCommands: false);
            onAllEnemiesDefeated?.Invoke();
            return;
        }

        UnitController nextEnemy = aliveEnemies[0];
        if (bm != null) bm.CurrentTarget = nextEnemy;
        BattleUIManager.Instance?.TrackEnemy(nextEnemy);
        onTargetChanged?.Invoke(nextEnemy);
    }

    private Ray GetAimRay()
    {
        if (BattleCameraManager.Instance != null) return BattleCameraManager.Instance.GetFreeAimRay();
        Camera cam = Camera.main;
        return cam != null
            ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
            : new Ray(transform.position + Vector3.up * 1.5f, transform.forward);
    }

    private bool TryHitscan(Ray ray, out UnitController enemy, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        enemy = null;
        hitPoint = ray.origin + ray.direction * 35f;
        hitNormal = -ray.direction;

        int count = Physics.RaycastNonAlloc(ray, m_rayHits, MaxRayDistance, ~0, QueryTriggerInteraction.Ignore);
        if (count <= 0) return false;

        for (int i = 1; i < count; i++)
        {
            RaycastHit key = m_rayHits[i];
            int j = i - 1;
            while (j >= 0 && m_rayHits[j].distance > key.distance)
            {
                m_rayHits[j + 1] = m_rayHits[j];
                j--;
            }
            m_rayHits[j + 1] = key;
        }

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = m_rayHits[i];
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;

            UnitController unit = hit.collider.GetComponentInParent<UnitController>();
            if (unit != null)
            {
                if (unit.isPlayer || unit.currentHP <= 0) continue;
                enemy = unit;
                hitPoint = hit.point;
                hitNormal = hit.normal;
                return true;
            }

            hitPoint = hit.point;
            hitNormal = hit.normal;
            return true;
        }

        return false;
    }

    // ==========================================
    // [2] 절차적 꺼내기 / 조준 / 집어넣기 본 애니메이션
    // ==========================================
    private void LateUpdate()
    {
        if (m_phase == AimPhase.Idle) return;

        float dt = Time.deltaTime;
        m_recoilAngle = Mathf.Lerp(m_recoilAngle, 0f, 1f - Mathf.Exp(-16f * dt));

        if (m_phase == AimPhase.Drawing)
        {
            m_phaseTime += dt;
            float duration = GetDrawDuration();
            float t = Mathf.Clamp01(m_phaseTime / duration);

            if (Style == FreeAimStyle.Gun)
            {
                if (!m_weaponInHand && t >= GunGrabNormalizedTime) GrabWeaponIntoHand();
                ApplyGunDrawPose(t);
            }
            else
            {
                ApplyAimPose(Smooth01(t), m_aimWorldPoint, 0f);
            }

            if (t >= 1f) m_phase = AimPhase.Aiming;
        }
        else if (m_phase == AimPhase.Aiming)
        {
            ApplyAimPose(1f, m_aimWorldPoint, m_recoilAngle);
        }
        else if (m_phase == AimPhase.Holstering)
        {
            m_phaseTime += dt;
            float duration = Style == FreeAimStyle.Gun ? GunHolsterDuration : MagicHolsterDuration;
            float t = Mathf.Clamp01(m_phaseTime / duration);

            if (Style == FreeAimStyle.Gun)
            {
                if (m_weaponInHand && t >= GunStowNormalizedTime) StowWeaponBackToBelt();
                ApplyGunHolsterPose(t);
            }
            else
            {
                ApplyAimPose(1f - Smooth01(t), m_aimWorldPoint, 0f);
            }

            if (t >= 1f) FinishHolsterImmediate();
        }
    }

    /// <summary>
    /// 데이비드 총 꺼내기 모션:
    /// 0.00~0.42: 오른손이 품 속 권총 자리로 내려감 → 0.42: 권총을 손에 쥠 → 0.42~1.00: 호를 그리며 들어 올려 겨눔
    /// </summary>
    private void ApplyGunDrawPose(float t)
    {
        Vector3 holsterWorld = transform.TransformPoint(m_holsterLocalPos);

        if (t < GunGrabNormalizedTime)
        {
            float reach = Smooth01(t / GunGrabNormalizedTime);
            // 팔을 품 쪽으로 뻗어 총 손잡이를 잡는 자세
            ApplyArmTowardPoint(holsterWorld, reach, chestTwist: 0.25f * reach, elbowFold: 0.35f * reach);
        }
        else
        {
            float raise = Smooth01((t - GunGrabNormalizedTime) / (1f - GunGrabNormalizedTime));
            // 품에서 바깥쪽·위쪽으로 호를 그리며 조준선까지 뽑아 올림
            Vector3 shoulder = m_rightUpperArm != null ? m_rightUpperArm.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimDir = (m_aimWorldPoint - shoulder).normalized;
            Vector3 finalHandTarget = shoulder + aimDir * 0.65f;
            Vector3 midArc = Vector3.Lerp(holsterWorld, finalHandTarget, 0.5f)
                + transform.right * 0.18f + Vector3.up * 0.14f;

            Vector3 handGoal = QuadraticBezier(holsterWorld, midArc, finalHandTarget, raise);
            ApplyArmTowardPoint(handGoal, 1f, chestTwist: Mathf.Lerp(0.25f, 0.35f, raise), elbowFold: Mathf.Lerp(0.35f, 0f, raise));

            // 권총 회전: 품에 꽂힌 대각선 각도 → 정확히 조준점 방향
            if (m_activeProp != null)
            {
                Quaternion tuckedRot = transform.rotation * Quaternion.Euler(35f, -55f, -20f);
                Vector3 toAim = (m_aimWorldPoint - m_activeProp.transform.position).normalized;
                Quaternion aimRot = toAim.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toAim, Vector3.up) : transform.rotation;
                m_activeProp.transform.rotation = Quaternion.Slerp(tuckedRot, aimRot, raise);
            }
        }
    }

    /// <summary>
    /// 데이비드 총 집어넣기 모션:
    /// 0.00~0.55: 조준 자세에서 품으로 되돌림 → 0.55: 품에 수납·칼 복귀 → 0.55~1.00: 대기 자세로 복귀
    /// </summary>
    private void ApplyGunHolsterPose(float t)
    {
        Vector3 holsterWorld = transform.TransformPoint(m_holsterLocalPos);

        if (t < GunStowNormalizedTime)
        {
            float back = Smooth01(t / GunStowNormalizedTime);
            Vector3 shoulder = m_rightUpperArm != null ? m_rightUpperArm.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimDir = (m_aimWorldPoint - shoulder).normalized;
            Vector3 startHandTarget = shoulder + aimDir * 0.65f;
            Vector3 midArc = Vector3.Lerp(startHandTarget, holsterWorld, 0.5f)
                + transform.right * 0.14f + Vector3.up * 0.08f;

            Vector3 handGoal = QuadraticBezier(startHandTarget, midArc, holsterWorld, back);
            ApplyArmTowardPoint(handGoal, 1f, chestTwist: Mathf.Lerp(0.35f, 0.22f, back), elbowFold: Mathf.Lerp(0f, 0.32f, back));

            if (m_activeProp != null)
            {
                Quaternion tuckedRot = transform.rotation * Quaternion.Euler(35f, -55f, -20f);
                Vector3 toAim = (m_aimWorldPoint - m_activeProp.transform.position).normalized;
                Quaternion aimRot = toAim.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toAim, Vector3.up) : transform.rotation;
                m_activeProp.transform.rotation = Quaternion.Slerp(aimRot, tuckedRot, back);
            }
        }
        else
        {
            float relax = 1f - Smooth01((t - GunStowNormalizedTime) / (1f - GunStowNormalizedTime));
            ApplyArmTowardPoint(holsterWorld, relax, chestTwist: 0.22f * relax, elbowFold: 0.32f * relax);
        }
    }

    private void ApplyAimPose(float weight, Vector3 targetPoint, float recoilDeg)
    {
        if (weight <= 0.001f || m_rightUpperArm == null || m_rightHand == null) return;

        Vector3 aimDir = (targetPoint - m_rightUpperArm.position).normalized;
        if (aimDir.sqrMagnitude < 0.0001f) return;

        Quaternion recoilRot = Quaternion.AngleAxis(-recoilDeg, transform.right);
        Vector3 recoiledAimDir = recoilRot * aimDir;

        if (m_chest != null)
        {
            Vector3 flatAim = Vector3.ProjectOnPlane(aimDir, Vector3.up).normalized;
            Vector3 flatFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (flatAim.sqrMagnitude > 0.001f && flatFwd.sqrMagnitude > 0.001f)
            {
                Quaternion chestDelta = Quaternion.FromToRotation(flatFwd, flatAim);
                m_chest.rotation = Quaternion.Slerp(Quaternion.identity, chestDelta, 0.32f * weight) * m_chest.rotation;
            }
        }

        Vector3 upperVec = m_rightHand.position - m_rightUpperArm.position;
        if (upperVec.sqrMagnitude > 0.0001f)
        {
            Quaternion upperDelta = Quaternion.FromToRotation(upperVec.normalized, recoiledAimDir);
            m_rightUpperArm.rotation = Quaternion.Slerp(Quaternion.identity, upperDelta, 0.88f * weight) * m_rightUpperArm.rotation;
        }

        if (m_rightLowerArm != null)
        {
            Vector3 lowerVec = m_rightHand.position - m_rightLowerArm.position;
            if (lowerVec.sqrMagnitude > 0.0001f)
            {
                Vector3 lowerTargetDir = (targetPoint - m_rightLowerArm.position).normalized;
                Quaternion lowerDelta = Quaternion.FromToRotation(lowerVec.normalized, recoilRot * lowerTargetDir);
                m_rightLowerArm.rotation = Quaternion.Slerp(Quaternion.identity, lowerDelta, 0.92f * weight) * m_rightLowerArm.rotation;
            }
        }

        if (m_activeProp != null)
        {
            Vector3 propToTarget = targetPoint - m_activeProp.transform.position;
            if (propToTarget.sqrMagnitude > 0.001f)
                m_activeProp.transform.rotation = Quaternion.LookRotation(recoilRot * propToTarget.normalized, Vector3.up);
        }
    }

    private void ApplyArmTowardPoint(Vector3 worldGoal, float weight, float chestTwist, float elbowFold)
    {
        if (weight <= 0.001f || m_rightUpperArm == null || m_rightHand == null) return;

        if (m_chest != null && chestTwist > 0.001f)
        {
            Quaternion twist = Quaternion.AngleAxis(-14f * chestTwist, Vector3.up);
            m_chest.rotation = twist * m_chest.rotation;
        }

        Vector3 upperDir = (worldGoal - m_rightUpperArm.position).normalized;
        Vector3 upperVec = m_rightHand.position - m_rightUpperArm.position;
        if (upperDir.sqrMagnitude > 0.0001f && upperVec.sqrMagnitude > 0.0001f)
        {
            // 팔을 품으로 접을 때는 어깨를 살짝 옆·아래로 빼 줘서 팔꿈치가 몸통을 파고들지 않게 보정
            Vector3 biasedDir = (upperDir + (transform.right * 0.35f + Vector3.down * 0.15f) * elbowFold).normalized;
            Quaternion upperDelta = Quaternion.FromToRotation(upperVec.normalized, biasedDir);
            m_rightUpperArm.rotation = Quaternion.Slerp(Quaternion.identity, upperDelta, 0.9f * weight) * m_rightUpperArm.rotation;
        }

        if (m_rightLowerArm != null)
        {
            Vector3 lowerVec = m_rightHand.position - m_rightLowerArm.position;
            Vector3 lowerGoalDir = (worldGoal - m_rightLowerArm.position).normalized;
            if (lowerVec.sqrMagnitude > 0.0001f && lowerGoalDir.sqrMagnitude > 0.0001f)
            {
                Quaternion lowerDelta = Quaternion.FromToRotation(lowerVec.normalized, lowerGoalDir);
                m_rightLowerArm.rotation = Quaternion.Slerp(Quaternion.identity, lowerDelta, 0.95f * weight) * m_rightLowerArm.rotation;
            }
        }
    }

    // ==========================================
    // [3] 실제 품 속 권총 준비 / 그랩 / 수납
    // ==========================================
    private void CacheRig()
    {
        m_animator = GetComponentInChildren<Animator>();
        if (m_animator != null && m_animator.isHuman)
        {
            m_chest = m_animator.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? m_animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? m_animator.GetBoneTransform(HumanBodyBones.Spine);
            m_rightUpperArm = m_animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            m_rightLowerArm = m_animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            m_rightHand = m_animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
        else
        {
            m_chest = m_rightUpperArm = m_rightLowerArm = m_rightHand = null;
        }
    }

    private void PrepareWeaponsForDraw()
    {
        DestroyActiveProp();

        if (Style != FreeAimStyle.Gun) return;

        // 검을 들고 있으면 먼저 칼집에 수납
        m_weaponController = GetComponentInChildren<WeaponController>();
        if (m_weaponController != null)
        {
            m_swordWasDrawn = m_weaponController.IsDrawn;
            if (m_swordWasDrawn) m_weaponController.SetDrawn(false);
        }

        // 데이비드 품/앞쪽 벨트에 달린 모든 권총(Pirate_Pistol_In_Belt_01/02 등) 찾기 + 위치 기록
        RestoreBeltPistols();
        m_beltPistolSmr = null;
        foreach (Transform t in transform.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t.name.IndexOf("Pistol", StringComparison.OrdinalIgnoreCase) < 0) continue;
            GameObject go = t.gameObject;
            bool wasActive = go.activeSelf;
            m_beltPistols.Add((go, wasActive));

            if (m_beltPistolSmr == null && wasActive && go.TryGetComponent(out SkinnedMeshRenderer smr))
            {
                m_beltPistolSmr = smr;
                m_holsterLocalPos = transform.InverseTransformPoint(smr.bounds.center);
            }
        }
    }

    /// <summary>손이 품에 닿는 순간 품 속 권총을 숨기고, 그대로 추출한 실제 권총을 오른손에 쥡니다.</summary>
    private void GrabWeaponIntoHand()
    {
        if (m_weaponInHand) return;
        m_weaponInHand = true;

        if (Style != FreeAimStyle.Gun) return;

        Transform attachParent = m_rightHand != null ? m_rightHand : transform;
        GameObject customPrefab = m_unit.PlayerData != null ? m_unit.PlayerData.freeAimWeaponPrefab : null;

        if (customPrefab != null)
        {
            m_activeProp = Instantiate(customPrefab, attachParent);
            m_activeProp.transform.localPosition = Vector3.zero;
            m_activeProp.transform.localRotation = Quaternion.identity;
            m_muzzleTransform = FindChildIgnoreCase(m_activeProp.transform, "Muzzle")?.transform ?? m_activeProp.transform;
        }
        else if (m_beltPistolSmr != null)
        {
            // 품 속 권총이 켜진 상태에서 실제 메쉬·머티리얼 그대로 추출
            m_activeProp = BattleFreeAimFx.CreatePistolFromBelt(m_beltPistolSmr, out m_muzzleTransform);
            if (m_activeProp != null)
            {
                m_activeProp.transform.SetParent(attachParent, false);
                m_activeProp.transform.localPosition = m_rightHand != null ? Vector3.zero : new Vector3(0.32f, 1.38f, 0.35f);
            }
        }

        // 앞쪽에 남아있는 벨트 권총 메시 전부 숨김 (01/02 모두)
        for (int i = 0; i < m_beltPistols.Count; i++)
        {
            if (m_beltPistols[i].go != null) m_beltPistols[i].go.SetActive(false);
        }
    }

    /// <summary>손이 품에 돌아오는 순간 손 속 권총을 없애고 품 속 권총과 검을 복구합니다.</summary>
    private void StowWeaponBackToBelt()
    {
        m_weaponInHand = false;
        DestroyActiveProp();

        RestoreBeltPistols();

        if (m_weaponController != null)
        {
            if (m_swordWasDrawn) m_weaponController.SetDrawn(true);
            m_weaponController = null;
        }
        m_swordWasDrawn = false;
    }

    private void RestoreBeltPistols()
    {
        for (int i = 0; i < m_beltPistols.Count; i++)
        {
            var entry = m_beltPistols[i];
            if (entry.go != null) entry.go.SetActive(entry.wasActive);
        }
        m_beltPistols.Clear();
        m_beltPistolSmr = null;
    }

    private void FinishHolsterImmediate()
    {
        StowWeaponBackToBelt();
        m_phase = AimPhase.Idle;
        m_phaseTime = 0f;
        m_recoilAngle = 0f;
    }

    private void DestroyActiveProp()
    {
        if (m_activeProp != null)
        {
            // 런타임 BakeMesh 메모리 정리
            if (m_activeProp.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null
                && mf.sharedMesh.name.Contains("(runtime)"))
            {
                Destroy(mf.sharedMesh);
            }
            Destroy(m_activeProp);
            m_activeProp = null;
        }
        m_muzzleTransform = null;
    }

    private float GetDrawDuration() => Style == FreeAimStyle.Gun ? GunDrawDuration : MagicDrawDuration;

    private Vector3 GetMuzzleWorldPosition()
    {
        if (m_muzzleTransform != null) return m_muzzleTransform.position;
        if (m_rightHand != null)
        {
            Vector3 toAim = (m_aimWorldPoint - m_rightHand.position).normalized;
            return m_rightHand.position + (toAim.sqrMagnitude > 0.001f ? toAim : transform.forward) * 0.2f;
        }
        return transform.position + Vector3.up * 1.4f + transform.forward * 0.45f;
    }

    private static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    private static Vector3 QuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    private static void RestoreCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private static GameObject FindChildIgnoreCase(Transform root, string targetName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(t.name, targetName, StringComparison.OrdinalIgnoreCase))
                return t.gameObject;
        }
        return null;
    }
}
