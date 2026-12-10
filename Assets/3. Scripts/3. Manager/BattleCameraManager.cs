using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// 전투 카메라를 일관된 "등 뒤 3인칭 규칙"으로 통일하는 매니저입니다.
///
///  - Overview     : 턴 사이 전체 화면 (씬의 BaseCam)
///  - OverShoulder : 아군 턴 기본. 행동하는 캐릭터 오른쪽 등 뒤에서 적을 바라봄
///  - FreeAim      : 아군 자유 조준(우클릭). 오른쪽 어깨 너머 조준 시점
///  - TwoShot      : 아군 공격. 캐릭터 등 뒤에서 적을 타격하는 모습을 따라감
///  - Defend       : 적 단일 패턴 방어. 패턴 시작 즉시 "플레이어 뒤 + 위쪽"에 미리 고정해
///                   적이 달려와 발차기·할퀴기를 하는 전 과정을 카메라 흔들림·전환 없이 한눈에 읽게 함
///  - DefendWide   : 적 전체(광역) 패턴 방어. 파티 중심 "뒤 + 위쪽"에서 아군 전원과 적 모션을 함께 비춤
///  - Counter      : 완벽 패링 반격. 방어 구도와 같은 등 뒤 축에서 앞으로 살짝 파고들어 타격감을 줌
/// </summary>
[DefaultExecutionOrder(-200)] // CinemachineBrain보다 먼저 카메라 위치를 갱신
public class BattleCameraManager : MonoBehaviour
{
    private const int CurrentPresetVersion = 4;

    public static BattleCameraManager Instance { get; private set; }

    public enum Shot { OverShoulder, Threat, TwoShot, Counter, Defend, DefendWide, SkillSelection, FreeAim, EnemyTarget, AllyTarget }

    [Serializable]
    public struct ShotSettings
    {
        [Tooltip("0 = 두 캐릭터를 잇는 선의 정옆에서, 값이 클수록 첫 번째 캐릭터(A)의 등 뒤쪽에서 봅니다.")]
        [Range(-80f, 85f)] public float angle;
        [Tooltip("카메라 기준점: 0 = A 위치, 1 = B 위치")]
        [Range(0f, 1f)] public float anchor;
        [Tooltip("바라보는 점: 0 = A, 1 = B")]
        [Range(0f, 1f)] public float lookAt;
        [Tooltip("카메라 높이(m, 바닥 기준)")] public float height;
        [Tooltip("바라보는 점의 높이(m, 바닥 기준)")] public float lookHeight;
        [Tooltip("최소 거리(m)")] public float minDistance;
        [Tooltip("두 캐릭터가 모두 화면에 들어오도록 거리를 늘리는 정도 (0 = 사용 안 함, 1 = 딱 맞게)")]
        [Range(0f, 1.5f)] public float fitBoth;
        public float fov;
    }

    [Header("시네머신 카메라 (씬 연결)")]
    public CinemachineCamera BaseCamera;        // 전체 화면 (Overview)
    [Tooltip("씬에 남아 있는 고정 카메라들. 규칙 카메라가 화면을 잡는 동안 끼어들지 않게 우선순위를 낮춰 둡니다.")]
    public CinemachineCamera playerBackCamera;
    public CinemachineCamera playerFrontCamera;
    public CinemachineCamera enemyCamera;

    [Header("전환")]
    [SerializeField, Tooltip("카메라 간 전환 시간(초). 씬 기본값 2초는 턴마다 답답해서 짧게 씁니다.")]
    private float blendTime = 0.45f;
    [SerializeField, Tooltip("켜면 공격/패턴 타임라인 안의 카메라 컷을 그대로 씁니다. 끄면 규칙 카메라로 통일합니다. (인트로는 항상 타임라인 카메라)")]
    private bool useTimelineCameras = false;

    [Header("샷 설정")]
    [SerializeField] private ShotSettings overShoulder = DefaultOverShoulder;
    [SerializeField] private ShotSettings threat = DefaultThreat;
    [SerializeField] private ShotSettings twoShot = DefaultTwoShot;
    [SerializeField, Tooltip("반격: 방어 구도와 같은 등 뒤 방향에서 살짝 앞으로 파고들어 화면 회전 없이 타격감을 줍니다.")]
    private ShotSettings counter = DefaultCounter;
    [SerializeField, Tooltip("적 단일 공격 방어: 패턴 시작 시 미리 플레이어 뒤 + 위쪽에 자리 잡아 발차기·할퀴기 전 과정을 흔들림 없이 보여줍니다.")]
    private ShotSettings defend = DefaultDefend;
    [SerializeField, Tooltip("적 전체(광역) 공격 방어: 파티 중심 뒤 + 위쪽에서 아군 전원과 적의 광역 패턴을 한눈에 보여줍니다.")]
    private ShotSettings defendWide = DefaultDefendWide;

