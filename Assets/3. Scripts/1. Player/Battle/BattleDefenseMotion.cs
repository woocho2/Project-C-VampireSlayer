using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 적 턴 방어 입력(회피 Q / 패링 E)에 맞춰 캐릭터의 절차적 방어 애니메이션과 위치 연출을 재생합니다.
/// - 회피(Q): 누르는 즉시 적 반대 방향으로 뒤로 살짝 스텝백 + 상체 회피 기울임 → 원래 자리(originalPosition)로 복귀
/// - 패링(E): 데이비드는 검을 대각선으로 들어 올리는 가드, 테레스는 양손 마법 방벽 전개 →
///            패링 성공 시 충격 반동과 함께 공격을 바깥으로 쳐내는 튕겨내기(Deflect) 자세
/// </summary>
[RequireComponent(typeof(UnitController))]
public sealed class BattleDefenseMotion : MonoBehaviour
{
    private enum MotionState { None, Dodge, ParryGuard, ParryDeflect }

    [Header("회피 연출")]
    [SerializeField, Tooltip("회피 시 뒤로 물러나는 거리(m)")]
    private float dodgeBackDistance = 0.72f;
    [SerializeField, Tooltip("회피 시 옆으로 살짝 비켜서는 거리(m)")]
    private float dodgeSideDistance = 0.16f;
    [SerializeField, Tooltip("뒤로 빠지는 데 걸리는 시간(초)")]
    private float dodgeOutDuration = 0.13f;
    [SerializeField, Tooltip("물러난 자세를 유지하는 시간(초)")]
    private float dodgeHoldDuration = 0.14f;
    [SerializeField, Tooltip("원래 자리로 돌아오는 시간(초)")]
    private float dodgeReturnDuration = 0.24f;

    [Header("패링 연출")]
    [SerializeField, Tooltip("패링 시도 시 살짝 뒤로 버티는 거리(m)")]
    private float parryBraceBack = 0.14f;
    [SerializeField, Tooltip("패링 성공 시 충격으로 살짝 밀리는 거리(m)")]
    private float parryImpactBack = 0.24f;
    [SerializeField, Tooltip("가드를 올리는 시간(초)")]
    private float parryRaiseDuration = 0.08f;
    [SerializeField, Tooltip("가드 유지 시간(초)")]
    private float parryHoldDuration = 0.20f;
    [SerializeField, Tooltip("가드를 푸는 시간(초)")]
    private float parryRecoverDuration = 0.20f;
    [SerializeField, Tooltip("패링 성공 튕겨내기 모션 길이(초, 게임 시간 기준이라 슬로모션 중 자세 유지)")]
    private float parryDeflectDuration = 0.36f;

    private UnitController m_unit;
    private Animator m_animator;
    private Transform m_chest;
    private Transform m_rightUpperArm;
    private Transform m_rightLowerArm;
    private Transform m_rightHand;
    private Transform m_leftUpperArm;
    private Transform m_leftLowerArm;
    private Transform m_leftHand;
    private bool m_rigCached;

    private MotionState m_state = MotionState.None;
    private float m_elapsed;
    private Vector3 m_startOffset;
    private Vector3 m_targetOffset;
    private Vector3 m_currentOffset;
    private Vector3 m_attackDir; // 나 → 적 수평 방향
    private float m_dodgeSideSign = 1f;

    private GameObject m_wardRing;
    private static Material s_wardMaterial;

    private bool IsCaster => m_unit.PlayerData != null && m_unit.PlayerData.twinEnergyBolts;

    private void Awake()
    {
        m_unit = GetComponent<UnitController>();
    }

    private void OnDisable()
    {
        ResetImmediately();
    }

    // ==========================================
    // [1] 외부 호출 API
    // ==========================================
    /// <summary>Q(회피) 입력 즉시 호출: 적 반대 방향으로 살짝 뒤로 스텝하며 상체를 비킵니다.</summary>
    public void PlayDodge(Transform attacker)
    {
        if (m_unit == null || m_unit.currentHP <= 0) return;
        EnsureRig();
        ClearWardRing();

        m_attackDir = GetDirectionToAttacker(attacker);
        Vector3 back = -m_attackDir;
        Vector3 right = Vector3.Cross(Vector3.up, m_attackDir).normalized;

        // 연타 시 좌우를 번갈아 살짝 비켜 단조롭지 않게
        m_dodgeSideSign = -m_dodgeSideSign;
        m_startOffset = m_currentOffset;
        m_targetOffset = back * dodgeBackDistance + right * (dodgeSideDistance * m_dodgeSideSign);
        m_state = MotionState.Dodge;
        m_elapsed = 0f;
    }

