using UnityEngine;

/// <summary>
/// 캐릭터 모델(Animator가 있는 오브젝트)에 붙어 칼의 표시 상태(손 / 칼집)를 관리합니다.
/// IsDrawn이 "칼이 실제로 손에 있는가"의 유일한 기준이며, PlayerCombatController가 이 값을 읽습니다.
/// </summary>
public class WeaponController : MonoBehaviour
{
    [Header("소품(Prop) 연결")]
    // 주의: Skinned Mesh가 아니라, 뼈대에 붙여 둔 일반 메시 오브젝트를 연결해야 합니다.
    [SerializeField] private GameObject handSword;     // 손 뼈대에 붙어 있는 칼
    [SerializeField] private GameObject scabbardSword; // 칼집(허리)에 붙어 있는 칼

    private MeshFilter m_handSwordMesh;
    private bool m_bladeBoundsCached;
    private Vector3 m_localBladeStart;
    private Vector3 m_localBladeEnd;

    public bool IsDrawn { get; private set; }

    private void OnEnable()
    {
        // 활성화될 때(씬 시작, 캐릭터 교체)는 항상 칼집에 넣은 상태로 시작합니다.
        // Animator도 다시 활성화될 때 기본 상태(Locomotion)로 돌아가므로 둘의 상태가 항상 일치합니다.
        SetDrawn(false);
    }

    // ==========================================
    // 애니메이션 이벤트 (이름 변경 금지)
    // David@DrawSword.anim(0.57초), David@PutSword.anim(1.27초)에서 호출됩니다.
    // ==========================================
    public void DrawSword() => SetDrawn(true);

    public void PutSword() => SetDrawn(false);

    /// <summary>
    /// 칼의 표시 상태를 직접 지정합니다.
    /// 애니메이션이 이벤트 전에 끊겼을 때 PlayerCombatController가 상태를 맞추는 용도로도 씁니다.
    /// </summary>
    public void SetDrawn(bool drawn)
    {
        IsDrawn = drawn;
        if (handSword != null) handSword.SetActive(drawn);
        if (scabbardSword != null) scabbardSword.SetActive(!drawn);
    }

    /// <summary>손에 든 검 메시의 실제 월드 양 끝점(손잡이~칼끝)을 반환합니다.</summary>
    public bool TryGetBladeSegmentWorld(out Vector3 startWorld, out Vector3 endWorld)
    {
        startWorld = Vector3.zero;
        endWorld = Vector3.zero;
        if (!IsDrawn || handSword == null || !handSword.activeInHierarchy) return false;

        if (!m_bladeBoundsCached)
        {
            m_bladeBoundsCached = true;
            m_handSwordMesh = handSword.GetComponentInChildren<MeshFilter>(true);
            if (m_handSwordMesh != null && m_handSwordMesh.sharedMesh != null)
            {
                Bounds b = m_handSwordMesh.sharedMesh.bounds;
                Vector3 size = b.size;
                Vector3 axis = Vector3.forward;
                float halfLen = size.z * 0.5f;
                if (size.x >= size.y && size.x >= size.z)
                {
                    axis = Vector3.right;
                    halfLen = size.x * 0.5f;
                }
                else if (size.y >= size.x && size.y >= size.z)
                {
                    axis = Vector3.up;
                    halfLen = size.y * 0.5f;
                }

                // 메시 경계의 약 92% 구간을 사용해 칼날 실제 길이에 맞춥니다.
                float trimmedHalf = halfLen * 0.92f;
                m_localBladeStart = b.center - axis * trimmedHalf;
                m_localBladeEnd = b.center + axis * trimmedHalf;
            }
        }

        if (m_handSwordMesh == null || m_handSwordMesh.sharedMesh == null) return false;
        Transform t = m_handSwordMesh.transform;
        startWorld = t.TransformPoint(m_localBladeStart);
        endWorld = t.TransformPoint(m_localBladeEnd);
        return (endWorld - startWorld).sqrMagnitude > 0.0001f;
    }
}