    [Header("방어 구도 세부 고정값 (뒤 + 위쪽 시야)")]
    [SerializeField, Tooltip("적 공격 방어 시 적이 멀리 있을 때의 시선 거리(m). 다가올수록 자연스럽게 가까워집니다.")]
    private float defendLookDistance = 3.40f;
    [SerializeField, Tooltip("방어 시 플레이어가 화면 왼쪽에 자리 잡아 중앙의 적 전신을 가리지 않도록 시선을 오른쪽으로 여는 거리(m)")]
    private float defendSideBias = 0.44f;

    [SerializeField, HideInInspector] private int presetVersion = CurrentPresetVersion;

    private static ShotSettings DefaultOverShoulder => new ShotSettings
    {
        angle = 62f, anchor = 0f, lookAt = 0.85f, height = 1.62f, lookHeight = 1.25f, minDistance = 2.25f, fitBoth = 0f, fov = 44f
    };

    private static ShotSettings DefaultThreat => new ShotSettings
    {
        angle = 68f, anchor = 0f, lookAt = 0.92f, height = 1.48f, lookHeight = 1.35f, minDistance = 2.2f, fitBoth = 0f, fov = 38f
    };

    private static ShotSettings DefaultTwoShot => new ShotSettings
    {
        angle = 58f, anchor = 0.04f, lookAt = 0.88f, height = 1.64f, lookHeight = 1.22f, minDistance = 2.35f, fitBoth = 0f, fov = 44f
    };

    private static ShotSettings DefaultCounter => new ShotSettings
    {
        angle = 54f, anchor = 0.15f, lookAt = 0.90f, height = 1.58f, lookHeight = 1.18f, minDistance = 2.25f, fitBoth = 0f, fov = 41f
    };

    private static ShotSettings DefaultDefend => new ShotSettings
    {
        angle = 58f, anchor = 0f, lookAt = 0.72f, height = 1.94f, lookHeight = 1.24f, minDistance = 2.35f, fitBoth = 0f, fov = 47f
    };

    private static ShotSettings DefaultEnemyTarget => new ShotSettings
    {
        angle = 54f, anchor = 0.25f, lookAt = 0.95f, height = 2.05f, lookHeight = 1.12f, minDistance = 2.85f, fitBoth = 0f, fov = 45f
    };

    private static ShotSettings DefaultAllyTarget => new ShotSettings
    {
        angle = 26f, anchor = 0f, lookAt = 0f, height = 1.90f, lookHeight = 0.95f, minDistance = 3.20f, fitBoth = 0f, fov = 42f
    };

    private static ShotSettings DefaultDefendWide => new ShotSettings
    {
        angle = 74f, anchor = 0f, lookAt = 0.70f, height = 2.28f, lookHeight = 1.15f, minDistance = 4.25f, fitBoth = 0f, fov = 50f
    };

    [Serializable]
    private struct SkillSelectionSettings
    {
        [Tooltip("정면에서 카메라를 비스듬히 놓는 각도입니다.")]
        [Range(0f, 35f)] public float angle;
        [Min(.5f)] public float distance;
        public float cameraHeight;
        public float lookHeight;
        [Tooltip("시선을 오른쪽으로 옮겨 캐릭터가 화면 왼쪽에 오도록 합니다.")]
        public float framingOffset;
        [Range(15f, 75f)] public float fov;
    }

    [Header("스킬 선택 정면 카메라")]
    [SerializeField] private SkillSelectionSettings skillSelection = new SkillSelectionSettings
    {
        angle = 8f,
        distance = 2.85f,
        cameraHeight = 1.57f,
        lookHeight = 1.39f,
        framingOffset = .45f,
        fov = 34f
    };

    [Serializable]
    private struct FreeAimSettings
    {
        [Tooltip("캐릭터 오른쪽 어깨 기준 옆 오프셋(m)")]
        public float shoulderRight;
        [Tooltip("카메라 높이(m, 바닥 기준)")]
        public float cameraHeight;
        [Tooltip("캐릭터 등 뒤 거리(m)")]
        public float backDistance;
        [Tooltip("조준 시작 시 겨눌 적 중심 높이(m)")]
        public float initialTargetHeight;
        [Range(15f, 75f)] public float fov;
        [Tooltip("마우스 이동 감도")]
        public float mouseSensitivity;
        [Tooltip("초기 방향 기준 좌우 최대 조준 각도")]
        [Range(10f, 80f)] public float maxYawOffset;
        [Tooltip("아래로 내릴 수 있는 최소 피치 각도 (음수 = 위를 봄)")]
        [Range(-45f, 0f)] public float minPitch;
        [Tooltip("아래로 내릴 수 있는 최대 피치 각도 (양수 = 아래를 봄)")]
        [Range(0f, 45f)] public float maxPitch;
    }