    /// <summary>회피 판정 성공 시 호출: 깔끔한 회피 감각을 더해 줍니다.</summary>
    public void OnDodgeSuccess(Transform attacker)
    {
        if (m_unit == null || m_unit.currentHP <= 0) return;
        if (m_state != MotionState.Dodge) PlayDodge(attacker);
        else
        {
            // 회피 성공 순간 살짝 더 여유 있게 빠짐
            m_targetOffset += (-m_attackDir) * 0.14f;
        }
    }

    /// <summary>E(패링) 입력 즉시 호출: 데이비드는 검 가드, 테레스는 마법 방벽 가드를 올립니다.</summary>
    public void PlayParryAttempt(Transform attacker)
    {
        if (m_unit == null || m_unit.currentHP <= 0) return;
        EnsureRig();

        m_attackDir = GetDirectionToAttacker(attacker);
        m_startOffset = m_currentOffset;
        m_targetOffset = -m_attackDir * parryBraceBack;
        m_state = MotionState.ParryGuard;
        m_elapsed = 0f;

        if (IsCaster) SpawnWardRing(bright: false);
    }

    /// <summary>패링 판정 성공 시 호출: 공격을 막아내고 바깥으로 튕겨내는 모션으로 전환합니다.</summary>
    public void OnParrySuccess(Transform attacker)
    {
        if (m_unit == null || m_unit.currentHP <= 0) return;
        EnsureRig();

        m_attackDir = GetDirectionToAttacker(attacker);
        m_startOffset = m_currentOffset;
        m_targetOffset = -m_attackDir * parryImpactBack;
        m_state = MotionState.ParryDeflect;
        m_elapsed = 0f;

        if (IsCaster) SpawnWardRing(bright: true);
    }

    /// <summary>반격 돌진 직전에 호출: 현재 위치에서 바로 반격 애니메이션이 자연스럽게 이어지도록 포즈만 정리합니다.</summary>
    public void ResetPoseForCounter()
    {
        m_state = MotionState.None;
        m_elapsed = 0f;
        m_currentOffset = Vector3.zero;
        m_startOffset = Vector3.zero;
        m_targetOffset = Vector3.zero;
        ClearWardRing();
    }

    /// <summary>방어 종료 또는 비활성화 시 원래 위치와 상태를 즉시 복구합니다.</summary>
    public void ResetImmediately()
    {
        bool hadOffset = m_currentOffset.sqrMagnitude > 0.00001f;
        m_state = MotionState.None;
        m_elapsed = 0f;
        m_currentOffset = Vector3.zero;
        m_startOffset = Vector3.zero;
        m_targetOffset = Vector3.zero;
        ClearWardRing();

        if (hadOffset && m_unit != null)
            transform.position = m_unit.originalPosition;
    }

    // ==========================================
    // [2] 매 프레임 위치 & 절차적 본 포즈 갱신
    // ==========================================
    private void LateUpdate()
    {
        if (m_state == MotionState.None) return;

        switch (m_state)
        {
            case MotionState.Dodge:
                TickDodge(Time.unscaledDeltaTime);
                break;
            case MotionState.ParryGuard:
                TickParryGuard(Time.unscaledDeltaTime);
                break;
            case MotionState.ParryDeflect:
                // 반격 직전 슬로모션(ParrySlowMotion) 중 튕겨내기 자세가 멋지게 걸려 있도록 게임 시간 기준
                TickParryDeflect(Time.deltaTime);
                break;
        }
    }

