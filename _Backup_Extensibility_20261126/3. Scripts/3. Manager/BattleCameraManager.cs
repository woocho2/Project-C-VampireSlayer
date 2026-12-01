using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// 전투 카메라를 "규칙"으로 통일하는 매니저입니다.
///
///  - Overview     : 턴 사이 전체 화면 (씬의 BaseCam)
///  - OverShoulder : 아군 턴. 행동하는 캐릭터의 어깨 너머로 적을 봄
///  - Defend       : 적 턴 전체(안내 → 준비 → 달려들기 → 공격). 적 / 플레이어 / 카메라가 한 줄로 서는 구도로,
///                   대상 캐릭터 등 뒤에서 몬스터를 바라봐 플레이어가 패턴을 보면서 반응할 수 있게 함
///  - Threat       : 대상 캐릭터 어깨 너머 낮은 앵글로 몬스터를 크게 (지금은 쓰지 않음, 연출용으로 남겨 둠)
///  - TwoShot      : 아군 공격. 옆에서 두 캐릭터를 한 화면에, 움직이면 따라감
///  - Counter      : 반격. 조금 더 가까운 투샷
///
/// 액션 샷은 런타임에 만드는 카메라 하나(ActionCamera)가 대상 두 명의 위치로부터 매 프레임 계산해 움직입니다.
/// 항상 Overview 카메라와 같은 쪽에 서기 때문에(180도 규칙) 화면의 좌우가 뒤바뀌지 않습니다.
/// 타임라인 안의 카메라 컷은 기본적으로 끄고(에셋은 그대로) 이 규칙으로 통일합니다. 인트로 타임라인은 예외입니다.
/// </summary>
[DefaultExecutionOrder(-200)] // CinemachineBrain보다 먼저 카메라 위치를 갱신
public class BattleCameraManager : MonoBehaviour
{
    public static BattleCameraManager Instance { get; private set; }

    public enum Shot { OverShoulder, Threat, TwoShot, Counter, Defend }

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
    private float blendTime = 0.6f;
    [SerializeField, Tooltip("켜면 공격/패턴 타임라인 안의 카메라 컷을 그대로 씁니다. 끄면 규칙 카메라로 통일합니다. (인트로는 항상 타임라인 카메라)")]
    private bool useTimelineCameras = false;

    [Header("샷 설정")]
    [SerializeField] private ShotSettings overShoulder = new ShotSettings { angle = 62f, anchor = 0.2f, lookAt = 0.75f, height = 1.9f, lookHeight = 1.2f, minDistance = 2.6f, fitBoth = 0f, fov = 50f };
    [SerializeField] private ShotSettings threat = new ShotSettings { angle = 55f, anchor = 0.08f, lookAt = 0.95f, height = 1.45f, lookHeight = 1.45f, minDistance = 1.6f, fitBoth = 0f, fov = 34f };
    [SerializeField] private ShotSettings twoShot = new ShotSettings { angle = 12f, anchor = 0.5f, lookAt = 0.5f, height = 2.4f, lookHeight = 0.95f, minDistance = 3.8f, fitBoth = 1f, fov = 50f };
    [SerializeField] private ShotSettings counter = new ShotSettings { angle = 28f, anchor = 0.5f, lookAt = 0.55f, height = 1.6f, lookHeight = 1.1f, minDistance = 3.0f, fitBoth = 0.85f, fov = 45f };
    [SerializeField, Tooltip("적 턴: 대상 캐릭터 등 뒤에서 몬스터를 봄 (적 / 플레이어 / 카메라). 기준점이 플레이어(anchor 0)라 몬스터가 달려들어도 카메라는 플레이어 뒤에 머물고, " +
        "angle이 너무 크면(정확히 등 뒤) 다가온 몬스터가 플레이어 몸에 가려지므로 60 안팎을 권장합니다.")]
    private ShotSettings defend = new ShotSettings { angle = 60f, anchor = 0f, lookAt = 0.6f, height = 1.8f, lookHeight = 1.25f, minDistance = 2.8f, fitBoth = 0f, fov = 50f };

