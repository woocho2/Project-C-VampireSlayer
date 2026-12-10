using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 필드 캐릭터의 모든 CharacterController.Move 호출을 담당합니다. (이동은 이 스크립트 한 곳에서만)
/// - 카메라 기준 이동, 걷기/달리기 가감속, 회전
/// - 점프 (입력 버퍼 + 코요테 타임)
/// - 경사면 밀착 (지면 법선에 맞춰 이동 벡터 투영)
/// - 액션 이동: PlayerCombatController가 BeginAction/EndAction으로 요청 (방향 보정, 전진 스텝)
/// 수치(속도·점프·중력·가감속)는 캐릭터별 PlayerDataSO에서 가져옵니다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(PlayerAniController))]
[RequireComponent(typeof(PlayerInputController))]
[RequireComponent(typeof(PlayerCombatController))]
public class PlayerMoveController : MonoBehaviour
{
    [Header("지면 판정")]
    [SerializeField, Tooltip("발이 잠깐 떨어져도 접지로 취급하는 시간(코요테 타임). 내리막·턱에서 점프 모션이 깜빡이는 것을 막습니다.")]
    private float groundedGraceTime = 0.12f;
    [SerializeField, Tooltip("접지 중 아래로 눌러 주는 속도")]
    private float groundStickSpeed = -2f;

    [Header("점프")]
    [SerializeField, Tooltip("착지 직전에 미리 누른 점프를 인정하는 시간(입력 버퍼)")]
    private float jumpBufferTime = 0.15f;
    [SerializeField, Tooltip("떨어질 때 중력 배수. 1보다 크면 올라갈 때보다 빨리 떨어져 '둥실 뜨는' 느낌이 줄어듭니다. 점프 높이는 그대로입니다. (1 = 올라갈 때와 같은 중력)")]
    private float fallGravityMultiplier = 1.8f;
    [SerializeField, Tooltip("최대 낙하 속도(m/s). 높은 곳에서 떨어질 때 속도가 끝없이 커지지 않게 합니다.")]
    private float maxFallSpeed = 30f;

    [Header("액션 중 이동")]
    [SerializeField, Tooltip("액션이 시작될 때 기존 이동 관성이 줄어드는 정도. 클수록 빨리 멈춥니다.")]
    private float actionBrakeSharpness = 12f;
    [SerializeField, Tooltip("액션 방향으로 몸을 돌리는 속도. 클수록 즉시 돌아섭니다.")]
    private float actionTurnSharpness = 30f;

    private PlayerDataSO m_pData;
    private CharacterController m_cc;
    private PlayerAniController m_ani;
    private PlayerInputController m_input;
    private Transform m_cam;

    // 이동 상태
    private float m_verticalSpeed;
    private float m_currentSpeed;
    private Vector3 m_moveDirection;

    // 접지 상태
    private bool m_isGrounded;      // 코요테 타임 적용 (게임 판정용)
    private bool m_isGroundedRaw;   // CharacterController 원본 값 (물리용)
    private float m_lastGroundedTime = float.NegativeInfinity;
    private bool m_hasJumped;
    private Vector3 m_groundNormal = Vector3.up;
    private int m_groundNormalFrame = -1;
    private float m_minGroundNormalY;

    // 액션 상태
    private bool m_actionActive;
    private Vector3 m_actionFacing;
    private float m_lungeDistance;
    private float m_lungeDuration;
    private float m_lungeDelay;
    private float m_actionElapsed;

    private bool m_battleRequested;

    /// <summary>코요테 타임이 적용된 접지 상태. 점프·공격 가능 여부 판단에 사용합니다.</summary>
    public bool IsGrounded => m_isGrounded;
    public bool IsActionLocked => m_actionActive;
    public float CurrentHorizontalSpeed => m_currentSpeed;
    public float JumpBufferTime => jumpBufferTime;

    private void Awake()
    {
        m_cc = GetComponent<CharacterController>();
        m_ani = GetComponent<PlayerAniController>();
        m_input = GetComponent<PlayerInputController>();
        m_moveDirection = transform.forward;
        m_minGroundNormalY = Mathf.Cos(m_cc.slopeLimit * Mathf.Deg2Rad);
        CacheCamera();
    }

    private void CacheCamera()
    {
        if (Camera.main != null) m_cam = Camera.main.transform;
    }

