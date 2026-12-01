using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// PlayerInput(Send Messages)이 보내는 입력을 받아, 다른 컨트롤러가 읽기 쉬운 형태로 보관합니다.
/// - 이동/달리기 : 현재 값을 그대로 보관
/// - 점프/공격   : "언제 눌렸는지"를 기록하는 입력 버퍼.
///                 액션이 끝나기 직전이나 착지 직전에 미리 눌러도 입력이 씹히지 않습니다.
/// 주의: OnMove/OnRun/OnJump/OnAttack 이름은 Input Actions의 액션 이름과 연결되어 있으므로 바꾸면 안 됩니다.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
public class PlayerInputController : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public bool IsRunning { get; private set; }
    public bool HasMoveInput => MoveInput.sqrMagnitude > 0.01f;

    private float m_jumpPressedTime = float.NegativeInfinity;
    private float m_attackPressedTime = float.NegativeInfinity;

    private void Start()
    {
        // PlayerInput의 Default Action Map이 비어 있으면 PlayerInput은 맵을 직접 켜지 않고,
        // "프로젝트 전역 입력이 이미 켜져 있기"만 기대합니다. 시작 타이밍에 따라 입력이 안 들어올 수 있어
        // Player 맵을 명시적으로 켭니다. (씬을 오가도 다시 켜짐)
        var playerInput = GetComponent<PlayerInput>();
        if (playerInput != null && playerInput.actions != null && playerInput.currentActionMap == null &&
            playerInput.actions.FindActionMap("Player") != null)
        {
            playerInput.SwitchCurrentActionMap("Player");
        }
    }

    // ==========================================
    // [1] PlayerInput 콜백 (Send Messages)
    // ==========================================
    public void OnMove(InputValue value)
    {
        MoveInput = value.Get<Vector2>();
        // [임시 진단] 이동 키 입력이 이 스크립트까지 들어오는지 확인 (원인을 찾으면 지움)
        if (!m_loggedFirstMove && MoveInput.sqrMagnitude > 0.01f)
        {
            m_loggedFirstMove = true;
            Debug.Log($"[이동 진단] 첫 이동 입력 받음: {MoveInput} (플레이 {Time.time:F2}초)");
        }
    }

    private bool m_loggedFirstMove; // [임시 진단]

    public void OnRun(InputValue value) => IsRunning = value.isPressed;

    public void OnJump(InputValue value)
    {
        if (value.isPressed) m_jumpPressedTime = Time.time;
    }

    public void OnAttack(InputValue value)
    {
        if (value.isPressed) m_attackPressedTime = Time.time;
    }

    // ==========================================
    // [2] 입력 버퍼
    // ==========================================
    /// <summary>최근 window초 안에 점프가 눌렸는지 확인만 합니다. (소비하지 않음)</summary>
    public bool IsJumpBuffered(float window) => Time.time - m_jumpPressedTime <= window;

    /// <summary>최근 window초 안에 공격이 눌렸는지 확인만 합니다. (소비하지 않음)</summary>
    public bool IsAttackBuffered(float window) => Time.time - m_attackPressedTime <= window;

    /// <summary>버퍼에 점프 입력이 있으면 소비하고 true를 반환합니다.</summary>
    public bool TryConsumeJump(float window)
    {
        if (!IsJumpBuffered(window)) return false;
        m_jumpPressedTime = float.NegativeInfinity;
        return true;
    }

    /// <summary>버퍼에 공격 입력이 있으면 소비하고 true를 반환합니다.</summary>
    public bool TryConsumeAttack(float window)
    {
        if (!IsAttackBuffered(window)) return false;
        m_attackPressedTime = float.NegativeInfinity;
        return true;
    }

    /// <summary>
    /// 캐릭터 교체 등으로 쌓여 있던 점프/공격 입력만 비웁니다.
    /// 이동/달리기 값은 비우지 않습니다. Send Messages는 값이 바뀔 때만 호출되므로,
    /// 키를 누른 채 교체했을 때 값을 지우면 키를 다시 누를 때까지 캐릭터가 멈춰 버립니다.
    /// </summary>
    public void ClearBufferedInput()
    {
        m_jumpPressedTime = float.NegativeInfinity;
        m_attackPressedTime = float.NegativeInfinity;
    }
}
