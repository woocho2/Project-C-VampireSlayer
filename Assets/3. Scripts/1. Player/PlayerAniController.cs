using UnityEngine;

/// <summary>
/// 현재 조작 중인 캐릭터의 Animator 접근을 한 곳에 모은 클래스입니다.
///
/// [필드 애니메이터 상태 이름 규칙] — 모든 캐릭터의 필드 컨트롤러가 이 규칙을 따라야 합니다.
///   Locomotion : 이동 블렌드 트리 (MoveSpeed)
///   Jump       : 공중 (IsGrounded == false 일 때 진입)
///   Attack     : 필드 공격. 태그를 "Action"으로 지정
///   DrawSword / PutSword : 검을 쓰는 캐릭터의 추가 액션. 같은 "Action" 태그를 사용합니다.
/// </summary>
public class PlayerAniController : MonoBehaviour
{
    public enum ActionType { DrawSword, Attack, PutSword }

    private const int BaseLayer = 0;

    // 문자열은 해시로 한 번만 바꿔 둡니다. (매 프레임 문자열을 해시로 바꾸는 비용 제거)
    private static readonly int MoveSpeedId = Animator.StringToHash("MoveSpeed");
    private static readonly int IsGroundedId = Animator.StringToHash("IsGrounded");
    private static readonly int ActionTagId = Animator.StringToHash("Action");
    private static readonly int LocomotionStateId = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int DrawStateId = Animator.StringToHash("Base Layer.DrawSword");
    private static readonly int AttackStateId = Animator.StringToHash("Base Layer.Attack");
    private static readonly int PutStateId = Animator.StringToHash("Base Layer.PutSword");

    [SerializeField, Tooltip("MoveSpeed 파라미터 보간 시간(초). 대기→걷기→달리기 블렌드가 부드러워집니다.")]
    private float moveSpeedDampTime = 0.1f;

    private Animator m_ani;
    private WeaponController m_weapon;

    private bool m_cacheReady;
    private bool m_hasMoveSpeed;
    private bool m_hasIsGrounded;
    private bool m_hasAttackAction;
    private bool m_hasWeaponActions;

    public Animator Animator => m_ani;
    public WeaponController Weapon => m_weapon;

    /// <summary>이 캐릭터의 애니메이터에 무기 액션 상태(Locomotion/DrawSword/Attack/PutSword)가 모두 있는지</summary>
    public bool HasWeaponActions => EnsureCache() && m_hasWeaponActions;
    public bool HasAttackAction => EnsureCache() && m_hasAttackAction;

    private void Awake()
    {
        // 이 시점에는 PartyManager가 아직 캐릭터 모델을 만들기 전이라 비어 있을 수 있습니다. (경고 없음)
        FindAnimator();
    }

    /// <summary>
    /// 캐릭터 교체 후 PartyManager가 호출합니다. 현재 활성화된 자식 모델의 Animator를 다시 연결합니다.
    /// </summary>
    public void BindAnimator()
    {
        FindAnimator();
        if (m_ani == null) Debug.LogWarning("[PlayerAniController] 활성화된 캐릭터 모델에서 Animator를 찾을 수 없습니다.", this);
    }

    private void FindAnimator()
    {
        m_ani = GetComponentInChildren<Animator>(); // 비활성 자식은 제외되므로 현재 캐릭터만 찾습니다.
        m_weapon = m_ani != null ? m_ani.GetComponent<WeaponController>() : null;
        m_cacheReady = false;
    }

    /// <summary>파라미터/상태 존재 여부를 한 번만 조사해 둡니다. Animator가 준비되지 않았으면 false.</summary>
    private bool EnsureCache()
    {
        if (m_cacheReady) return true;
        if (m_ani == null || m_ani.runtimeAnimatorController == null || !m_ani.isInitialized) return false;

        m_hasMoveSpeed = false;
        m_hasIsGrounded = false;
        foreach (AnimatorControllerParameter p in m_ani.parameters)
        {
            if (p.nameHash == MoveSpeedId && p.type == AnimatorControllerParameterType.Float) m_hasMoveSpeed = true;
            else if (p.nameHash == IsGroundedId && p.type == AnimatorControllerParameterType.Bool) m_hasIsGrounded = true;
        }

        m_hasAttackAction = m_ani.HasState(BaseLayer, AttackStateId);
        m_hasWeaponActions = m_hasAttackAction && m_ani.HasState(BaseLayer, LocomotionStateId)
                          && m_ani.HasState(BaseLayer, DrawStateId) && m_ani.HasState(BaseLayer, PutStateId);

        m_cacheReady = true;
        return true;
    }