    [Header("자유 조준 카메라 (우클릭)")]
    [SerializeField] private FreeAimSettings freeAim = new FreeAimSettings
    {
        shoulderRight = 0.56f,
        cameraHeight = 1.56f,
        backDistance = 1.50f,
        initialTargetHeight = 1.15f,
        fov = 36f,
        mouseSensitivity = 0.14f,
        maxYawOffset = 52f,
        minPitch = -24f,
        maxPitch = 28f
    };

    [Header("연출감 (핸드헬드 호흡 · 3분할 여백)")]
    [SerializeField, Tooltip("아군 턴 대기 중 미세한 호흡 흔들림 크기(m). 적 공격 방어·자유 조준·반격 중에는 시야 고정을 위해 자동으로 꺼집니다.")]
    private float handheldSway = 0.012f;
    [SerializeField, Tooltip("아군 턴 어깨 너머 샷에서 시선을 옆으로 열어 플레이어를 화면 왼쪽 1/3에 배치하는 거리(m)")]
    private float shoulderFramingBias = 0.36f;

    [Header("움직임")]
    [SerializeField, Tooltip("캐릭터가 움직일 때 카메라가 따라가는 부드러움(초)")]
    private float followSmoothTime = 0.25f;
    [SerializeField, Tooltip("두 캐릭터를 화면에 넣을 때 좌우 여유(m)")]
    private float fitMargin = 1.2f;

    private CinemachineCamera m_actionCam;
    private Transform m_a, m_b;
    private ShotSettings m_shot;
    private Shot m_currentShot;
    private bool m_skillOrbit;
    private float m_skillSelectionYawOffset;
    private float m_freeAimBaseYaw;
    private float m_freeAimBasePitch;
    private float m_freeAimYawOffset;
    private float m_freeAimPitchOffset;
    private Vector3 m_defendAnchorPos;
    private Vector3 m_defendEnemyOrigin;
    private float m_defendPartySpan;
    private bool m_active;
    private float m_sideSign = 1f;
    private Vector3 m_velocity;
    private float m_fov;

    private float m_shakeStrength;
    private float m_shakeDuration;
    private float m_shakeTimeLeft;

    private float m_fovPulsePeak;
    private float m_fovPulseDuration;
    private float m_fovPulseTimeLeft;

    private Quaternion m_baseRotation = Quaternion.identity;
    private Vector3 m_lastSway;
    private Vector3 m_lastShake;

    public bool UseTimelineCameras => useTimelineCameras;
    public bool IsActionCamActive => m_active;

    // ==========================================
    // [1] 초기화 및 프리셋 마이그레이션
    // ==========================================
    private void OnValidate()
    {
        UpgradePresetsIfNeeded();
    }

    private void UpgradePresetsIfNeeded()
    {
        if (presetVersion >= CurrentPresetVersion) return;
        overShoulder = DefaultOverShoulder;
        threat = DefaultThreat;
        twoShot = DefaultTwoShot;
        counter = DefaultCounter;
        defend = DefaultDefend;
        defendWide = DefaultDefendWide;
        defendLookDistance = 3.40f;
        defendSideBias = 0.44f;
        shoulderFramingBias = 0.36f;
        blendTime = 0.45f;
        presetVersion = CurrentPresetVersion;
    }

    private void Awake()
    {
        UpgradePresetsIfNeeded();

        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        var go = new GameObject("ActionCamera (규칙 카메라)");
        m_actionCam = go.AddComponent<CinemachineCamera>();
        if (BaseCamera != null) m_actionCam.Lens = BaseCamera.Lens;
        m_actionCam.Priority = 0;
    }

    private void Start()
    {
        CinemachineBrain brain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
        if (brain != null) brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendTime);

