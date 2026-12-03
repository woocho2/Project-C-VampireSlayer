using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;
using UnityEngine.SceneManagement;

/// <summary>
/// 전투 화면 UI 전체를 관리합니다.
///  - 전투 인트로에서 몬스터 이름 타이핑
///  - 행동 패널(공격/스킬 ↔ 회피/패링 버튼 전환), 안내 문구, 턴 순서 초상화
///    버튼 연결은 OpenPlayerCommands / BindDefenseCommands로만 합니다. (컨트롤러가 버튼을 직접 만지지 않음)
///  - 적 HP 바 (TrackEnemy로 지정한 적 한 명을 표시), 승리/패배 패널과 씬 이동 버튼
/// </summary>
public class BattleUIManager : MonoBehaviour
{
    public static BattleUIManager Instance { get; private set; }

    [Header("전투 시작 패널 UI")]
    public GameObject IntroPanel;
    public TextMeshProUGUI monsterNameText;

    [Header("패널 UI")]
    [SerializeField] GameObject TurnPanel;
    [SerializeField] GameObject GamePanel;
    [SerializeField] GameObject VictoryPanel;
    [SerializeField] Button btn_resume;
    [SerializeField] GameObject DefeatPanel;
    [SerializeField] Button btn_home;
    [SerializeField] Button btn_retry;
    public PlayerStatusUI[] playerStatusUIs;

    [Header("적 체력바 UI")]
    [SerializeField] Slider EnemyHPBar;
    [SerializeField] GameObject enemyHealthPanel;
    [SerializeField] TextMeshProUGUI enemyNameReadout;
    [SerializeField] TextMeshProUGUI enemyHpReadout;
    [SerializeField] TextMeshProUGUI turnPhaseReadout;

    private GameObject EnemyHealthRoot => enemyHealthPanel != null
        ? enemyHealthPanel : EnemyHPBar != null ? EnemyHPBar.gameObject : null;

    [Header("액션 버튼")]
    [SerializeField] private Button btn_attack;
    [SerializeField] private Button btn_skill;
    [SerializeField] private Button btn_evasion;
    [SerializeField] private Button btn_parrying;

    [Header("턴 오더 UI 설정")]
    [SerializeField] private Image[] turnPortraits = System.Array.Empty<Image>();

    [Header("전투 알림 UI")]
    public GameObject actionNotificationPanel;
    public TextMeshProUGUI actionNotificationText;

    [Header("스킬 타이밍")]
    [SerializeField] private BattleSkillTimingUI skillTiming;
    internal BattleSkillTimingUI SkillTiming => skillTiming;

    [SerializeField] private BattleSkillMenu skillMenu;
    internal BattleSkillMenu SkillMenu => skillMenu;

    [Header("자유 조준 UI (비워 두면 실행 시 자동 생성)")]
    [SerializeField] private BattleFreeAimUI freeAimUI;
    internal BattleFreeAimUI FreeAimUI => EnsureFreeAimUI();

    private BattleFreeAimUI EnsureFreeAimUI()
    {
        if (freeAimUI != null) return freeAimUI;
        Canvas canvas = GetComponentInChildren<Canvas>(true) ?? FindAnyObjectByType<Canvas>();
        if (canvas == null) return null;
        TMP_FontAsset font = actionNotificationText != null ? actionNotificationText.font
            : enemyNameReadout != null ? enemyNameReadout.font
            : monsterNameText != null ? monsterNameText.font
            : null;
        freeAimUI = BattleFreeAimUI.CreateRuntime(canvas.transform, font);
        return freeAimUI;
    }

    internal void OpenSkillMenu(UnitController unit, System.Action<int> select)
    {
        if (skillMenu == null || skillMenu.IsOpen) return;
        ShowPlayerActionUI(false);
        skillMenu.Open(unit, select);
        var target = BattleManager.Instance?.CurrentTarget;
        if (target != null && BattleCameraManager.Instance != null)
            BattleCameraManager.Instance.ShowShot(BattleCameraManager.Shot.SkillSelection, unit.transform, target.transform);
    }

    private UnitController m_trackedEnemy;