    /// <summary>PartyManager가 캐릭터를 바꿀 때 호출합니다.</summary>
    public void Setup(PlayerDataSO data)
    {
        m_pData = data;
        if (m_pData == null)
        {
            Debug.LogError("[PlayerMoveController] 올바른 PlayerDataSO가 전달되지 않았습니다.", this);
            return;
        }

        EndAction();

        // 바닥에 한 번 붙여서 첫 프레임부터 접지 상태를 정확히 알 수 있게 합니다.
        m_cc.Move(Vector3.down * 0.1f);
        m_isGrounded = m_cc.isGrounded;
        if (m_isGrounded) m_lastGroundedTime = Time.time;

        // 교체 직후 새 캐릭터 모션이 대기 → 달리기로 튀지 않도록 현재 속도를 바로 반영합니다.
        m_ani.SnapMovementAnimation(m_currentSpeed, m_isGrounded);
    }

    // ==========================================
    // [1] 메인 루프
    // ==========================================
    private void Update()
    {
        if (m_pData == null) return;
        float dt = Time.deltaTime;

        UpdateGroundState();
        TryJump();

        Vector3 horizontal = m_actionActive ? CalculateActionMovement(dt) : CalculateMovement(dt);

        // 경사면에서는 지면에 맞춰 이동 벡터를 기울여, 내리막에서 발이 떠서 "통통 튀는" 현상을 막습니다.
        if (m_isGrounded && m_verticalSpeed <= 0f) horizontal = AlignToGround(horizontal);

        ApplyGravity(dt);

        Vector3 before = transform.position;
        CollisionFlags flags = m_cc.Move((horizontal + Vector3.up * m_verticalSpeed) * dt);

        Vector3 velocity = m_cc.velocity;
        velocity.y = 0f;
        m_ani.UpdateMovementAnimation(velocity.magnitude, m_isGrounded);

        DiagnoseStuck(before, horizontal, flags, dt);
    }

    // ==========================================
    // [임시 진단] 이동 키를 누르고 있는데 제자리면 원인을 콘솔에 남깁니다. (원인을 찾으면 지움)
    // ==========================================
    private float m_stuckTime;
    private float m_nextStuckLog;