    [Header("움직임")]
    [SerializeField, Tooltip("캐릭터가 움직일 때 카메라가 따라가는 부드러움(초)")]
    private float followSmoothTime = 0.25f;
    [SerializeField, Tooltip("두 캐릭터를 화면에 넣을 때 좌우 여유(m)")]
    private float fitMargin = 1.2f;

    private CinemachineCamera m_actionCam;
    private Transform m_a, m_b;
    private ShotSettings m_shot;
    private bool m_active;
    private float m_sideSign = 1f; // 두 캐릭터를 잇는 선의 어느 쪽에서 찍을지 (샷 시작 때 한 번 정함)
    private Vector3 m_velocity;
    private float m_fov;

    private float m_shakeStrength;
    private float m_shakeDuration;
    private float m_shakeTimeLeft;

    public bool UseTimelineCameras => useTimelineCameras;

    // ==========================================
    // [1] 초기화
    // ==========================================
    private void Awake()
    {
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
    /// 액션 샷으로 전환합니다. a = 기준 캐릭터(어깨 너머로 볼 쪽), b = 상대.
    /// 이미 액션 샷이면 카메라가 부드럽게 이동하고, 전체 화면에서 넘어올 때는 시네머신 전환(blendTime)으로 넘어갑니다.
    /// </summary>
    public void ShowShot(Shot shot, Transform a, Transform b)
    {
        if (a == null || b == null) return;

        m_shot = GetSettings(shot);
        m_a = a;
        m_b = b;
        m_sideSign = ChooseSide();

        bool wasActive = m_active;
        m_active = true;
        LowerOtherCameras();

        if (!wasActive)
        {
            // 전체 화면에서 넘어올 때는 목표 위치에 바로 놓고, 화면 전환은 브레인이 부드럽게 처리
            ComputePose(out Vector3 pos, out Quaternion rot);
            m_actionCam.transform.SetPositionAndRotation(pos, rot);
            m_velocity = Vector3.zero;
            m_lastShake = Vector3.zero;
            m_fov = m_shot.fov;
            SetFov(m_fov);
        }
        m_actionCam.Priority = 20;
    }

    /// <summary>전체 화면(Overview)으로 돌아갑니다.</summary>
    public void ResetToMainView()
    {
        m_active = false;
        if (m_actionCam != null) m_actionCam.Priority = 0;
        LowerOtherCameras();
    }

    /// <summary>화면 흔들림. 액션 샷 중에만 적용됩니다. strength = 최대 흔들림(m)</summary>
    public void Shake(float strength, float duration = 0.25f)
    {
        if (strength <= m_shakeStrength * (m_shakeTimeLeft / Mathf.Max(m_shakeDuration, 0.0001f))) return; // 더 약한 흔들림은 무시
        m_shakeStrength = strength;
        m_shakeDuration = duration;
        m_shakeTimeLeft = duration;
    }

    /// <summary>아군 턴 시작: 행동하는 캐릭터의 어깨 너머로 적을 봅니다. (BattleManager가 호출)</summary>
    public void SetPlayerBackView(Transform activePlayer, Transform enemy) => ShowShot(Shot.OverShoulder, activePlayer, enemy);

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
            default: return twoShot;
        }
    }

    // ==========================================
    // [3] 매 프레임 카메라 위치 계산
    // ==========================================
    private void LateUpdate()
    {
        if (!m_active || m_a == null || m_b == null) return;

        ComputePose(out Vector3 pos, out Quaternion rot);

        float dt = Time.deltaTime;
        Transform cam = m_actionCam.transform;
        // 지난 프레임의 흔들림을 뺀 위치에서 부드럽게 따라감 (흔들림이 누적되지 않게)
        Vector3 smoothed = Vector3.SmoothDamp(cam.position - m_lastShake, pos, ref m_velocity, followSmoothTime, Mathf.Infinity, dt);
        Quaternion smoothedRot = Quaternion.Slerp(cam.rotation, rot, 1f - Mathf.Exp(-10f * dt));

        m_fov = Mathf.Lerp(m_fov, m_shot.fov, 1f - Mathf.Exp(-6f * dt));
        SetFov(m_fov);

        // 흔들림은 현실 시간 기준 (히트스톱 중에도 흔들림이 보이도록)
        Vector3 shake = Vector3.zero;
        if (m_shakeTimeLeft > 0f)
        {
            m_shakeTimeLeft -= Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(m_shakeTimeLeft / m_shakeDuration);
            shake = UnityEngine.Random.insideUnitSphere * (m_shakeStrength * k * k);
        }
        m_lastShake = shake;

        cam.SetPositionAndRotation(smoothed + shake, smoothedRot);
    }

    private Vector3 m_lastShake;

    /// <summary>
    /// 찍을 쪽을 정합니다. 기본은 전체 화면 카메라가 있는 쪽(180도 규칙)이고,
    /// 그쪽에서 다른 캐릭터가 두 사람을 가리면 반대쪽에서 찍습니다.
    /// </summary>
    private float ChooseSide()
    {
        Vector3 a = m_a.position, b = m_b.position;
        Vector3 dir = b - a;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
        Vector3 cross = Vector3.Cross(Vector3.up, dir);
        Vector3 anchor = Vector3.Lerp(a, b, m_shot.anchor);
        Vector3 reference = BaseCamera != null ? BaseCamera.transform.position : anchor - dir * 5f;
        float preferred = Vector3.Dot(reference - anchor, cross) >= 0f ? 1f : -1f;

        int blockedPreferred = CountOccluders(preferred);
        if (blockedPreferred == 0) return preferred;
        return CountOccluders(-preferred) < blockedPreferred ? -preferred : preferred;
    }

    /// <summary>해당 쪽에서 찍을 때 카메라와 두 사람 사이를 가리는 다른 캐릭터 수</summary>
    private int CountOccluders(float sideSign)
    {
        BattleManager bm = BattleManager.Instance;
        if (bm == null) return 0;

        ComputePose(sideSign, out Vector3 cam, out _);
        Vector3 chest = Vector3.up * 1.0f;
        int count = 0;
        foreach (var list in new[] { bm.PlayerUnits, bm.EnemyUnits })
        {
            foreach (UnitController unit in list)
            {
                if (unit == null || !unit.gameObject.activeInHierarchy) continue;
                Transform t = unit.transform;
                if (t == m_a || t == m_b) continue;
                Vector3 o = t.position + chest;
                if (DistanceToSegment(o, cam, m_a.position + chest) < 0.8f || DistanceToSegment(o, cam, m_b.position + chest) < 0.8f)
                    count++;
            }
        }
        return count;
    }

    private static float DistanceToSegment(Vector3 p, Vector3 s0, Vector3 s1)
    {
        Vector3 seg = s1 - s0;
        float t = Mathf.Clamp01(Vector3.Dot(p - s0, seg) / Mathf.Max(seg.sqrMagnitude, 0.0001f));
        return t > 0.95f ? float.PositiveInfinity : Vector3.Distance(p, s0 + seg * t); // 대상 바로 옆(뒤)은 가림으로 보지 않음
    }

    private void ComputePose(out Vector3 position, out Quaternion rotation) => ComputePose(m_sideSign, out position, out rotation);

    /// <summary>현재 샷 설정과 두 캐릭터 위치로 카메라의 목표 위치/방향을 계산합니다.</summary>
    private void ComputePose(float sideSign, out Vector3 position, out Quaternion rotation)
    {
        Vector3 a = m_a.position, b = m_b.position;
        float ground = a.y;
        Vector3 line = b - a;
        line.y = 0f;
        float separation = Mathf.Max(line.magnitude, 0.01f);
        Vector3 dir = line / separation;

        // 옆 방향: 샷 시작 때 정한 쪽 (기본은 전체 화면 카메라 쪽 = 180도 규칙)
        Vector3 side = Vector3.Cross(Vector3.up, dir) * sideSign;
        Vector3 anchor = Vector3.Lerp(a, b, m_shot.anchor);

        // 거리: 최소 거리와 "두 명 다 들어오는 거리" 중 큰 값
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
        rotation = Quaternion.LookRotation(look - position, Vector3.up);
    }

    private void SetFov(float fov)
    {
        LensSettings lens = m_actionCam.Lens;
        lens.FieldOfView = fov;
        m_actionCam.Lens = lens;
    }
}