    // ==========================================
    // [1] 초기화
    // ==========================================
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            UIPanelTransition.HideImmediately(EnemyHealthRoot);
            if (EnemyHPBar != null) EnemyHPBar.onValueChanged.AddListener(RefreshEnemyHpReadout);
        }
        else Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (m_trackedEnemy != null) m_trackedEnemy.HealthChanged -= OnTrackedEnemyHealthChanged;
    }

    private void Start()
    {
        foreach (Image portrait in turnPortraits)
        {
            if (portrait != null) portrait.transform.parent.gameObject.SetActive(false);
        }

        UIPanelTransition.HideImmediately(GamePanel);
        UIPanelTransition.HideImmediately(TurnPanel);
        UIPanelTransition.HideImmediately(actionNotificationPanel);
        UIPanelTransition.HideImmediately(VictoryPanel);
        UIPanelTransition.HideImmediately(DefeatPanel);

        // 결과 패널 버튼: 계속하기/홈 → 필드, 다시 도전 → 전투 다시 시작
        if (btn_resume != null) btn_resume.onClick.AddListener(LoadFieldScene);
        if (btn_home != null) btn_home.onClick.AddListener(LoadFieldScene);
        if (btn_retry != null) btn_retry.onClick.AddListener(ReloadBattleScene);
    }

    // ==========================================
    // [2] 인트로 (BattleIntro 타임라인 시그널에서 호출)
    // ==========================================
    public void PlayBattleStartUI()
    {
        IntroPanel.SetActive(true);
        monsterNameText.gameObject.SetActive(false);
        UIPanelTransition.HideImmediately(GamePanel);
    }

    /// <summary>몬스터 이름을 한 글자씩 튀어나오듯 표시합니다.</summary>
    public void MonsterNameEffect()
    {
        if (BattleManager.Instance != null && BattleManager.Instance.EnemyUnits.Count > 0)
        {
            string enemyName = BattleManager.Instance.EnemyUnits[0].unitName;

            if (monsterNameText != null)
            {
                monsterNameText.gameObject.SetActive(true);
                monsterNameText.text = enemyName;
                monsterNameText.DOKill();

                StopAllCoroutines();
                StartCoroutine(TypeTextPunchRoutine(enemyName));
            }
        }
    }

    private IEnumerator TypeTextPunchRoutine(string textToPrint)
    {
        monsterNameText.text = textToPrint;
        monsterNameText.maxVisibleCharacters = 0;

        int totalCharacters = textToPrint.Length;

        for (int i = 0; i <= totalCharacters; i++)
        {
            monsterNameText.maxVisibleCharacters = i;

            if (i > 0)
            {
                monsterNameText.transform.localScale = Vector3.one * 2.0f;
                monsterNameText.transform.DOScale(Vector3.one, 0.15f).SetEase(Ease.OutBack);
                monsterNameText.transform.DOShakePosition(0.15f, 5f, 15, 90f);
            }
            yield return new WaitForSeconds(0.08f);
        }
    }

    /// <summary>인트로 패널을 닫고 전투 화면(GamePanel)을 켭니다.</summary>
    public void HideBattleStartUI()
    {
        if (monsterNameText != null) monsterNameText.DOKill();
        IntroPanel.SetActive(false);
        UIPanelTransition.Show(GamePanel);
    }

    // ==========================================
    // [3] 행동 패널 / 턴 순서 / 안내 문구
    // ==========================================
    /// <summary>내 턴이면 공격·스킬 버튼, 적 턴이면 회피·패링 버튼을 보여줍니다.</summary>
    public void SwitchTurnButtons(bool isPlayerTurn)
    {
        if (turnPhaseReadout != null) turnPhaseReadout.text = isPlayerTurn ? "YOUR TURN" : "DEFEND";
        if (btn_attack != null) btn_attack.gameObject.SetActive(isPlayerTurn);
        if (btn_skill != null) btn_skill.gameObject.SetActive(isPlayerTurn);

        if (btn_evasion != null) btn_evasion.gameObject.SetActive(!isPlayerTurn);
        if (btn_parrying != null) btn_parrying.gameObject.SetActive(!isPlayerTurn);
    }

    /// <summary>아군 턴: 공격·스킬 버튼을 이 행동에 연결하고 행동 패널을 엽니다.</summary>
    public void OpenPlayerCommands(UnityAction onAttack, UnityAction onSkill)
    {
        BindButton(btn_attack, onAttack, true);
        BindButton(btn_skill, onSkill, true);
        ShowPlayerActionUI(true, true);
    }

    /// <summary>행동을 골랐을 때: 공격·스킬 버튼을 막고 행동 패널을 닫습니다.</summary>
    public void ClosePlayerCommands()
    {
        if (skillMenu != null) skillMenu.Close();
        if (btn_attack != null) btn_attack.interactable = false;
        if (btn_skill != null) btn_skill.interactable = false;
        ShowPlayerActionUI(false);
    }

    /// <summary>적 턴: 패링·회피 버튼을 방어하는 아군의 행동에 연결합니다. (패널은 EnemyBattleController가 엶)</summary>
    public void BindDefenseCommands(UnityAction onParry, UnityAction onDodge)
    {
        BindButton(btn_parrying, onParry, true);
        BindButton(btn_evasion, onDodge, true);
    }

    private static void BindButton(Button button, UnityAction action, bool interactable)
    {
        if (button == null) return;
        button.onClick.RemoveAllListeners();
        if (action != null) button.onClick.AddListener(action);
        button.interactable = interactable;
    }

    /// <summary>행동 종류를 먼저 바꾸고 Canvas에 설정한 전환을 재생합니다.</summary>
    public void ShowPlayerActionUI(bool isOpen, bool isPlayerTurn = true)
    {
        if (isOpen)
        {
            SwitchTurnButtons(isPlayerTurn);
            UIPanelTransition.Show(TurnPanel);
        }
        else UIPanelTransition.Hide(TurnPanel);
    }

    /// <summary>씬에 배치한 초상화 슬롯을 현재 행동자부터 순서대로 갱신합니다.</summary>
    public void UpdateTurnOrderUI(List<Sprite> turnSprites)
    {
        for (int i = 0; i < turnPortraits.Length; i++)
        {
            Image portrait = turnPortraits[i];
            if (portrait == null) continue;

            GameObject row = portrait.transform.parent.gameObject;
            bool hasPortrait = i < turnSprites.Count && turnSprites[i] != null;
            if (!hasPortrait)
            {
                row.SetActive(false);
                continue;
            }
            if (row.activeSelf && portrait.sprite == turnSprites[i]) continue;

            portrait.sprite = turnSprites[i];
            row.SetActive(true);
            UIPanelTransition.Emphasize(portrait.gameObject);
        }
    }

    /// <summary>화면 중앙 안내 문구를 띄웁니다. (자동으로 사라지지 않으므로 HideActionNotification으로 닫음)</summary>
    public void ShowActionNotification(string message)
    {
        if (actionNotificationPanel != null && actionNotificationText != null)
        {
            actionNotificationText.text = message;
            UIPanelTransition.Show(actionNotificationPanel);
        }
    }

    public void HideActionNotification()
    {
        UIPanelTransition.Hide(actionNotificationPanel);
    }

    // ==========================================
    // [4] 적 HP 바
    // ==========================================
    /// <summary>
    /// HP 바에 표시할 적을 정합니다. (적이 여러 마리여도 바는 하나 → 지금 노리는 적)
    /// 그 적의 HP가 바뀌면 바가 따라 깎이고, 쓰러지면 숨깁니다.
    /// </summary>
    public void TrackEnemy(UnitController enemy)
    {
        if (m_trackedEnemy == enemy) return;
        if (m_trackedEnemy != null) m_trackedEnemy.HealthChanged -= OnTrackedEnemyHealthChanged;
        m_trackedEnemy = enemy;

        if (enemy == null || enemy.currentHP <= 0)
        {
            HideEnemyHPBar();
            return;
        }
        enemy.HealthChanged += OnTrackedEnemyHealthChanged;
        SetupEnemyHPBar(enemy.maxHP, enemy.currentHP, enemy.unitName);
    }

    private void OnTrackedEnemyHealthChanged(UnitController enemy)
    {
        UpdateEnemyHPBar(enemy.currentHP);
        if (enemy.currentHP <= 0) HideEnemyHPBar();
    }

    /// <summary>HP 바를 켜고 최대치/현재치를 맞춥니다.</summary>
    private void SetupEnemyHPBar(float maxHP, float currentHP, string enemyName = null)
    {
        if (EnemyHPBar != null)
        {
            EnemyHPBar.DOKill();
            if (enemyNameReadout != null) enemyNameReadout.text = enemyName ?? "";
            EnemyHPBar.maxValue = maxHP;
            EnemyHPBar.value = currentHP;
            RefreshEnemyHpReadout(EnemyHPBar.value);
            UIPanelTransition.Show(EnemyHealthRoot);
        }
    }

    /// <summary>적이 데미지를 입으면 HP 바를 0.3초 동안 부드럽게 깎습니다.</summary>
    private void UpdateEnemyHPBar(float currentHP)
    {
        if (EnemyHPBar == null || !EnemyHPBar.gameObject.activeInHierarchy) return;
        EnemyHPBar.DOKill();
        float duration = currentHP <= 0 ? .14f : .3f;
        EnemyHPBar.DOValue(currentHP, duration).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(EnemyHPBar.gameObject);
    }

    /// <summary>적이 쓰러지면 HP 바를 숨깁니다.</summary>
    public void HideEnemyHPBar()
    {
        UIPanelTransition.Hide(EnemyHealthRoot);
    }

    private void RefreshEnemyHpReadout(float hp)
    {
        if (enemyHpReadout != null)
            enemyHpReadout.SetText("{0:0} / {1:0}", hp, EnemyHPBar.maxValue);
    }

    // ==========================================
    // [5] 전투 결과
    // ==========================================
    public void ShowVictoryPanel()
    {
        HideAllPanels();
        UIPanelTransition.Show(VictoryPanel);
    }

    public void ShowDefeatPanel()
    {
        HideAllPanels();
        UIPanelTransition.Show(DefeatPanel);
    }

    private void HideAllPanels()
    {
        if (skillMenu != null) skillMenu.Close();
        if (skillTiming != null) skillTiming.Cancel();
        if (freeAimUI != null) freeAimUI.Hide();
        if (IntroPanel != null) IntroPanel.SetActive(false);
        UIPanelTransition.Hide(GamePanel);
        UIPanelTransition.Hide(TurnPanel);
        UIPanelTransition.Hide(actionNotificationPanel);
        HideEnemyHPBar();
        UIPanelTransition.Hide(VictoryPanel);
        UIPanelTransition.Hide(DefeatPanel);
    }

    private void LoadFieldScene()
    {
        SceneManager.LoadScene(SceneNames.Field);
    }

    private void ReloadBattleScene()
    {
        // 같은 몬스터와 다시 싸웁니다. (마주친 몬스터 정보는 GameManager에 남아 있음)
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
