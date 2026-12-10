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
    [SerializeField] TextMeshProUGUI victoryRewardText;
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
    [SerializeField] TextMeshProUGUI enemyStatusReadout;
    [SerializeField] TextMeshProUGUI turnPhaseReadout;
    [SerializeField] private GameObject enemyStatusBarRoot;
    [SerializeField] private StatusBadgeSlot[] enemyStatusBadges = System.Array.Empty<StatusBadgeSlot>();
    [SerializeField] private Sprite statusBurnSprite;
    [SerializeField] private Sprite statusBleedSprite;
    [SerializeField] private Sprite statusShockSprite;
    [SerializeField] private Sprite statusConfusionSprite;
    [SerializeField] private Sprite statusAttackBuffSprite;
    [SerializeField] private Sprite statusRegenSprite;
    private GameObject m_enemyStatusStrip;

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

    [Header("전용 UI (씬 Canvas 배치)")]
    [SerializeField] private BattleItemMenu itemMenu;
    [SerializeField] private BattleVictoryOverlay victoryOverlay;
    [SerializeField] private Sprite introBrushSprite;
    [SerializeField] private Sprite introDividerSprite;

    [Header("자유 조준 UI (씬 Canvas 배치)")]
    [SerializeField] private BattleFreeAimUI freeAimUI;
    internal BattleFreeAimUI FreeAimUI => EnsureFreeAimUI();

    [Header("대상 선택 안내 UI (씬 Canvas 배치)")]
    [SerializeField] private GameObject targetPromptRoot;
    [SerializeField] private Image targetPromptBorder;
    [SerializeField] private TMP_Text targetActionLabel;
    [SerializeField] private TMP_Text targetNameLabel;
    [SerializeField] private TMP_Text targetHintLabel;
    [SerializeField] private Button targetConfirmButton;
    [SerializeField] private Button targetCancelButton;

    [Header("전투 플로팅 데미지/회복 팝업 (씬 Canvas 배치)")]
    [SerializeField] private TMP_Text[] damagePopupTexts = System.Array.Empty<TMP_Text>();
    private int m_nextPopupIndex;

    private BattleVictoryOverlay EnsureVictoryOverlay()
    {
        if (victoryOverlay != null) return victoryOverlay;
        Canvas canvas = VictoryPanel != null ? VictoryPanel.GetComponentInParent<Canvas>(true) : null;
        if (canvas != null) canvas = canvas.rootCanvas;
        if (canvas == null) canvas = GetComponentInChildren<Canvas>(true) ?? FindAnyObjectByType<Canvas>();
        if (canvas == null) return null;
        victoryOverlay = canvas.GetComponentInChildren<BattleVictoryOverlay>(true);
        return victoryOverlay;
    }

    private BattleFreeAimUI EnsureFreeAimUI()
    {
        if (freeAimUI != null) return freeAimUI;
        Canvas canvas = GetComponentInChildren<Canvas>(true) ?? FindAnyObjectByType<Canvas>();
        if (canvas == null) return null;
        freeAimUI = canvas.GetComponentInChildren<BattleFreeAimUI>(true);
        if (freeAimUI != null) return freeAimUI;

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
        if (m_trackedEnemy != null)
        {
            m_trackedEnemy.HealthChanged -= OnTrackedEnemyHealthChanged;
            m_trackedEnemy.StatusChanged -= OnTrackedEnemyStatusChanged;
        }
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
        if (targetPromptRoot != null) UIPanelTransition.HideImmediately(targetPromptRoot);
        if (damagePopupTexts != null)
        {
            for (int i = 0; i < damagePopupTexts.Length; i++)
                if (damagePopupTexts[i] != null) damagePopupTexts[i].gameObject.SetActive(false);
        }
        EnsureItemMenu()?.Close();
        EnsureVictoryOverlay()?.Hide();

        // 결과 패널 버튼: 계속하기/홈 → 필드, 다시 도전 → 전투 다시 시작
        if (btn_resume != null) btn_resume.onClick.AddListener(LoadFieldScene);
        if (btn_home != null) btn_home.onClick.AddListener(LoadFieldScene);
        if (btn_retry != null) btn_retry.onClick.AddListener(ReloadBattleScene);
    }

    // ==========================================
    // [2] 인트로 (BattleIntro 타임라인 시그널에서 호출)
    // ==========================================
    private RectTransform m_introTopBar;
    private RectTransform m_introBottomBar;
    private RectTransform m_introBand;
    private RectTransform m_introTopRule;
    private RectTransform m_introBottomRule;
    private RectTransform m_introSlash;
    private TextMeshProUGUI m_introSubtitle;
    private TextMeshProUGUI m_introGhostText;
    private bool m_introBuilt;

    public void PlayBattleStartUI()
    {
        if (IntroPanel == null) return;
        EnsureIntroDecoration();
        IntroPanel.SetActive(true);
        if (monsterNameText != null) monsterNameText.gameObject.SetActive(false);
        if (m_introBand != null) m_introBand.gameObject.SetActive(false);
        if (m_introGhostText != null) m_introGhostText.gameObject.SetActive(false);
        AnimateIntroCinemaBars(show: true);
        UIPanelTransition.HideImmediately(GamePanel);
    }

    /// <summary>몬스터 이름을 대문자와 다크 판타지 배너·충격 잔상 연출로 등장시킵니다.</summary>
    public void MonsterNameEffect()
    {
        if (BattleManager.Instance == null || BattleManager.Instance.EnemyUnits.Count == 0) return;

        string enemyName = (BattleManager.Instance.EnemyUnits[0].unitName ?? string.Empty).ToUpperInvariant();
        if (monsterNameText == null) return;

        EnsureIntroDecoration();
        StopAllCoroutines();
        StartCoroutine(PlayCinematicIntroTitle(enemyName));
    }

    private IEnumerator PlayCinematicIntroTitle(string title)
    {
        monsterNameText.DOKill();
        monsterNameText.enableAutoSizing = false;
        monsterNameText.fontSize = 42f;
        monsterNameText.fontStyle = FontStyles.Bold;
        monsterNameText.text = title;
        monsterNameText.maxVisibleCharacters = int.MaxValue;
        monsterNameText.color = new Color(0.98f, 0.93f, 0.84f, 0f);
        monsterNameText.characterSpacing = 34f;
        monsterNameText.rectTransform.sizeDelta = new Vector2(760f, 74f);
        monsterNameText.transform.localScale = Vector3.one * 1.45f;
        monsterNameText.gameObject.SetActive(true);
        monsterNameText.transform.SetAsLastSibling();

        if (m_introBand != null)
        {
            m_introBand.DOKill();
            m_introBand.gameObject.SetActive(true);
            var bandCg = m_introBand.GetComponent<CanvasGroup>();
            bandCg.DOKill();
            bandCg.alpha = 0f;
            bandCg.DOFade(1f, 0.24f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(m_introBand.gameObject);
        }

        if (m_introTopRule != null) AnimateRuleExpand(m_introTopRule, 580f, 0.45f);
        if (m_introBottomRule != null) AnimateRuleExpand(m_introBottomRule, 580f, 0.45f);

        if (m_introSlash != null)
        {
            m_introSlash.DOKill();
            m_introSlash.localScale = new Vector3(0f, 1f, 1f);
            var slashImg = m_introSlash.GetComponent<Image>();
            slashImg.DOKill();
            slashImg.color = new Color(1f, 0.36f, 0.26f, 0.95f);
            m_introSlash.DOScaleX(1f, 0.26f).SetEase(Ease.OutExpo).SetUpdate(true).SetLink(m_introSlash.gameObject);
            slashImg.DOFade(0f, 0.55f).SetDelay(0.14f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(m_introSlash.gameObject);
        }

        if (m_introSubtitle != null)
        {
            bool firstStrike = GameManager.Instance != null && GameManager.Instance.PlayerFirstStrike;
            m_introSubtitle.text = firstStrike ? "FIRST STRIKE" : "HOSTILE ENCOUNTER";
            m_introSubtitle.color = firstStrike ? new Color(0.96f, 0.80f, 0.36f, 0f) : new Color(0.84f, 0.78f, 0.68f, 0f);
            m_introSubtitle.characterSpacing = 14f;
            m_introSubtitle.DOKill();
            m_introSubtitle.DOFade(0.95f, 0.32f).SetDelay(0.08f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(m_introSubtitle.gameObject);
            DOVirtual.Float(14f, 8f, 0.65f, v => { if (m_introSubtitle != null) m_introSubtitle.characterSpacing = v; })
                .SetEase(Ease.OutCubic).SetUpdate(true).SetLink(m_introSubtitle.gameObject);
        }

        // 본 제목: 크게 찍히듯 축소되며 자간이 안정적으로 모임
        monsterNameText.DOFade(1f, 0.18f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(monsterNameText.gameObject);
        monsterNameText.transform.DOScale(Vector3.one, 0.32f).SetEase(Ease.OutExpo).SetUpdate(true).SetLink(monsterNameText.gameObject);
        DOVirtual.Float(34f, 11f, 0.68f, v => { if (monsterNameText != null) monsterNameText.characterSpacing = v; })
            .SetEase(Ease.OutCubic).SetUpdate(true).SetLink(monsterNameText.gameObject);

        // 뒤로 퍼지는 핏빛 잔상 에코
        if (m_introGhostText != null)
        {
            m_introGhostText.DOKill();
            m_introGhostText.gameObject.SetActive(true);
            m_introGhostText.text = title;
            m_introGhostText.characterSpacing = 18f;
            m_introGhostText.color = new Color(0.92f, 0.24f, 0.20f, 0.78f);
            m_introGhostText.transform.localScale = Vector3.one;
            m_introGhostText.transform.DOScale(1.52f, 0.56f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(m_introGhostText.gameObject);
            m_introGhostText.DOFade(0f, 0.52f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(m_introGhostText.gameObject);
        }

        yield return new WaitForSeconds(0.10f);
        if (monsterNameText != null)
            monsterNameText.transform.DOPunchPosition(new Vector3(4f, 3f, 0f), 0.18f, 12, 0.6f).SetUpdate(true).SetLink(monsterNameText.gameObject);
    }

    private void AnimateRuleExpand(RectTransform rule, float targetWidth, float duration)
    {
        rule.DOKill();
        rule.localScale = new Vector3(0f, 1f, 1f);
        rule.sizeDelta = new Vector2(targetWidth, rule.sizeDelta.y);
        rule.DOScaleX(1f, duration).SetEase(Ease.OutExpo).SetUpdate(true).SetLink(rule.gameObject);
    }

    private void EnsureIntroDecoration()
    {
        if (m_introBuilt || IntroPanel == null || monsterNameText == null) return;
        m_introBuilt = true;

        var panelRect = (RectTransform)IntroPanel.transform;
        var titleRect = monsterNameText.rectTransform;

        // 상/하 시네마 레터박스 바
        m_introTopBar = CreateIntroBar(panelRect, "IntroTopBar", isTop: true, 66f);
        m_introBottomBar = CreateIntroBar(panelRect, "IntroBottomBar", isTop: false, 66f);

        // 제목 뒤 어두운 배너 밴드
        var bandGo = new GameObject("IntroTitleBand", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        bandGo.transform.SetParent(panelRect, false);
        m_introBand = (RectTransform)bandGo.transform;
        m_introBand.anchorMin = titleRect.anchorMin;
        m_introBand.anchorMax = titleRect.anchorMax;
        m_introBand.pivot = titleRect.pivot;
        m_introBand.anchoredPosition = titleRect.anchoredPosition + new Vector2(0f, 10f);
        m_introBand.sizeDelta = new Vector2(760f, 118f);
        var bandImg = bandGo.GetComponent<Image>();
        if (introBrushSprite != null) bandImg.sprite = introBrushSprite;
        bandImg.color = new Color(0.02f, 0.022f, 0.035f, 0.92f);
        bandImg.raycastTarget = false;

        Color gold = new Color(0.87f, 0.75f, 0.46f, 0.92f);
        m_introTopRule = CreateIntroRule(m_introBand, "TopRule", new Vector2(0f, 50f), introDividerSprite != null ? 10f : 1.5f, gold, introDividerSprite);
        m_introBottomRule = CreateIntroRule(m_introBand, "BottomRule", new Vector2(0f, -52f), introDividerSprite != null ? 10f : 1.5f, gold, introDividerSprite);
        m_introSlash = CreateIntroRule(m_introBand, "SlashFlare", new Vector2(0f, -10f), 3f, new Color(0.86f, 0.24f, 0.24f, 0.95f));
        m_introSlash.sizeDelta = new Vector2(700f, 3f);

        // 부제 (HOSTILE ENCOUNTER / FIRST STRIKE)
        var subGo = new GameObject("IntroSubtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        subGo.transform.SetParent(m_introBand, false);
        var subRect = (RectTransform)subGo.transform;
        subRect.anchorMin = new Vector2(0.5f, 0.5f);
        subRect.anchorMax = new Vector2(0.5f, 0.5f);
        subRect.anchoredPosition = new Vector2(0f, 34f);
        subRect.sizeDelta = new Vector2(520f, 24f);
        m_introSubtitle = subGo.GetComponent<TextMeshProUGUI>();
        m_introSubtitle.font = monsterNameText.font;
        m_introSubtitle.fontSize = 13.5f;
        m_introSubtitle.fontStyle = FontStyles.Bold;
        m_introSubtitle.alignment = TextAlignmentOptions.Center;
        m_introSubtitle.raycastTarget = false;

        // 뒤 잔상 텍스트
        var ghostGo = new GameObject("IntroGhostTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
        ghostGo.transform.SetParent(panelRect, false);
        var ghostRect = (RectTransform)ghostGo.transform;
        ghostRect.anchorMin = titleRect.anchorMin;
        ghostRect.anchorMax = titleRect.anchorMax;
        ghostRect.pivot = titleRect.pivot;
        ghostRect.anchoredPosition = titleRect.anchoredPosition;
        ghostRect.sizeDelta = new Vector2(760f, 74f);
        m_introGhostText = ghostGo.GetComponent<TextMeshProUGUI>();
        m_introGhostText.font = monsterNameText.font;
        m_introGhostText.fontSize = 42f;
        m_introGhostText.fontStyle = FontStyles.Bold;
        m_introGhostText.alignment = monsterNameText.alignment;
        m_introGhostText.raycastTarget = false;

        monsterNameText.transform.SetAsLastSibling();
    }

    private static RectTransform CreateIntroBar(RectTransform parent, string name, bool isTop, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = new Vector2(0f, isTop ? height : -height);
        rt.sizeDelta = new Vector2(0f, height);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.02f, 0.02f, 0.03f, 0.94f);
        img.raycastTarget = false;
        return rt;
    }

    private static RectTransform CreateIntroRule(RectTransform parent, string name, Vector2 pos, float height, Color color, Sprite sprite = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(580f, height);
        var img = go.GetComponent<Image>();
        if (sprite != null) img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    private void AnimateIntroCinemaBars(bool show)
    {
        if (m_introTopBar != null)
        {
            m_introTopBar.DOKill();
            float targetY = show ? 0f : m_introTopBar.sizeDelta.y;
            m_introTopBar.DOAnchorPosY(targetY, show ? 0.42f : 0.25f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(m_introTopBar.gameObject);
        }
        if (m_introBottomBar != null)
        {
            m_introBottomBar.DOKill();
            float targetY = show ? 0f : -m_introBottomBar.sizeDelta.y;
            m_introBottomBar.DOAnchorPosY(targetY, show ? 0.42f : 0.25f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(m_introBottomBar.gameObject);
        }
    }

    /// <summary>인트로 패널을 닫고 전투 화면(GamePanel)을 켭니다.</summary>
    public void HideBattleStartUI()
    {
        if (monsterNameText != null) monsterNameText.DOKill();
        if (m_introBand != null) m_introBand.DOKill();
        if (m_introGhostText != null) m_introGhostText.DOKill();
        AnimateIntroCinemaBars(show: false);
        if (IntroPanel != null) IntroPanel.SetActive(false);
        UIPanelTransition.Show(GamePanel);
    }

    // ==========================================
    // [3] 행동 패널 / 턴 순서 / 안내 문구
    // ==========================================
    [SerializeField] private Button btn_item;
    public BattleItemMenu ItemMenu => EnsureItemMenu();

    /// <summary>내 턴이면 공격·스킬·아이템 버튼, 적 턴이면 회피·패링 버튼을 보여줍니다.</summary>
    public void SwitchTurnButtons(bool isPlayerTurn)
    {
        EnsureItemButton();
        if (turnPhaseReadout != null) turnPhaseReadout.text = isPlayerTurn ? "YOUR TURN" : "DEFEND";
        if (btn_attack != null) btn_attack.gameObject.SetActive(isPlayerTurn);
        if (btn_skill != null) btn_skill.gameObject.SetActive(isPlayerTurn);
        if (btn_item != null) btn_item.gameObject.SetActive(isPlayerTurn);

        if (btn_evasion != null) btn_evasion.gameObject.SetActive(!isPlayerTurn);
        if (btn_parrying != null) btn_parrying.gameObject.SetActive(!isPlayerTurn);
    }

    /// <summary>아군 턴: 공격·스킬·아이템 버튼을 이 행동에 연결하고 행동 패널을 엽니다.</summary>
    public void OpenPlayerCommands(UnityAction onAttack, UnityAction onSkill, UnityAction onItem = null)
    {
        EnsureItemButton();
        BindButton(btn_attack, onAttack, true);
        BindButton(btn_skill, onSkill, true);
        BindButton(btn_item, onItem, onItem != null);
        ShowPlayerActionUI(true, true);
    }

    /// <summary>행동을 골랐을 때: 공격·스킬·아이템 버튼을 막고 행동 패널을 닫습니다.</summary>
    public void ClosePlayerCommands()
    {
        if (skillMenu != null) skillMenu.Close();
        if (itemMenu != null) itemMenu.Close();
        HideTargetPrompt();
        if (btn_attack != null) btn_attack.interactable = false;
        if (btn_skill != null) btn_skill.interactable = false;
        if (btn_item != null) btn_item.interactable = false;
        ShowPlayerActionUI(false);
    }

    public void OpenItemMenu(System.Action<BattleItemType> onPickItem, System.Action onCancel = null)
    {
        if (skillMenu != null) skillMenu.Close();
        HideTargetPrompt();
        ShowPlayerActionUI(false);
        EnsureItemMenu().OpenItems(onPickItem, onCancel);
    }

    public void ShowTargetPrompt(
        string actionSummary, UnitController target, int candidateCount, Color accent,
        UnityAction onConfirm, UnityAction onCancel)
    {
        if (targetPromptRoot == null) return;
        if (targetActionLabel != null) targetActionLabel.text = actionSummary ?? string.Empty;
        BindButton(targetConfirmButton, onConfirm, true);
        BindButton(targetCancelButton, onCancel, true);
        UpdateTargetPromptTarget(target, candidateCount, accent);
        UIPanelTransition.Show(targetPromptRoot);
    }

    public void UpdateTargetPromptTarget(UnitController target, int candidateCount, Color accent)
    {
        if (targetPromptRoot == null) return;
        if (targetPromptBorder != null)
            targetPromptBorder.color = Color.Lerp(new Color(0.60f, 0.52f, 0.35f, 0.90f), accent, 0.45f);

        if (targetNameLabel != null && target != null)
        {
            string name = (target.unitName ?? "TARGET").ToUpperInvariant();
            if (target.isPlayer)
            {
                targetNameLabel.text = target.currentHP <= 0
                    ? $"▶  {name}   (쓰러짐 · 0 / {target.maxHP})"
                    : $"▶  {name}   (HP {target.currentHP} / {target.maxHP}  ·  AP {target.currentAP} / {target.maxAP})";
            }
            else
            {
                targetNameLabel.text = $"▶  {name}   (HP {target.currentHP} / {target.maxHP})";
            }
        }

        if (targetHintLabel != null)
        {
            targetHintLabel.text = candidateCount > 1
                ? "[A / D · 클릭] 대상 전환   ·   [F] 실행   ·   [ESC] 취소"
                : "[F / 클릭] 실행   ·   [ESC / 우클릭] 취소";
        }
    }

    public void HideTargetPrompt()
    {
        if (targetPromptRoot != null) UIPanelTransition.Hide(targetPromptRoot);
    }

    public void ShowWorldPopup(UnitController unit, string text, BattlePopupKind kind)
    {
        if (unit == null || string.IsNullOrEmpty(text) || damagePopupTexts == null || damagePopupTexts.Length == 0) return;

        TMP_Text slot = damagePopupTexts[m_nextPopupIndex % damagePopupTexts.Length];
        m_nextPopupIndex = (m_nextPopupIndex + 1) % damagePopupTexts.Length;
        if (slot == null) return;

        Camera cam = Camera.main;
        RectTransform parentRt = slot.transform.parent as RectTransform;
        if (cam == null || parentRt == null) return;

        Vector3 worldPos = unit.transform.position + Vector3.up * 1.85f;
        Vector3 screenPt = cam.WorldToScreenPoint(worldPos);
        if (screenPt.z <= 0f) return;

        Canvas rootCanvas = parentRt.GetComponentInParent<Canvas>()?.rootCanvas;
        Camera uiCam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? rootCanvas.worldCamera
            : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, screenPt, uiCam, out Vector2 localPos))
            return;

        RectTransform rt = slot.rectTransform;
        rt.DOKill();
        slot.DOKill();

        Vector2 startPos = localPos + new Vector2(Random.Range(-42f, 42f), Random.Range(-10f, 18f));
        rt.anchoredPosition = startPos;
        rt.localScale = Vector3.one * (kind == BattlePopupKind.Critical ? 1.45f : 1.18f);

        slot.text = text;
        (Color col, float fontSize) = GetPopupVisual(kind);
        slot.fontSize = fontSize;
        slot.color = col;
        slot.gameObject.SetActive(true);
        slot.transform.SetAsLastSibling();

        float rise = kind == BattlePopupKind.Critical ? 78f : 60f;
        DOTween.Sequence()
            .SetUpdate(true)
            .Join(rt.DOScale(Vector3.one, 0.22f).SetEase(Ease.OutBack))
            .Join(rt.DOAnchorPosY(startPos.y + rise, 0.85f).SetEase(Ease.OutCubic))
            .Insert(0.45f, slot.DOFade(0f, 0.40f).SetEase(Ease.InQuad))
            .OnComplete(() => { if (slot != null) slot.gameObject.SetActive(false); })
            .SetLink(slot.gameObject);
    }

    private static (Color color, float fontSize) GetPopupVisual(BattlePopupKind kind) => kind switch
    {
        BattlePopupKind.Critical => (new Color(0.98f, 0.80f, 0.30f, 1f), 42f),
        BattlePopupKind.Burn => (new Color(1.00f, 0.48f, 0.26f, 1f), 28f),
        BattlePopupKind.Bleed => (new Color(0.92f, 0.27f, 0.35f, 1f), 28f),
        BattlePopupKind.Heal => (new Color(0.36f, 0.90f, 0.65f, 1f), 32f),
        BattlePopupKind.Mana => (new Color(0.44f, 0.78f, 1.00f, 1f), 28f),
        BattlePopupKind.Parry => (new Color(0.95f, 0.82f, 0.45f, 1f), 34f),
        BattlePopupKind.Dodge => (new Color(0.72f, 0.89f, 0.98f, 1f), 32f),
        _ => (new Color(0.96f, 0.93f, 0.88f, 1f), 32f)
    };

    private BattleItemMenu EnsureItemMenu()
    {
        if (itemMenu != null) return itemMenu;
        Canvas canvas = GetComponentInParent<Canvas>()?.rootCanvas ?? GetComponentInChildren<Canvas>(true) ?? FindAnyObjectByType<Canvas>();
        itemMenu = canvas != null ? canvas.GetComponentInChildren<BattleItemMenu>(true) : GetComponentInChildren<BattleItemMenu>(true);
        return itemMenu;
    }

    private void EnsureItemButton()
    {
        if (btn_item != null || btn_skill == null || btn_skill.transform.parent == null) return;
        GameObject clone = Instantiate(btn_skill.gameObject, btn_skill.transform.parent);
        clone.name = "Item Button";
        btn_item = clone.GetComponent<Button>();
        if (btn_item != null) btn_item.onClick.RemoveAllListeners();

        RectTransform skillRt = btn_skill.GetComponent<RectTransform>();
        RectTransform attackRt = btn_attack != null ? btn_attack.GetComponent<RectTransform>() : null;
        RectTransform itemRt = clone.GetComponent<RectTransform>();
        if (btn_skill.transform.parent.GetComponent<LayoutGroup>() == null && skillRt != null && itemRt != null)
        {
            if (attackRt != null)
            {
                float leftX = Mathf.Min(attackRt.anchoredPosition.x, skillRt.anchoredPosition.x);
                float gap = Mathf.Abs(skillRt.anchoredPosition.x - attackRt.anchoredPosition.x);
                float step = gap >= 10f ? gap : Mathf.Max(skillRt.rect.width, 130f) + 12f;
                itemRt.anchoredPosition = new Vector2(leftX - step, skillRt.anchoredPosition.y);
            }
            else
            {
                itemRt.anchoredPosition = skillRt.anchoredPosition + new Vector2(-160f, 0f);
            }
        }

        TextMeshProUGUI[] labels = clone.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (labels.Length == 1)
        {
            labels[0].text = "[Q] ITEM";
        }
        else if (labels.Length > 1)
        {
            for (int i = 0; i < labels.Length; i++)
            {
                string trimmed = labels[i].text != null ? labels[i].text.Trim() : string.Empty;
                if (trimmed.Length <= 2) labels[i].text = "Q";
                else labels[i].text = "ITEM";
            }
        }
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
        if (m_trackedEnemy != null)
        {
            m_trackedEnemy.HealthChanged -= OnTrackedEnemyHealthChanged;
            m_trackedEnemy.StatusChanged -= OnTrackedEnemyStatusChanged;
        }
        m_trackedEnemy = enemy;

        if (enemy == null || enemy.currentHP <= 0)
        {
            RefreshEnemyStatuses(null);
            HideEnemyHPBar();
            return;
        }
        enemy.HealthChanged += OnTrackedEnemyHealthChanged;
        enemy.StatusChanged += OnTrackedEnemyStatusChanged;
        SetupEnemyHPBar(enemy.maxHP, enemy.currentHP, enemy.unitName);
        RefreshEnemyStatuses(enemy);
    }

    private void OnTrackedEnemyHealthChanged(UnitController enemy)
    {
        UpdateEnemyHPBar(enemy.currentHP);
        if (enemy.currentHP <= 0) HideEnemyHPBar();
    }

    private void OnTrackedEnemyStatusChanged(UnitController enemy) => RefreshEnemyStatuses(enemy);

    private void RefreshEnemyStatuses(UnitController enemy)
    {
        if (enemyStatusBadges != null && enemyStatusBadges.Length > 0)
        {
            if (m_enemyStatusStrip != null) m_enemyStatusStrip.SetActive(false);
            StatusBadgeUtility.Refresh(
                enemyStatusBarRoot, enemyStatusBadges, enemy,
                statusAttackBuffSprite, statusRegenSprite, statusBurnSprite,
                statusBleedSprite, statusShockSprite, statusConfusionSprite);
            return;
        }

        string summary = enemy != null && enemy.currentHP > 0 ? enemy.FormatStatusTags() : string.Empty;
        bool hasStatus = !string.IsNullOrEmpty(summary);
        if (hasStatus && enemyStatusReadout == null && EnemyHealthRoot != null)
            CreateEnemyStatusStrip(EnemyHealthRoot.transform);

        if (m_enemyStatusStrip != null)
            m_enemyStatusStrip.SetActive(hasStatus);
        else if (enemyStatusReadout != null)
            enemyStatusReadout.gameObject.SetActive(hasStatus);

        if (hasStatus && enemyStatusReadout != null)
            enemyStatusReadout.text = summary;
    }

    private void CreateEnemyStatusStrip(Transform enemyRoot)
    {
        var holder = new GameObject("Status Strip", typeof(RectTransform), typeof(Image));
        holder.transform.SetParent(enemyRoot, false);
        RectTransform rt = (RectTransform)holder.transform;
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -6f);
        rt.sizeDelta = new Vector2(360f, 24f);

        Image bg = holder.GetComponent<Image>();
        bg.color = new Color(0.045f, 0.052f, 0.075f, 0.88f);
        bg.raycastTarget = false;

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(holder.transform, false);
        RectTransform trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8f, 0f);
        trt.offsetMax = new Vector2(-8f, 0f);

        enemyStatusReadout = txtGo.GetComponent<TextMeshProUGUI>();
        if (enemyNameReadout != null) enemyStatusReadout.font = enemyNameReadout.font;
        enemyStatusReadout.fontSize = 13f;
        enemyStatusReadout.fontStyle = FontStyles.Bold;
        enemyStatusReadout.alignment = TextAlignmentOptions.Center;
        enemyStatusReadout.raycastTarget = false;
        m_enemyStatusStrip = holder;
    }

    /// <summary>HP 바를 켜고 최대치/현재치를 맞춥니다.</summary>
    private void SetupEnemyHPBar(float maxHP, float currentHP, string enemyName = null)
    {
        if (EnemyHPBar != null)
        {
            EnemyHPBar.DOKill();
            if (enemyNameReadout != null) enemyNameReadout.text = (enemyName ?? string.Empty).ToUpperInvariant();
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
    internal void ShowVictoryOverlay(BattleVictorySummary summary)
    {
        HideAllPanels();
        BattleVictoryOverlay overlay = EnsureVictoryOverlay();
        if (overlay != null) overlay.Show(summary, LoadFieldScene);
        else ShowVictoryPanel(summary.gainedExperience, summary.acquiredRune);
    }

    public void ShowVictoryPanel(long gainedExperience = 0, RuneType acquiredRune = RuneType.None)
    {
        if (victoryRewardText != null)
        {
            string runeLine = acquiredRune != RuneType.None
                ? $"<color=#E9C38F>획득한 룬  <b>{RuneEffects.GetDisplayName(acquiredRune)}</b></color>"
                : "<color=#B8A6B2>획득한 룬  없음</color>";
            victoryRewardText.text = $"획득 경험치  <b>+{gainedExperience} XP</b>\n{runeLine}";
        }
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
        if (itemMenu != null) itemMenu.Close();
        HideTargetPrompt();
        BattleMagicFx.HideTargetIndicator();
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
        ParrySlowMotion.Stop();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneNames.Field);
    }

    private void ReloadBattleScene()
    {
        ParrySlowMotion.Stop();
        Time.timeScale = 1f;
        GameManager.Instance?.RestoreBattleEntryPartyHP();
        // 같은 몬스터와 다시 싸웁니다. (마주친 몬스터 정보는 GameManager에 남아 있음)
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