    private void DiagnoseStuck(Vector3 before, Vector3 horizontal, CollisionFlags flags, float dt)
    {
        Vector3 moved = transform.position - before;
        moved.y = 0f;
        bool pressing = m_input.HasMoveInput;
        bool stuck = pressing && moved.magnitude < 0.2f * dt; // 0.2m/s보다 느리면 막힌 것으로 봄
        m_stuckTime = stuck ? m_stuckTime + dt : 0f;

        if (m_stuckTime < 0.5f || Time.time < m_nextStuckLog) return;
        m_nextStuckLog = Time.time + 1f;

        Vector3 bottom = transform.position + m_cc.center - Vector3.up * (m_cc.height * 0.5f);
        // 캐릭터 자신(모델의 콜라이더 포함)은 빼고 가장 가까운 바닥
        bool groundHit = false;
        RaycastHit hit = default;
        foreach (RaycastHit h in Physics.RaycastAll(bottom + Vector3.up * 0.5f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (!groundHit || h.distance < hit.distance) { hit = h; groundHit = true; }
        }
        Debug.LogWarning(
            "[이동 진단] 키를 누르는데 제자리\n" +
            $"  입력 {m_input.MoveInput} / 접지 {m_isGrounded} (원본 {m_isGroundedRaw}) / 액션 중 {m_actionActive} / 현재 속도 {m_currentSpeed:F2}\n" +
            $"  요청 이동 {horizontal.magnitude:F2}m/s / 실제 이동 {moved.magnitude / dt:F2}m/s / 부딪힘 {flags}\n" +
            $"  위치 {transform.position} / 캡슐 바닥 y {bottom.y:F3} / 바로 아래 바닥 " +
            (groundHit ? $"{hit.collider.name} y {hit.point.y:F3} (캡슐이 {hit.point.y - bottom.y:F3}m 파묻힘)" : "없음"),
            this);
    }

    private void UpdateGroundState()
    {
        m_isGroundedRaw = m_cc.isGrounded; // 직전 Move()의 결과

        if (m_isGroundedRaw)
        {
            m_lastGroundedTime = Time.time;
            if (m_verticalSpeed <= 0f) m_hasJumped = false; // 실제로 착지함
        }

        // 점프로 뜬 경우에는 코요테 타임을 적용하지 않습니다. (공중 재점프 방지)
        m_isGrounded = m_isGroundedRaw || (!m_hasJumped && Time.time - m_lastGroundedTime <= groundedGraceTime);
    }

    private void TryJump()
    {
        if (m_actionActive || !m_isGrounded) return;
        if (!m_input.TryConsumeJump(jumpBufferTime)) return;

        m_verticalSpeed = Mathf.Sqrt(m_pData.jumpHeight * -2f * m_pData.gravity);
        m_hasJumped = true;
        m_isGrounded = false;
    }

    // ==========================================
    // [2] 일반 이동
    // ==========================================
    private Vector3 CalculateMovement(float dt)
    {
        // 공중에서는 입력을 받지 않고 도약 직전의 관성을 그대로 유지합니다.
        if (m_isGrounded)
        {
            Vector2 input = m_input.MoveInput;
            float targetSpeed = 0f;

            if (input.sqrMagnitude > 0.01f)
            {
                targetSpeed = m_input.IsRunning ? m_pData.runSpeed : m_pData.walkSpeed;
                targetSpeed *= Mathf.Clamp01(input.magnitude); // 게임패드 스틱을 살짝 기울이면 천천히
                m_moveDirection = GetCameraRelativeDirection(input);
            }

            float sharpness = targetSpeed > m_currentSpeed ? m_pData.acceleration : m_pData.deceleration;
            m_currentSpeed = Mathf.Lerp(m_currentSpeed, targetSpeed, Damp(sharpness, dt));

            if (m_currentSpeed > 0.01f) RotateTowards(m_moveDirection, m_pData.rotationSpeed, dt);
        }

        return m_moveDirection * m_currentSpeed;
    }

    /// <summary>현재 이동 입력을 카메라 기준 월드 방향으로 바꿉니다. 입력이 없으면 Vector3.zero.</summary>
    public Vector3 GetDesiredMoveDirection()
    {
        Vector2 input = m_input != null ? m_input.MoveInput : Vector2.zero;
        return input.sqrMagnitude > 0.01f ? GetCameraRelativeDirection(input) : Vector3.zero;
    }

    private Vector3 GetCameraRelativeDirection(Vector2 input)
    {
        if (m_cam == null) CacheCamera();
        if (m_cam == null) return new Vector3(input.x, 0f, input.y).normalized;

        Vector3 forward = m_cam.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = m_cam.up; // 카메라가 수직으로 내려다볼 때
        forward.y = 0f;
        forward.Normalize();

        Vector3 right = m_cam.right;
        right.y = 0f;
        right.Normalize();

        return (right * input.x + forward * input.y).normalized;
    }

    // ==========================================
    // [3] 액션 이동 (PlayerCombatController가 요청)
    // ==========================================
    /// <summary>
    /// 액션 시작: 일반 이동을 잠그고 facing 방향으로 몸을 돌리며, delay초 후 duration초 동안 distance만큼 전진합니다.
    /// 기존 이동 관성도 facing 방향으로 돌려, 달리던 기세가 공격으로 자연스럽게 이어집니다.
    /// </summary>
    public void BeginAction(Vector3 facing, float lungeDistance = 0f, float lungeDuration = 0f, float lungeDelay = 0f)
    {
        facing.y = 0f;
        m_actionFacing = facing.sqrMagnitude > 0.0001f ? facing.normalized : transform.forward;
        m_moveDirection = m_actionFacing;

        m_lungeDistance = Mathf.Max(0f, lungeDistance);
        m_lungeDuration = Mathf.Max(0.0001f, lungeDuration);
        m_lungeDelay = Mathf.Max(0f, lungeDelay);
        m_actionElapsed = 0f;
        m_actionActive = true;
    }

    public void EndAction()
    {
        m_actionActive = false;
        m_lungeDistance = 0f;
    }

    private Vector3 CalculateActionMovement(float dt)
    {
        m_actionElapsed += dt;

        m_currentSpeed = Mathf.Lerp(m_currentSpeed, 0f, Damp(actionBrakeSharpness, dt));
        RotateTowards(m_actionFacing, actionTurnSharpness, dt);

        // 전진 스텝: 처음에 빠르고 끝에서 멈추는 ease-out 곡선 (이동거리 = distance)
        float lungeSpeed = 0f;
        float t = (m_actionElapsed - m_lungeDelay) / m_lungeDuration;
        if (m_lungeDistance > 0f && t >= 0f && t < 1f)
            lungeSpeed = 2f * m_lungeDistance / m_lungeDuration * (1f - t);

        return m_moveDirection * m_currentSpeed + m_actionFacing * lungeSpeed;
    }

    // ==========================================
    // [4] 공용 계산
    // ==========================================
    private void RotateTowards(Vector3 direction, float sharpness, float dt)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        Quaternion target = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(transform.rotation, target, Damp(sharpness, dt));
    }

