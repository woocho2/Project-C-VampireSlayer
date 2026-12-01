using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.InputSystem;

[RequireComponent(typeof(UnitController))]
public class PlayerBattleController : MonoBehaviour
{
    private UnitController m_unitPlayer;
    private UnitController m_unitEnemy;
    private System.Action turnFinishedCallback;
    private PlayerAniController m_aniController;
    private Animator m_ani;
    private bool isMyTurn = false;

    // ==========================================
    // [추가] 방어(QTE) 판정 설정 및 상태 변수
    // ==========================================
    // 판정 방식: 버튼을 누른 뒤 window초 안에 적의 타격이 들어오면 성공.
    //  - 성공하면 바로 다시 누를 수 있어 연타 공격도 하나하나 막을 수 있습니다.
    //  - 헛누르면(창 안에 타격이 없으면) lockout초 동안 다시 못 누릅니다. → 연타로 때우기 방지
    [Header("방어 판정 설정 (현실 시간/초)")]
    [Tooltip("패링: 타격 직전 이 시간 안에 눌러야 성공")]
    public float parryWindow = 0.3f;
    [Tooltip("회피: 타격 직전 이 시간 안에 눌러야 성공 (패링보다 넉넉함)")]
    public float dodgeWindow = 0.45f;
    [Tooltip("헛누른 뒤 다시 누를 수 없는 시간")]
    public float whiffLockout = 0.4f;

    [Header("AP (행동력)")]
    [Tooltip("스킬 사용에 필요한 AP")]
    public int skillAPCost = 2;
    [Tooltip("일반 공격 후 얻는 AP")]
    public int apGainOnAttack = 1;
    [Tooltip("패링 성공 시 얻는 AP")]
    public int apGainOnParry = 1;

    private bool CanUseSkill => m_unitPlayer != null && m_unitPlayer.currentAP >= skillAPCost;

    private float m_parryPressTime = float.NegativeInfinity;
    private float m_dodgePressTime = float.NegativeInfinity;
    private float m_inputLockedUntil = float.NegativeInfinity;
    private bool isDefendingMode = false;

    private void Awake()
    {
        m_unitPlayer = GetComponent<UnitController>();
        m_aniController = GetComponent<PlayerAniController>();
    }