    private void TickDodge(float dt)
    {
        m_elapsed += dt;
        float outEnd = dodgeOutDuration;
        float holdEnd = outEnd + dodgeHoldDuration;
        float total = holdEnd + dodgeReturnDuration;

        float poseWeight;
        float crouchDip;

        if (m_elapsed < outEnd)
        {
            float t = EaseOutCubic(m_elapsed / Mathf.Max(0.01f, outEnd));
            m_currentOffset = Vector3.Lerp(m_startOffset, m_targetOffset, t);
            poseWeight = t;
            crouchDip = Mathf.Sin(t * Mathf.PI * 0.5f) * 0.08f;
        }
        else if (m_elapsed < holdEnd)
        {
            m_currentOffset = m_targetOffset;
            poseWeight = 1f;
            crouchDip = 0.08f;
        }
        else if (m_elapsed < total)
        {
            float t = Smooth01((m_elapsed - holdEnd) / Mathf.Max(0.01f, dodgeReturnDuration));
            m_currentOffset = Vector3.Lerp(m_targetOffset, Vector3.zero, t);
            poseWeight = 1f - t;
            crouchDip = (1f - t) * 0.08f;
        }
        else
        {
            m_currentOffset = Vector3.zero;
            transform.position = m_unit.originalPosition;
            m_state = MotionState.None;
            return;
        }

        transform.position = m_unit.originalPosition + m_currentOffset + Vector3.down * crouchDip;
        ApplyDodgePose(poseWeight);
    }

    private void TickParryGuard(float dt)
    {
        m_elapsed += dt;
        float raiseEnd = parryRaiseDuration;
        float holdEnd = raiseEnd + parryHoldDuration;
        float total = holdEnd + parryRecoverDuration;

        float weight;
        if (m_elapsed < raiseEnd)
        {
            float t = EaseOutCubic(m_elapsed / Mathf.Max(0.01f, raiseEnd));
            m_currentOffset = Vector3.Lerp(m_startOffset, m_targetOffset, t);
            weight = t;
        }
        else if (m_elapsed < holdEnd)
        {
            m_currentOffset = m_targetOffset;
            weight = 1f;
        }
        else if (m_elapsed < total)
        {
            float t = Smooth01((m_elapsed - holdEnd) / Mathf.Max(0.01f, parryRecoverDuration));
            m_currentOffset = Vector3.Lerp(m_targetOffset, Vector3.zero, t);
            weight = 1f - t;
        }
        else
        {
            m_currentOffset = Vector3.zero;
            transform.position = m_unit.originalPosition;
            ClearWardRing();
            m_state = MotionState.None;
            return;
        }

        transform.position = m_unit.originalPosition + m_currentOffset;
        ApplyParryPose(weight, deflectSwing: 0f);
        UpdateWardRingTransform(weight);
    }

    private void TickParryDeflect(float dt)
    {
        m_elapsed += dt;
        float total = Mathf.Max(0.05f, parryDeflectDuration);
        float u = Mathf.Clamp01(m_elapsed / total);

        // 초반(0~0.25): 충격을 버티며 뒤로 밀림 → 중반(0.25~0.7): 바깥으로 쳐내며 버팀 → 후반: 제자리로 복귀
        float offsetFactor = u < 0.25f
            ? EaseOutCubic(u / 0.25f)
            : 1f - Smooth01((u - 0.55f) / 0.45f);
        m_currentOffset = Vector3.Lerp(m_startOffset, m_targetOffset, Mathf.Clamp01(offsetFactor));
        if (u > 0.55f) m_currentOffset = Vector3.Lerp(m_targetOffset, Vector3.zero, Smooth01((u - 0.55f) / 0.45f));

        // 튕겨내기 스윙 커브: 0→1 빠르게 쳐낸 뒤 자세 유지 후 서서히 복귀
        float deflectSwing = u < 0.35f
            ? EaseOutCubic(u / 0.35f)
            : 1f - Smooth01((u - 0.7f) / 0.3f) * 0.4f;
        float poseWeight = u < 0.72f ? 1f : 1f - Smooth01((u - 0.72f) / 0.28f);

        transform.position = m_unit.originalPosition + m_currentOffset;
        ApplyParryPose(poseWeight, deflectSwing);
        UpdateWardRingTransform(poseWeight);

        if (u >= 1f)
        {
            m_currentOffset = Vector3.zero;
            transform.position = m_unit.originalPosition;
            ClearWardRing();
            m_state = MotionState.None;
        }
    }

