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
}