    // ==========================================
    // [1] 공격 턴 로직
    // ==========================================
    public void StartTurn(UnitController enemy, System.Action onTurnFinished)
    {
        m_unitEnemy = enemy;
        turnFinishedCallback = onTurnFinished;
        isMyTurn = true;

        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.btn_attack.onClick.RemoveAllListeners();
            BattleUIManager.Instance.btn_attack.onClick.AddListener(OnAttackCommand);
            BattleUIManager.Instance.btn_attack.interactable = true;

            BattleUIManager.Instance.btn_skill.onClick.RemoveAllListeners();
            BattleUIManager.Instance.btn_skill.onClick.AddListener(OnSkillCommand);
            BattleUIManager.Instance.btn_skill.interactable = CanUseSkill; // AP가 부족하면 스킬 버튼 비활성화

            BattleUIManager.Instance.ShowPlayerActionUI(true, true);
        }
    }

    public void OnAttackCommand()
    {
        // 행동 패널이 닫히는 0.2초 동안 버튼을 한 번 더 눌러도 턴이 두 번 실행되지 않도록 막습니다.
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }
        DisableButtonsAndHideUI();
        // 공격 동안은 옆에서 공격자와 대상을 함께 잡는 투샷 (돌진하면 카메라가 따라감)
        if (BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.TwoShot, m_unitPlayer.transform, m_unitEnemy.transform);
        StartCoroutine(AttackRoutine());
    }

    public void OnSkillCommand()
    {
        if (!isMyTurn) return;
        if (m_unitEnemy == null || turnFinishedCallback == null) { EndTurn(); return; }

        // AP가 부족하면 턴을 소모하지 않고 알려만 줍니다. (E 키로 눌렀을 때)
        if (!m_unitPlayer.ConsumeAP(skillAPCost))
        {
            if (BattleUIManager.Instance != null)
            {
                BattleUIManager.Instance.ShowActionNotification($"AP가 부족합니다 (필요 {skillAPCost})");
                StartCoroutine(HideNotificationWhileMyTurn(1.2f));
            }
            return;
        }

        DisableButtonsAndHideUI();
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.Shake(0.1f, 0.3f);
        int skillDamage = Mathf.RoundToInt(m_unitPlayer.power * 2.0f);
        m_unitEnemy.TakeDamage(skillDamage);
        EndTurn();
    }

    private IEnumerator AttackRoutine()
    {
        BattleUIManager.Instance.ShowActionNotification("공격합니다!");
        yield return new WaitForSeconds(2.0f);
        BattleUIManager.Instance.HideActionNotification();

        PlayableDirector attackTimeline = BattleManager.Instance.playerAttackDirector;
        if (attackTimeline != null && attackTimeline.playableAsset != null)
        {
            attackTimeline.Play();
            yield return null;
            yield return new WaitUntil(() => attackTimeline.state != PlayState.Playing);
        }
        else
        {
            Debug.LogError("플레이어 공격 타임라인이 연결되지 않았습니다.");
            EndTurn();
            yield break;
        }

        m_unitPlayer.GainAP(apGainOnAttack); // 일반 공격으로 AP를 모아 스킬을 쓰는 구조

        BattleCameraManager.Instance?.ResetToMainView();
        yield return new WaitForSeconds(0.5f);
        EndTurn();
    }

    // 안내 문구를 잠시 뒤 숨깁니다. 그 사이 행동을 골랐다면(다른 문구가 떠 있으므로) 건드리지 않습니다.
    private IEnumerator HideNotificationWhileMyTurn(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (isMyTurn && BattleUIManager.Instance != null) BattleUIManager.Instance.HideActionNotification();
    }

    private void DisableButtonsAndHideUI()
    {
        isMyTurn = false;
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.btn_attack.interactable = false;
            BattleUIManager.Instance.btn_skill.interactable = false;
            BattleUIManager.Instance.ShowPlayerActionUI(false);
        }
    }

    private void EndTurn()
    {
        isMyTurn = false;
        // 콜백은 한 번만 호출되도록 비운 뒤 실행합니다.
        System.Action callback = turnFinishedCallback;
        turnFinishedCallback = null;
        callback?.Invoke();
    }

    // ==========================================
    // [2] 방어 턴(QTE) 및 키보드 입력 로직
    // ==========================================
    private void Update()
    {
        if (Keyboard.current == null) return;

        // 1. 내 공격 턴일 때의 입력 감지
        if (isMyTurn)
        {
            if (Keyboard.current.fKey.wasPressedThisFrame) OnAttackCommand();
            else if (Keyboard.current.eKey.wasPressedThisFrame) OnSkillCommand();
        }
        // 2. 적의 공격을 방어하는 턴일 때의 입력 감지
        else if (isDefendingMode)
        {
            if (Keyboard.current.eKey.wasPressedThisFrame) OnParryCommand();
            else if (Keyboard.current.qKey.wasPressedThisFrame) OnDodgeCommand();
        }
    }

    /// <summary>패링 시도 (E 키 / 패링 버튼)</summary>
    public void OnParryCommand()
    {
        float now = Time.unscaledTime; // 배속(슬로우 모션)에 영향받지 않는 현실 시간 기준
        if (!isDefendingMode || now < m_inputLockedUntil) return;

        m_parryPressTime = now;
        m_dodgePressTime = float.NegativeInfinity;
        m_inputLockedUntil = now + parryWindow + whiffLockout; // 타격으로 소비되면 바로 풀림
    }

    /// <summary>회피 시도 (Q 키 / 회피 버튼)</summary>
    public void OnDodgeCommand()
    {
        float now = Time.unscaledTime;
        if (!isDefendingMode || now < m_inputLockedUntil) return;

        m_dodgePressTime = now;
        m_parryPressTime = float.NegativeInfinity;
        m_inputLockedUntil = now + dodgeWindow + whiffLockout;
    }

    /// <summary>
    /// 적이 공격을 시작할 때 호출하여 플레이어의 방어 입력을 활성화합니다.
    /// </summary>
    public void EnableDefenseMode()
    {
        isDefendingMode = true;
        m_parryPressTime = float.NegativeInfinity;
        m_dodgePressTime = float.NegativeInfinity;
        m_inputLockedUntil = float.NegativeInfinity;

        // 적 턴에 보이는 회피/패링 버튼을 이 캐릭터의 방어 동작에 연결합니다. (예전에는 연결이 없어 눌러도 반응 없음)
        BattleUIManager ui = BattleUIManager.Instance;
        if (ui != null)
        {
            if (ui.btn_parrying != null)
            {
                ui.btn_parrying.onClick.RemoveAllListeners();
                ui.btn_parrying.onClick.AddListener(OnParryCommand);
                ui.btn_parrying.interactable = true;
            }
            if (ui.btn_evasion != null)
            {
                ui.btn_evasion.onClick.RemoveAllListeners();
                ui.btn_evasion.onClick.AddListener(OnDodgeCommand);
                ui.btn_evasion.interactable = true;
            }
        }
    }

    /// <summary>
    /// 적의 타격이 끝났을 때 호출하여 방어 입력을 차단합니다.
    /// </summary>
    public void DisableDefenseMode()
    {
        isDefendingMode = false;
    }

    /// <summary>
    /// 적이 타격하는 순간 호출하여, 플레이어가 현재 방어에 성공했는지 판정 결과를 반환합니다.
    /// </summary>
    public EnemyBattleController.QTEResult GetCurrentDefenseResult() => ResolveIncomingHit(true, true);

    /// <summary>
    /// 적의 타격 순간에 호출합니다. 직전에 누른 입력이 창 안에 있으면 성공으로 판정하고 그 입력을 소비합니다.
    /// 성공하면 입력 잠금이 풀려 다음 타를 바로 막을 수 있습니다.
    /// </summary>
    public EnemyBattleController.QTEResult ResolveIncomingHit(bool parryable, bool dodgeable)
    {
        float now = Time.unscaledTime;

        if (parryable && now - m_parryPressTime <= parryWindow)
        {
            m_parryPressTime = float.NegativeInfinity;
            m_inputLockedUntil = now;
            return EnemyBattleController.QTEResult.Parried;
        }
        if (dodgeable && now - m_dodgePressTime <= dodgeWindow)
        {
            m_dodgePressTime = float.NegativeInfinity;
            m_inputLockedUntil = now;
            return EnemyBattleController.QTEResult.Dodged;
        }
        return EnemyBattleController.QTEResult.None;
    }

    private Animator GetAnimator()
    {
        if (m_ani == null) m_ani = m_unitPlayer.GetComponentInChildren<Animator>();
        return m_ani;
    }
}