        if (BattleManager.Instance != null)
        {
            ApplyTimelineCameraPolicy(BattleManager.Instance.playerAttackDirector);
            ApplyTimelineCameraPolicy(BattleManager.Instance.enemyAttackDirector);
        }
    }

    /// <summary>규칙 카메라를 쓸 때, 디렉터의 시네머신 트랙 연결을 끊어 타임라인 카메라 컷이 끼어들지 않게 합니다. (에셋은 수정하지 않음)</summary>
    public void ApplyTimelineCameraPolicy(PlayableDirector director)
    {
        if (useTimelineCameras || director == null || !(director.playableAsset is TimelineAsset timeline)) return;
        foreach (TrackAsset track in timeline.GetOutputTracks())
            if (track is CinemachineTrack) director.SetGenericBinding(track, null);
        if (director.playableGraph.IsValid()) director.RebuildGraph();
    }

    // ==========================================
    // [2] 샷 전환
    // ==========================================
    /// <summary>
    /// 액션 샷으로 전환합니다. a = 기준 캐릭터(어깨 너머/뒤쪽 기준), b = 상대.
    /// 이미 액션 샷이면 카메라가 부드럽게 이동하고, 전체 화면에서 넘어올 때는 시네머신 전환(blendTime)으로 넘어갑니다.
    /// </summary>
    public void ShowShot(Shot shot, Transform a, Transform b)
    {
        if (a == null || b == null) return;

        // 스킬 선택창 전환은 캐릭터를 가로지르지 않고 옆으로 돌아갑니다.
        m_skillOrbit = m_active && m_a == a && (shot == Shot.SkillSelection || m_currentShot == Shot.SkillSelection);
        m_currentShot = shot;
        m_shot = GetSettings(shot);
        m_a = a;
        m_b = b;
        m_skillSelectionYawOffset = shot == Shot.SkillSelection
            ? (a.GetComponent<UnitController>()?.PlayerData?.SkillSelectionYawOffset ?? 0f)
            : 0f;

        if (shot == Shot.Defend || shot == Shot.DefendWide)
            CaptureDefendSnapshot(shot, a, b);

        m_sideSign = ChooseSide();

        bool wasActive = m_active;
        m_active = true;
        LowerOtherCameras();

        if (!wasActive)
        {
            // 전체 화면에서 넘어올 때는 목표 위치에 바로 놓고, 화면 전환은 브레인이 부드럽게 처리
            ComputePose(out Vector3 pos, out Quaternion rot);
            m_actionCam.transform.SetPositionAndRotation(pos, rot);
            m_baseRotation = rot;
            m_velocity = Vector3.zero;
            m_lastShake = Vector3.zero;
            m_lastSway = Vector3.zero;
            m_fov = TargetFov;
            SetFov(m_fov);
        }
        m_actionCam.Priority = 20;
    }

    /// <summary>
    /// 방어 카메라를 패턴 시작 시점의 아군 원위치·적 원위치 축에 고정합니다.
    /// 이렇게 하면 적이 앞으로 달려오거나 아군이 회피(Q)·패링(E)으로 스텝을 밟아도 카메라가 흔들리거나 급격히 숙여지지 않습니다.
    /// </summary>
    private void CaptureDefendSnapshot(Shot shot, Transform a, Transform b)
    {
        UnitController unitA = a.GetComponent<UnitController>();
        UnitController unitB = b.GetComponent<UnitController>();

        m_defendAnchorPos = unitA != null ? unitA.originalPosition : a.position;
        m_defendEnemyOrigin = unitB != null ? unitB.originalPosition : b.position;
        m_defendPartySpan = 0f;

        if (shot == Shot.DefendWide && BattleManager.Instance != null)
        {
            Vector3 min = new Vector3(float.PositiveInfinity, 0f, float.PositiveInfinity);
            Vector3 max = new Vector3(float.NegativeInfinity, 0f, float.NegativeInfinity);
            int count = 0;
            foreach (UnitController ally in BattleManager.Instance.PlayerUnits)
            {
                if (ally == null || ally.currentHP <= 0) continue;
                Vector3 p = ally.originalPosition;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                count++;
            }
            if (count > 1)
            {
                Vector3 span = max - min;
                span.y = 0f;
                m_defendPartySpan = span.magnitude;
            }
        }
    }

    /// <summary>전체 화면(Overview)으로 돌아갑니다.</summary>
    public void ResetToMainView()
    {
        m_active = false;
        m_skillOrbit = false;
        if (m_actionCam != null) m_actionCam.Priority = 0;
        LowerOtherCameras();
    }

    /// <summary>화면 흔들림. 액션 샷 중에만 적용됩니다. strength = 최대 흔들림(m)</summary>
    public void Shake(float strength, float duration = 0.25f)
    {
        if (strength <= m_shakeStrength * (m_shakeTimeLeft / Mathf.Max(m_shakeDuration, 0.0001f))) return;
        m_shakeStrength = strength;
        m_shakeDuration = duration;
        m_shakeTimeLeft = duration;
    }

    /// <summary>패링·회피·강타 순간 FOV를 짧게 좁히거나 넓혀 타격감과 속도감을 강조합니다. (음수 = 줌인, 양수 = 줌아웃)</summary>
    public void PulseFov(float deltaFov, float duration = 0.22f)
    {
        m_fovPulsePeak = deltaFov;
        m_fovPulseDuration = Mathf.Max(0.05f, duration);
        m_fovPulseTimeLeft = m_fovPulseDuration;
    }

    /// <summary>아군 턴 시작: 행동하는 캐릭터의 어깨 너머로 적을 봅니다. (BattleManager가 호출)</summary>
    public void SetPlayerBackView(Transform activePlayer, Transform enemy) => ShowShot(Shot.OverShoulder, activePlayer, enemy);

    public void RestoreAfterSkillSelection()
    {
        if (m_active && m_currentShot == Shot.SkillSelection)
            SetPlayerBackView(m_a, m_b);
    }

    /// <summary>자유 조준 숄더 카메라로 전환하고 크로스헤어가 대상을 향하도록 초기화합니다.</summary>
    public void EnterFreeAim(Transform shooter, Transform target)
    {
        if (shooter == null || target == null) return;

        m_skillOrbit = false;
        m_currentShot = Shot.FreeAim;
        m_a = shooter;
        m_b = target;

        Vector3 flatToTarget = Vector3.ProjectOnPlane(target.position - shooter.position, Vector3.up);
        float roughYaw = flatToTarget.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(flatToTarget.normalized, Vector3.up).eulerAngles.y
            : shooter.eulerAngles.y;

        Vector3 shoulderPos = shooter.position + Quaternion.Euler(0f, roughYaw, 0f)
            * new Vector3(freeAim.shoulderRight, freeAim.cameraHeight, -freeAim.backDistance);
        Vector3 aimPoint = target.position + Vector3.up * freeAim.initialTargetHeight;
        Vector3 toAim = aimPoint - shoulderPos;
        Quaternion initialRot = toAim.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(toAim.normalized, Vector3.up)
            : Quaternion.Euler(0f, roughYaw, 0f);

        Vector3 euler = initialRot.eulerAngles;
        m_freeAimBaseYaw = euler.y;
        m_freeAimBasePitch = NormalizeSignedAngle(euler.x);
        m_freeAimYawOffset = 0f;
        m_freeAimPitchOffset = 0f;

        bool wasActive = m_active;
        m_active = true;
        LowerOtherCameras();

        if (!wasActive)
        {
            ComputePose(out Vector3 pos, out Quaternion rot);
            m_actionCam.transform.SetPositionAndRotation(pos, rot);
            m_baseRotation = rot;
            m_velocity = Vector3.zero;
            m_lastShake = Vector3.zero;
            m_lastSway = Vector3.zero;
            m_fov = TargetFov;
            SetFov(m_fov);
        }
        m_actionCam.Priority = 20;
    }

    /// <summary>자유 조준 중 마우스 이동량으로 카메라 시선을 회전합니다.</summary>
    public void UpdateFreeAimLook(Vector2 mouseDelta)
    {
        if (!m_active || m_currentShot != Shot.FreeAim) return;

        m_freeAimYawOffset = Mathf.Clamp(
            m_freeAimYawOffset + mouseDelta.x * freeAim.mouseSensitivity,
            -freeAim.maxYawOffset,
            freeAim.maxYawOffset);
        m_freeAimPitchOffset = Mathf.Clamp(
            m_freeAimPitchOffset - mouseDelta.y * freeAim.mouseSensitivity,
            freeAim.minPitch,
            freeAim.maxPitch);
    }

    /// <summary>자유 조준을 마치고 아군 턴 기본 어깨 너머 샷으로 복귀합니다.</summary>
    public void ExitFreeAim()
    {
        if (m_active && m_currentShot == Shot.FreeAim && m_a != null && m_b != null)
            SetPlayerBackView(m_a, m_b);
    }

    /// <summary>현재 화면 정중앙 크로스헤어 기준 히트스캔 레이를 반환합니다.</summary>
    public Ray GetFreeAimRay()
    {
        Camera cam = Camera.main;
        if (cam != null) return cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        return m_actionCam != null
            ? new Ray(m_actionCam.transform.position, m_actionCam.transform.forward)
            : new Ray(Vector3.zero, Vector3.forward);
    }

    private float TargetFov => m_currentShot == Shot.SkillSelection ? skillSelection.fov
        : m_currentShot == Shot.FreeAim ? freeAim.fov
        : m_shot.fov;

    private static float NormalizeSignedAngle(float angle)
    {
        angle = Mathf.Repeat(angle + 180f, 360f) - 180f;
        return angle;
    }

    private void LowerOtherCameras()
    {
        if (playerBackCamera) playerBackCamera.Priority = 9;
        if (playerFrontCamera) playerFrontCamera.Priority = 9;
        if (enemyCamera) enemyCamera.Priority = 9;
    }

    private ShotSettings GetSettings(Shot shot)
    {
        switch (shot)
        {
            case Shot.OverShoulder: return overShoulder;
            case Shot.Threat: return threat;
            case Shot.Counter: return counter;
            case Shot.Defend: return defend;
            case Shot.DefendWide: return defendWide;
            case Shot.EnemyTarget: return DefaultEnemyTarget;
            case Shot.AllyTarget: return DefaultAllyTarget;
            default: return twoShot;
        }
    }

    // ==========================================
    // [3] 매 프레임 카메라 위치 계산
    // ==========================================
    private void LateUpdate()
    {
        if (!m_active || m_a == null || m_b == null) return;
        if (Time.deltaTime <= 0.00001f) return;

        ComputePose(out Vector3 pos, out Quaternion rot);

        float dt = Time.deltaTime;
        float udt = Time.unscaledDeltaTime;
        Transform cam = m_actionCam.transform;
        // 지난 프레임의 흔들림·호흡 오프셋을 뺀 위치에서 부드럽게 따라감 (누적 방지)
        Vector3 current = cam.position - m_lastShake - m_lastSway;
        bool isFreeAim = m_currentShot == Shot.FreeAim;
        bool isFastFollow = m_currentShot == Shot.TwoShot || m_currentShot == Shot.Counter;
        bool isSteadyCombat = isFreeAim
            || m_currentShot == Shot.Defend
            || m_currentShot == Shot.DefendWide
            || m_currentShot == Shot.Counter;

        float posSmooth = isFreeAim ? 0.12f : isFastFollow ? 0.11f : followSmoothTime;
        Vector3 smoothed = m_skillOrbit
            ? SmoothSkillOrbit(current, pos, dt)
            : Vector3.SmoothDamp(current, pos, ref m_velocity, posSmooth, Mathf.Infinity, dt);
        if (m_currentShot == Shot.SkillSelection) rot = SkillSelectionRotation(smoothed);
        float rotSpeed = isFreeAim ? 26f : 10f;
        m_baseRotation = Quaternion.Slerp(m_baseRotation, rot, 1f - Mathf.Exp(-rotSpeed * dt));
        // 수평선이 절대 삐딱하게 기울지 않도록 Z축 롤을 항상 0으로 고정 (어지러움 방지)
        Vector3 forward = m_baseRotation * Vector3.forward;
        Quaternion levelRot = forward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(forward, Vector3.up)
            : rot;

        // FOV 펄스 (패링/회피/강타 순간 현실 시간 기준)
        float fovOffset = 0f;
        if (m_fovPulseTimeLeft > 0f)
        {
            m_fovPulseTimeLeft = Mathf.Max(0f, m_fovPulseTimeLeft - udt);
            float k = m_fovPulseTimeLeft / Mathf.Max(0.0001f, m_fovPulseDuration);
            fovOffset = m_fovPulsePeak * (k * k);
        }

        float fovSpeed = isFreeAim ? 10f : 7f;
        m_fov = Mathf.Lerp(m_fov, TargetFov, 1f - Mathf.Exp(-fovSpeed * dt));
        SetFov(Mathf.Clamp(m_fov + fovOffset, 18f, 75f));

        // 은은한 핸드헬드 호흡감 (적 공격 방어·자유 조준·반격 중에는 정교한 판독을 위해 완전 고정)
        Vector3 sway = Vector3.zero;
        if (!isSteadyCombat && handheldSway > 0f)
        {
            float t = Time.unscaledTime;
            float sx = Mathf.Sin(t * 1.15f) * handheldSway;
            float sy = Mathf.Sin(t * 0.85f + 1.3f) * handheldSway * 0.7f;
            sway = levelRot * new Vector3(sx, sy, 0f);
        }
        m_lastSway = sway;

        // 흔들림은 현실 시간 기준 (히트스톱 중에도 흔들림이 보이도록)
        Vector3 shake = Vector3.zero;
        if (m_shakeTimeLeft > 0f)
        {
            m_shakeTimeLeft -= udt;
            float k = Mathf.Clamp01(m_shakeTimeLeft / m_shakeDuration);
            shake = UnityEngine.Random.insideUnitSphere * (m_shakeStrength * k * k);
        }
        m_lastShake = shake;

        cam.SetPositionAndRotation(smoothed + sway + shake, levelRot);
    }

    /// <summary>
    /// 찍을 쪽을 정합니다. 모든 전투 샷을 캐릭터 등 뒤 오른쪽 어깨(+1)로 일관되게 통일하여
    /// 턴이 바뀌거나 반격이 나가도 화면 좌우 방향이 뒤집히지 않습니다.
    /// </summary>
    private float ChooseSide()
    {
        const float backPreferred = 1f;
        int blockedBack = CountOccluders(backPreferred);
        if (blockedBack == 0) return backPreferred;
        return CountOccluders(-backPreferred) < blockedBack ? -backPreferred : backPreferred;
    }

    /// <summary>해당 쪽에서 찍을 때 카메라와 두 사람 사이를 가리는 다른 캐릭터 수</summary>
    private int CountOccluders(float sideSign)
    {
        BattleManager bm = BattleManager.Instance;
        if (bm == null) return 0;

        ComputePose(sideSign, out Vector3 cam, out _);
        Vector3 chest = Vector3.up * 1.0f;
        Vector3 aRef = (m_currentShot == Shot.Defend || m_currentShot == Shot.DefendWide) ? m_defendAnchorPos : m_a.position;
        Vector3 bRef = (m_currentShot == Shot.Defend || m_currentShot == Shot.DefendWide) ? m_defendEnemyOrigin : m_b.position;

        int count = 0;
        foreach (var list in new[] { bm.PlayerUnits, bm.EnemyUnits })
        {
            foreach (UnitController unit in list)
            {
                if (unit == null || !unit.gameObject.activeInHierarchy) continue;
                Transform t = unit.transform;
                if (t == m_a || t == m_b) continue;
                if (m_currentShot == Shot.DefendWide && unit.isPlayer) continue;

                Vector3 o = t.position + chest;
                bool blocksActor = DistanceToSegment(o, cam, aRef + chest) < 0.75f;
                bool blocksOpponent = m_currentShot != Shot.SkillSelection && DistanceToSegment(o, cam, bRef + chest) < 0.75f;
                if (blocksActor || blocksOpponent) count++;
            }
        }
        return count;
    }

    private static float DistanceToSegment(Vector3 p, Vector3 s0, Vector3 s1)
    {
        Vector3 seg = s1 - s0;
        float t = Mathf.Clamp01(Vector3.Dot(p - s0, seg) / Mathf.Max(seg.sqrMagnitude, 0.0001f));
        return t > 0.95f ? float.PositiveInfinity : Vector3.Distance(p, s0 + seg * t);
    }

    private void ComputePose(out Vector3 position, out Quaternion rotation) => ComputePose(m_sideSign, out position, out rotation);

    /// <summary>현재 샷 설정과 두 캐릭터 위치로 카메라의 목표 위치/방향을 계산합니다.</summary>
    private void ComputePose(float sideSign, out Vector3 position, out Quaternion rotation)
    {
        if (m_currentShot == Shot.FreeAim)
        {
            float yaw = m_freeAimBaseYaw + m_freeAimYawOffset;
            float pitch = Mathf.Clamp(m_freeAimBasePitch + m_freeAimPitchOffset, -65f, 65f);
            Quaternion horizontal = Quaternion.Euler(0f, yaw, 0f);
            position = m_a.position + horizontal * new Vector3(freeAim.shoulderRight, freeAim.cameraHeight, -freeAim.backDistance);
            rotation = Quaternion.Euler(pitch, yaw, 0f);
            return;
        }

        if (m_currentShot == Shot.SkillSelection)
        {
            Vector3 forward = Vector3.ProjectOnPlane(m_a.forward, Vector3.up).normalized;
            Vector3 direction = Quaternion.AngleAxis(m_skillSelectionYawOffset + skillSelection.angle * sideSign, Vector3.up) * forward;
            position = m_a.position + direction * skillSelection.distance + Vector3.up * skillSelection.cameraHeight;
            rotation = SkillSelectionRotation(position);
            return;
        }

        // 적 공격 방어(Defend / DefendWide): 패턴 시작 시점의 고정 방향축을 유지해 갑자기 꺾이지 않게 하면서,
        // 적이 가까이 달려올수록 같은 축으로 부드럽게 조금씩 조여 줘 공격 모션이 시원하게 크게 읽힙니다.
        if (m_currentShot == Shot.Defend || m_currentShot == Shot.DefendWide)
        {
            Vector3 aFixed = m_defendAnchorPos;
            Vector3 lineFixed = m_defendEnemyOrigin - aFixed;
            lineFixed.y = 0f;
            float originSep = Mathf.Max(lineFixed.magnitude, 0.01f);
            Vector3 dirFixed = lineFixed / originSep;
            Vector3 sideFixed = Vector3.Cross(Vector3.up, dirFixed) * sideSign;

            float approachT = 0f;
            if (m_currentShot == Shot.Defend && m_b != null)
            {
                Vector3 curLine = m_b.position - aFixed;
                curLine.y = 0f;
                float curSep = curLine.magnitude;
                if (originSep > 1.7f)
                    approachT = Mathf.Clamp01((originSep - curSep) / Mathf.Max(0.5f, originSep - 1.6f));
            }

            float rad = m_shot.angle * Mathf.Deg2Rad;
            float extraSpan = m_currentShot == Shot.DefendWide ? Mathf.Max(0f, m_defendPartySpan - 4f) : 0f;
            float dist = m_currentShot == Shot.Defend
                ? Mathf.Lerp(m_shot.minDistance, Mathf.Max(1.85f, m_shot.minDistance - 0.33f), approachT)
                : m_shot.minDistance + extraSpan * 0.28f;
            float camHeight = m_currentShot == Shot.Defend
                ? Mathf.Lerp(m_shot.height, Mathf.Max(1.75f, m_shot.height - 0.10f), approachT)
                : m_shot.height + extraSpan * 0.08f;

            Vector3 backUpOffset = (sideFixed * Mathf.Cos(rad) - dirFixed * Mathf.Sin(rad)).normalized;
            position = aFixed + backUpOffset * dist;
            position.y = aFixed.y + camHeight;

            float bias = m_currentShot == Shot.Defend ? defendSideBias * sideSign : 0f;
            float lookDist = m_currentShot == Shot.Defend
                ? Mathf.Lerp(defendLookDistance, Mathf.Min(defendLookDistance, 2.00f), approachT)
                : 2.40f;
            Vector3 lookPoint = aFixed + dirFixed * lookDist + sideFixed * bias;
            lookPoint.y = aFixed.y + m_shot.lookHeight;
            rotation = Quaternion.LookRotation(lookPoint - position, Vector3.up);
            return;
        }

        if (m_currentShot == Shot.AllyTarget)
        {
            Vector3 allyPos = m_a.position;
            Vector3 toEnemy = m_b.position - allyPos;
            toEnemy.y = 0f;
            Vector3 frontDir = toEnemy.sqrMagnitude > 0.0001f ? toEnemy.normalized : m_a.forward;
            Vector3 sideDir = Vector3.Cross(Vector3.up, frontDir) * sideSign;
            float angle = m_shot.angle * Mathf.Deg2Rad;
            Vector3 camOffset = (frontDir * Mathf.Cos(angle) + sideDir * Mathf.Sin(angle)).normalized;
            position = allyPos + camOffset * m_shot.minDistance;
            position.y = allyPos.y + m_shot.height;
            Vector3 lookTarget = allyPos + Vector3.up * m_shot.lookHeight;
            rotation = Quaternion.LookRotation(lookTarget - position, Vector3.up);
            return;
        }

        Vector3 a = m_a.position, b = m_b.position;
        float ground = a.y;
        Vector3 line = b - a;
        line.y = 0f;
        float separation = Mathf.Max(line.magnitude, 0.01f);
        Vector3 dir = line / separation;

        Vector3 side = Vector3.Cross(Vector3.up, dir) * sideSign;
        Vector3 anchor = Vector3.Lerp(a, b, m_shot.anchor);

        float angleRad = m_shot.angle * Mathf.Deg2Rad;
        float aspect = Camera.main != null ? Camera.main.aspect : 16f / 9f;
        float halfH = Mathf.Atan(Mathf.Tan(m_shot.fov * 0.5f * Mathf.Deg2Rad) * aspect);
        float fitDistance = (separation * Mathf.Abs(Mathf.Cos(angleRad)) * 0.5f + fitMargin) / Mathf.Tan(halfH);
        float distance = Mathf.Max(m_shot.minDistance, fitDistance * m_shot.fitBoth);

        Vector3 offsetDir = (side * Mathf.Cos(angleRad) - dir * Mathf.Sin(angleRad)).normalized;
        position = anchor + offsetDir * distance;
        position.y = ground + m_shot.height;

        Vector3 look = Vector3.Lerp(a, b, m_shot.lookAt);
        look.y = ground + m_shot.lookHeight;
        if (shoulderFramingBias > 0f)
        {
            float biasWeight = m_currentShot == Shot.OverShoulder ? 1f
                : m_currentShot == Shot.TwoShot ? 0.94f
                : m_currentShot == Shot.Counter ? 0.67f
                : 0f;
            if (biasWeight > 0f) look += side * (shoulderFramingBias * biasWeight);
        }
        rotation = Quaternion.LookRotation(look - position, Vector3.up);
    }

    private Quaternion SkillSelectionRotation(Vector3 position)
    {
        Vector3 look = m_a.position + Vector3.up * skillSelection.lookHeight;
        Vector3 screenRight = Vector3.Cross(Vector3.up, look - position).normalized;
        return Quaternion.LookRotation(look + screenRight * skillSelection.framingOffset - position, Vector3.up);
    }

    private Vector3 SmoothSkillOrbit(Vector3 current, Vector3 goal, float deltaTime)
    {
        Vector3 pivot = m_a.position;
        Vector3 start = Vector3.ProjectOnPlane(current - pivot, Vector3.up);
        Vector3 target = Vector3.ProjectOnPlane(goal - pivot, Vector3.up);
        float blend = 1f - Mathf.Exp(-8f * deltaTime);
        Vector3 position = pivot + Vector3.Slerp(start, target, blend);
        position.y = Mathf.Lerp(current.y, goal.y, blend);
        if ((position - goal).sqrMagnitude < .0004f)
        {
            m_skillOrbit = false;
            m_velocity = Vector3.zero;
            return goal;
        }
        return position;
    }

    private void SetFov(float fov)
    {
        LensSettings lens = m_actionCam.Lens;
        lens.FieldOfView = fov;
        m_actionCam.Lens = lens;
    }
}