    // ==========================================
    // [3] 절차적 본 포즈 (회피 / 검 패링 / 마법 방벽 패링)
    // ==========================================
    private void ApplyDodgePose(float weight)
    {
        if (weight <= 0.001f || m_chest == null) return;

        Vector3 right = Vector3.Cross(Vector3.up, m_attackDir).normalized;
        // 상체를 뒤로 살짝 젖히면서 옆으로 비틀어 공격을 흘리는 느낌
        Quaternion leanBack = Quaternion.AngleAxis(-17f * weight, right);
        Quaternion twistSide = Quaternion.AngleAxis(18f * m_dodgeSideSign * weight, Vector3.up);
        m_chest.rotation = twistSide * leanBack * m_chest.rotation;

        // 팔을 몸쪽으로 살짝 당겨 균형 잡기
        if (m_rightUpperArm != null && m_rightHand != null)
        {
            Vector3 goal = transform.position + Vector3.up * 1.15f + right * 0.42f - m_attackDir * 0.15f;
            AimArmChain(m_rightUpperArm, m_rightLowerArm, m_rightHand, goal, 0.45f * weight);
        }
        if (m_leftUpperArm != null && m_leftHand != null)
        {
            Vector3 goal = transform.position + Vector3.up * 1.18f - right * 0.38f + m_attackDir * 0.15f;
            AimArmChain(m_leftUpperArm, m_leftLowerArm, m_leftHand, goal, 0.45f * weight);
        }
    }

    private void ApplyParryPose(float weight, float deflectSwing)
    {
        if (weight <= 0.001f) return;

        Vector3 fwd = m_attackDir;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        if (IsCaster)
        {
            // 테레스: 양손을 가슴 앞으로 교차/전개해 마법 방벽으로 막아내고, 성공 시 양팔을 바깥으로 밀어냄
            if (m_chest != null)
            {
                float leanDeg = Mathf.Lerp(10f, -6f, deflectSwing);
                m_chest.rotation = Quaternion.AngleAxis(leanDeg * weight, right) * m_chest.rotation;
            }

            float spread = Mathf.Lerp(0.14f, 0.46f, deflectSwing);
            float forwardReach = Mathf.Lerp(0.46f, 0.62f, deflectSwing);
            float height = Mathf.Lerp(1.36f, 1.44f, deflectSwing);

            Vector3 rGoal = transform.position + Vector3.up * height + fwd * forwardReach + right * spread;
            Vector3 lGoal = transform.position + Vector3.up * (height - 0.04f) + fwd * forwardReach - right * spread;

            AimArmChain(m_rightUpperArm, m_rightLowerArm, m_rightHand, rGoal, 0.92f * weight);
            AimArmChain(m_leftUpperArm, m_leftLowerArm, m_leftHand, lGoal, 0.92f * weight);
        }
        else
        {
            // 데이비드: 상체를 단단히 비틀어 검을 가슴 앞 대각선으로 올려 막고, 성공 시 오른쪽 바깥으로 칼을 쳐냄
            if (m_chest != null)
            {
                float yaw = Mathf.Lerp(-22f, 16f, deflectSwing);
                float pitch = Mathf.Lerp(9f, -5f, deflectSwing);
                Quaternion chestRot = Quaternion.AngleAxis(yaw * weight, Vector3.up)
                    * Quaternion.AngleAxis(pitch * weight, right);
                m_chest.rotation = chestRot * m_chest.rotation;
            }

            // 오른팔(검): 가드 시 왼쪽 가슴 앞쪽 상단 → 튕겨낼 때 오른쪽 바깥쪽으로 크게 쳐냄
            Vector3 guardHandGoal = transform.position + Vector3.up * 1.42f + fwd * 0.45f - right * 0.10f;
            Vector3 deflectHandGoal = transform.position + Vector3.up * 1.38f + fwd * 0.48f + right * 0.58f;
            Vector3 rGoal = Vector3.Lerp(guardHandGoal, deflectHandGoal, deflectSwing);
            AimArmChain(m_rightUpperArm, m_rightLowerArm, m_rightHand, rGoal, 0.92f * weight);

            // 왼팔: 가드 시 칼등을 받치듯 앞으로 → 튕겨낼 때 뒤로 빼며 반동 균형
            Vector3 lGuard = transform.position + Vector3.up * 1.24f + fwd * 0.34f - right * 0.24f;
            Vector3 lDeflect = transform.position + Vector3.up * 1.16f - fwd * 0.08f - right * 0.46f;
            AimArmChain(m_leftUpperArm, m_leftLowerArm, m_leftHand, Vector3.Lerp(lGuard, lDeflect, deflectSwing), 0.72f * weight);
        }
    }