    private void ApplyGravity(float dt)
    {
        // 실제로 바닥에 닿아 있을 때만 눌러 줍니다. (코요테 타임 중에도 적용하면 절벽 끝에서 잠깐 떠 있게 됨)
        if (m_isGroundedRaw && m_verticalSpeed < 0f) m_verticalSpeed = groundStickSpeed;

        // 정점을 지나 떨어지기 시작하면 중력을 키웁니다. (올라갈 때는 기본 중력이라 점프 높이 공식이 그대로 맞음)
        float gravity = m_pData.gravity;
        if (m_verticalSpeed < 0f && !m_isGroundedRaw) gravity *= fallGravityMultiplier;

        m_verticalSpeed = Mathf.Max(m_verticalSpeed + gravity * dt, -maxFallSpeed);
    }

    private Vector3 AlignToGround(Vector3 horizontal)
    {
        // 최근 2프레임 안에 받은 지면 법선만 사용합니다.
        if (m_groundNormalFrame < Time.frameCount - 2) return horizontal;

        float magnitude = horizontal.magnitude;
        if (magnitude < 0.0001f) return horizontal;

        Vector3 projected = Vector3.ProjectOnPlane(horizontal, m_groundNormal);
        return projected.sqrMagnitude > 0.000001f ? projected.normalized * magnitude : horizontal;
    }

    /// <summary>
    /// 프레임레이트와 무관한 보간 계수. Lerp(a, b, Damp(k, dt))는 30fps든 144fps든 같은 속도로 수렴합니다.
    /// (Lerp(a, b, k * dt)로 쓰면 프레임레이트에 따라 체감 속도가 달라짐)
    /// </summary>
    private static float Damp(float sharpness, float dt) => 1f - Mathf.Exp(-sharpness * dt);

    // ==========================================
    // [5] 충돌
    // ==========================================
    private readonly Collider[] m_enemyOverlapHits = new Collider[8];

    private void FixedUpdate()
    {
        // OnControllerColliderHit은 플레이어가 Move()로 밀고 들어갈 때만 호출되므로,
        // 가만히 서 있는 상태에서 몬스터가 와서 부딪히는 경우도 캡슐 겹침으로 함께 감지합니다.
        if (m_battleRequested || m_cc == null || GameManager.Instance == null) return;

        Vector3 scale = transform.lossyScale;
        float rScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float hScale = Mathf.Abs(scale.y);
        float radius = m_cc.radius * rScale + 0.08f;
        float halfSpan = Mathf.Max(0f, m_cc.height * hScale * 0.5f - m_cc.radius * rScale);
        Vector3 center = transform.TransformPoint(m_cc.center);
        Vector3 up = Vector3.up * halfSpan;

        int count = Physics.OverlapCapsuleNonAlloc(center + up, center - up, radius,
            m_enemyOverlapHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider col = m_enemyOverlapHits[i];
            if (col != null && TryTriggerEnemyBattle(col)) break;
        }
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // 걸을 수 있는 경사의 바닥이면 법선을 기록합니다. (경사면 밀착용)
        if (hit.normal.y >= m_minGroundNormalY)
        {
            m_groundNormal = hit.normal;
            m_groundNormalFrame = Time.frameCount;
        }

        // Enemy와 부딪히면 전투 시작 (한 번만 요청)
        TryTriggerEnemyBattle(hit.collider);
    }

    private bool TryTriggerEnemyBattle(Collider col)
    {
        if (m_battleRequested || col == null || !col.CompareTag("Enemy")) return false;
        if (GameManager.Instance == null) return false;

        if (!col.TryGetComponent(out EnemyController enemy))
            enemy = col.GetComponentInParent<EnemyController>();

        // 몸으로 부딪힌 경우는 일반 전투 (선제공격 아님). 이 자리로 돌아오고, 이기면 이 몬스터는 사라집니다.
        if (enemy != null && enemy.isActiveAndEnabled && enemy.m_eData != null)
            m_battleRequested = GameManager.Instance.StartBattleTransition(enemy, transform, false);

        return m_battleRequested;
    }
}
