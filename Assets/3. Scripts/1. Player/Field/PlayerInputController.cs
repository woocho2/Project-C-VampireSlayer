using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 필드 조작 입력을 읽어, 다른 컨트롤러가 읽기 쉬운 형태로 보관합니다.
/// - 이동/달리기 : 현재 값을 그대로 보관
/// - 점프/공격   : "언제 눌렸는지"를 기록하는 입력 버퍼.
///                 액션이 끝나기 직전이나 착지 직전에 미리 눌러도 입력이 씹히지 않습니다.
///
/// 입력 에셋(InputSystem_Actions)의 Player 맵을 "이 스크립트 전용 복사본"으로 만들어 매 프레임 직접 읽습니다.
/// 예전에는 PlayerInput 컴포넌트(Send Messages)를 거쳤는데, PlayerInput은 시작할 때 "어떤 기기의 입력만 받을지"를
/// 자동으로 정하고(컨트롤 스킴 자동 전환) 그 제한을 프로젝트 전체가 함께 쓰는 입력 에셋에 걸어 버려서,
/// 가끔 키를 눌러도 입력이 통째로 걸러지는 일이 있었습니다. 그래서 PlayerInput은 꺼 두고(컴포넌트는 남김) 직접 읽습니다.
/// 전투 씬은 원래부터 키보드를 직접 읽어서 이 문제가 없었습니다.
/// </summary>
[DefaultExecutionOrder(-50)] // 이동·전투 컨트롤러보다 먼저 이번 프레임의 입력을 읽음
public class PlayerInputController : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public bool IsRunning { get; private set; }
    public bool HasMoveInput => MoveInput.sqrMagnitude > 0.01f;
    public bool InteractPressedThisFrame => m_interact?.WasPressedThisFrame() == true;

    private float m_jumpPressedTime = float.NegativeInfinity;
    private float m_attackPressedTime = float.NegativeInfinity;
    private float m_castPressedTime = float.NegativeInfinity;

    private InputActionAsset m_actions; // 이 스크립트 전용 복사본 (다른 곳의 기기 제한·켜고 끄기에 영향받지 않음)
    private InputAction m_move, m_run, m_jump, m_attack, m_cast, m_interact;

    private void Awake()
    {
        // PlayerInput은 끄고, 그 입력 에셋(없으면 프로젝트 전체 입력)을 복사해서 씀
        InputActionAsset source = null;
        if (TryGetComponent(out PlayerInput playerInput))
        {
            source = playerInput.actions;
            playerInput.enabled = false;
        }
        if (source == null) source = InputSystem.actions;
        if (source == null)
        {
            Debug.LogError("[PlayerInputController] 입력 에셋을 찾을 수 없습니다. (PlayerInput의 Actions 또는 Project-wide Actions)", this);
            return;
        }

        m_actions = Instantiate(source);
        InputActionMap map = m_actions.FindActionMap("Player");
        if (map == null)
        {
            Debug.LogError("[PlayerInputController] 입력 에셋에 Player 맵이 없습니다.", this);
            return;
        }
        m_move = map.FindAction("Move");
        m_run = map.FindAction("Run");
        m_jump = map.FindAction("Jump");
        m_attack = map.FindAction("Attack");
        m_cast = map.FindAction("Cast");
        m_interact = map.FindAction("Interact");
    }

    private void OnEnable() => m_actions?.FindActionMap("Player")?.Enable();

    private void OnDisable()
    {
        m_actions?.FindActionMap("Player")?.Disable();
        MoveInput = Vector2.zero;
        IsRunning = false;
    }

    private void OnDestroy()
    {
        if (m_actions != null) Destroy(m_actions);
    }

    // ==========================================
    // [1] 매 프레임 입력 읽기
    // ==========================================
    private void Update()
    {
        if (FieldUIManager.Instance?.IsFieldInputBlocked == true)
        {
            MoveInput = Vector2.zero;
            IsRunning = false;
            ClearBufferedInput();
            return;
        }

        if (m_move == null) return;

        MoveInput = m_move.ReadValue<Vector2>();
        IsRunning = m_run != null && m_run.IsPressed();
        if (m_jump != null && m_jump.WasPressedThisFrame()) m_jumpPressedTime = Time.time;
        if (m_attack != null && m_attack.WasPressedThisFrame()) m_attackPressedTime = Time.time;
        if (m_cast != null && m_cast.WasPressedThisFrame()) m_castPressedTime = Time.time;

        DiagnoseInput();
    }

    // ==========================================
    // [임시 진단] 원인을 확인하면 지움
    // ==========================================
    private bool m_loggedFirstMove;
    private bool m_loggedKeyboardMismatch;
    private float m_keyboardOnlyTime;

    private void DiagnoseInput()
    {
        if (!m_loggedFirstMove && HasMoveInput)
        {
            m_loggedFirstMove = true;
            Debug.Log($"[이동 진단] 첫 이동 입력 받음: {MoveInput} (플레이 {Time.time:F2}초)");
        }

        // 키보드에서 WASD가 눌려 있는데 이동 입력이 0이면, 입력 에셋·맵 쪽 문제
        Keyboard kb = Keyboard.current;
        bool wasd = kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed);
        m_keyboardOnlyTime = wasd && !HasMoveInput ? m_keyboardOnlyTime + Time.unscaledDeltaTime : 0f;
        if (!m_loggedKeyboardMismatch && m_keyboardOnlyTime > 0.5f)
        {
            m_loggedKeyboardMismatch = true;
            Debug.LogWarning($"[이동 진단] 키보드는 WASD가 눌려 있는데 Move 입력이 0입니다. Player 맵 켜짐: {m_move.actionMap.enabled}, Move 켜짐: {m_move.enabled}", this);
        }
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

    /// <summary>기본 공격 또는 마법 입력을 한 번의 시전으로 처리합니다.</summary>
    public bool TryConsumeCast(float window)
    {
        bool hasCastInput = Time.time - m_castPressedTime <= window;
        m_castPressedTime = float.NegativeInfinity;
        return TryConsumeAttack(window) || hasCastInput;
    }

    /// <summary>
    /// 캐릭터 교체 등으로 쌓여 있던 점프/공격 입력만 비웁니다.
    /// 이동/달리기 값은 매 프레임 키 상태에서 다시 읽으므로 비울 필요가 없습니다.
    /// </summary>
    public void ClearBufferedInput()
    {
        m_jumpPressedTime = float.NegativeInfinity;
        m_attackPressedTime = float.NegativeInfinity;
        m_castPressedTime = float.NegativeInfinity;
    }
}