    private static void AimArmChain(Transform upper, Transform lower, Transform hand, Vector3 worldGoal, float weight)
    {
        if (weight <= 0.001f || upper == null || hand == null) return;

        Vector3 upperVec = hand.position - upper.position;
        Vector3 targetVec = worldGoal - upper.position;
        if (upperVec.sqrMagnitude > 0.0001f && targetVec.sqrMagnitude > 0.0001f)
        {
            Quaternion delta = Quaternion.FromToRotation(upperVec.normalized, targetVec.normalized);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight) * upper.rotation;
        }

        if (lower != null)
        {
            Vector3 lowerVec = hand.position - lower.position;
            Vector3 lowerTarget = worldGoal - lower.position;
            if (lowerVec.sqrMagnitude > 0.0001f && lowerTarget.sqrMagnitude > 0.0001f)
            {
                Quaternion delta = Quaternion.FromToRotation(lowerVec.normalized, lowerTarget.normalized);
                lower.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight * 0.95f) * lower.rotation;
            }
        }
    }

    // ==========================================
    // [4] 테레스 마법 방벽 링 연출 (피부 착색 라이트 없음)
    // ==========================================
    private void SpawnWardRing(bool bright)
    {
        ClearWardRing();
        if (!EnsureWardMaterial()) return;

        var go = new GameObject("ParryWardRing");
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = s_wardMaterial;
        line.useWorldSpace = false;
        line.loop = true;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = 24;
        line.startWidth = line.endWidth = bright ? 0.048f : 0.026f;

        float radius = bright ? 0.56f : 0.42f;
        for (int i = 0; i < line.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / line.positionCount;
            line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }

        Color col = bright ? new Color(0.75f, 0.95f, 1f, 0.95f) : new Color(0.55f, 0.85f, 1f, 0.55f);
        line.startColor = line.endColor = col;

        m_wardRing = go;
        UpdateWardRingTransform(1f);

        if (bright)
        {
            go.transform.localScale = Vector3.one * 0.7f;
            go.transform.DOScale(Vector3.one * 1.45f, 0.26f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(go);
            DOVirtual.Float(0.95f, 0f, 0.28f, a =>
            {
                if (line == null) return;
                col.a = a;
                line.startColor = line.endColor = col;
            }).SetEase(Ease.InQuad).SetUpdate(true).SetLink(go);
        }
    }

    private void UpdateWardRingTransform(float weight)
    {
        if (m_wardRing == null) return;
        Vector3 pos = transform.position + Vector3.up * 1.32f + m_attackDir * 0.62f;
        m_wardRing.transform.position = pos;
        if (m_attackDir.sqrMagnitude > 0.001f)
            m_wardRing.transform.rotation = Quaternion.LookRotation(m_attackDir, Vector3.up);
        if (m_state == MotionState.ParryGuard)
            m_wardRing.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1f, weight);
    }

    private void ClearWardRing()
    {
        if (m_wardRing != null)
        {
            Destroy(m_wardRing);
            m_wardRing = null;
        }
    }

    private static bool EnsureWardMaterial()
    {
        if (s_wardMaterial != null) return true;
        Shader shader = Resources.Load<Shader>("Shaders/AdditiveFx");
        if (shader == null || !shader.isSupported) return false;
        s_wardMaterial = new Material(shader) { name = "ParryWard Additive (runtime)" };
        s_wardMaterial.SetFloat("_Intensity", 1.8f);
        return true;
    }

    // ==========================================
    // [5] 내부 유틸
    // ==========================================
    private void EnsureRig()
    {
        if (m_rigCached && m_animator != null) return;
        m_animator = GetComponentInChildren<Animator>();
        if (m_animator != null && m_animator.isHuman)
        {
            m_chest = m_animator.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? m_animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? m_animator.GetBoneTransform(HumanBodyBones.Spine);
            m_rightUpperArm = m_animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            m_rightLowerArm = m_animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            m_rightHand = m_animator.GetBoneTransform(HumanBodyBones.RightHand);
            m_leftUpperArm = m_animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            m_leftLowerArm = m_animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            m_leftHand = m_animator.GetBoneTransform(HumanBodyBones.LeftHand);
            m_rigCached = true;
        }
    }

    private Vector3 GetDirectionToAttacker(Transform attacker)
    {
        if (attacker != null)
        {
            Vector3 delta = attacker.position - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.0001f) return delta.normalized;
        }
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        return fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
    }

    private static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    private static float EaseOutCubic(float x)
    {
        x = Mathf.Clamp01(x);
        float inv = 1f - x;
        return 1f - inv * inv * inv;
    }
}