    // ==========================================
    // [1] 이동
    // ==========================================
    /// <summary>매 프레임 호출. MoveSpeed는 보간하여 블렌드 트리가 튀지 않게 합니다.</summary>
    public void UpdateMovementAnimation(float speed, bool isGrounded)
    {
        if (!EnsureCache()) return;
        if (m_hasMoveSpeed) m_ani.SetFloat(MoveSpeedId, speed, moveSpeedDampTime, Time.deltaTime);
        if (m_hasIsGrounded) m_ani.SetBool(IsGroundedId, isGrounded);
    }

    /// <summary>캐릭터 교체 직후처럼 보간 없이 즉시 값을 맞춰야 할 때 사용합니다.</summary>
    public void SnapMovementAnimation(float speed, bool isGrounded)
    {
        if (!EnsureCache()) return;
        if (m_hasMoveSpeed) m_ani.SetFloat(MoveSpeedId, speed);
        if (m_hasIsGrounded) m_ani.SetBool(IsGroundedId, isGrounded);
    }

    // ==========================================
    // [2] 무기 액션
    // ==========================================
    /// <summary>
    /// 액션 상태로 직접 크로스페이드합니다.
    /// 트리거 방식과 달리 "소비되지 않고 남아 있다가 나중에 발동하는 트리거" 문제가 생기지 않습니다.
    /// 같은 상태(Attack → Attack)로도 처음부터 다시 재생됩니다.
    /// </summary>
    public bool PlayAction(ActionType action, float fadeTime)
    {
        if (!(action == ActionType.Attack ? HasAttackAction : HasWeaponActions)) return false;
        m_ani.CrossFadeInFixedTime(GetStateId(action), fadeTime, BaseLayer, 0f);
        return true;
    }

    /// <summary>액션을 중간에 끊고 이동 상태로 돌아갑니다. (칼 넣기를 이동으로 취소할 때)</summary>
    public void ReturnToLocomotion(float fadeTime)
    {
        if (!HasWeaponActions) return;
        m_ani.CrossFadeInFixedTime(LocomotionStateId, fadeTime, BaseLayer, 0f);
    }

    /// <summary>
    /// 현재 상태, 또는 전환 중이면 "넘어가는 상태"가 Action 태그인지 확인합니다.
    /// 액션 → Locomotion 전환이 시작되면 false가 되므로, 블렌드 아웃과 동시에 조작이 돌아옵니다.
    /// </summary>
    public bool IsInActionState()
    {
        if (!EnsureCache()) return false;
        if (m_ani.IsInTransition(BaseLayer))
            return m_ani.GetNextAnimatorStateInfo(BaseLayer).tagHash == ActionTagId;
        return m_ani.GetCurrentAnimatorStateInfo(BaseLayer).tagHash == ActionTagId;
    }

    public bool HasReachedAttackTime(float normalizedTime)
    {
        if (!HasAttackAction) return false;
        AnimatorStateInfo state = m_ani.IsInTransition(BaseLayer)
            ? m_ani.GetNextAnimatorStateInfo(BaseLayer)
            : m_ani.GetCurrentAnimatorStateInfo(BaseLayer);
        return state.fullPathHash == AttackStateId && state.normalizedTime >= normalizedTime;
    }

    private static int GetStateId(ActionType action)
    {
        switch (action)
        {
            case ActionType.DrawSword: return DrawStateId;
            case ActionType.Attack: return AttackStateId;
            default: return PutStateId;
        }
    }
}
