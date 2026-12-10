using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>씬 Canvas에 배치된 미니맵, 파티 요약, 캐릭터 정보창을 갱신합니다.</summary>
[DefaultExecutionOrder(-60)]
public class FieldUIManager : MonoBehaviour
{
    [Serializable]
    private class RosterSlot
    {
        public Button button = null;
        public Image portrait = null;
        public TextMeshProUGUI label = null;
        public Graphic highlight = null;
    }

    [Serializable]
    private class ThumbnailSlot
    {
        public GameObject panel = null;
        public Image portrait = null;
    }

    [Serializable]
    private class StatAllocationRow
    {
        public TMP_Text labelText = null;
        public TMP_Text valueText = null;
        public Button addButton = null;
        public TMP_Text addLabel = null;
        public Image flashImage = null;
        public TMP_Text deltaText = null;
    }

    public static FieldUIManager Instance { get; private set; }
    public bool IsCharacterPanelOpen => characterPanel != null && characterPanel.gameObject.activeSelf;
    public bool IsFieldInputBlocked => IsCharacterPanelOpen || (dialogue != null && dialogue.IsOpen);
    internal const int PreviewLayer = 30;

    [Header("미니맵")]
    [SerializeField] private Camera mapCamera;
    [SerializeField] private RawImage mapImage;
    [SerializeField] private RectTransform mapArrow;

    [Header("파티 요약")]
    [SerializeField] private RectTransform partyPopup;
    [SerializeField] private Image activePortrait;
    [SerializeField] private TextMeshProUGUI activeName;
    [SerializeField] private ThumbnailSlot[] partyThumbnails = Array.Empty<ThumbnailSlot>();

    [Header("캐릭터 정보창")]
    [SerializeField] private RectTransform characterPanel;
    [SerializeField] private Button closeButton;
    [SerializeField] private RosterSlot[] rosterSlots = Array.Empty<RosterSlot>();
    [SerializeField] private FieldCharacterPreview preview;
    [SerializeField] private RawImage modelImage;
    [SerializeField] private TextMeshProUGUI characterName;
    [SerializeField] private TextMeshProUGUI hp;
    [SerializeField] private TextMeshProUGUI attack;
    [SerializeField] private TextMeshProUGUI defense;
    [SerializeField] private TextMeshProUGUI speed;
    [SerializeField] private TMP_Text statPointsText;
    [SerializeField] private StatAllocationRow[] statRows = Array.Empty<StatAllocationRow>();

    [Header("룬과 스킬")]
    [SerializeField] private Button runeTab;
    [SerializeField] private Button skillTab;

    [Header("룬 장착")]
    [SerializeField] private FieldRuneLoadoutUI runeLoadout;
    [SerializeField] private RectTransform runePickupNotice;
    [SerializeField] private TMP_Text runePickupTitle;

    [Header("치유 석상 연출")]
    [SerializeField] private Image healingAuraFlash;
    [SerializeField] private RectTransform healingRestNotice;
    [SerializeField] private TMP_Text healingRestTitle;
    [SerializeField] private TMP_Text healingRestDetail;

    [Header("스킬 장착")]
    [SerializeField] private FieldSkillWindowUI skillWindow;

    [Header("필드 대화")]
    [SerializeField] private FieldDialogueUI dialogue;

    private bool runeLoadoutInitialized;
    private bool skillWindowInitialized;

    private const float PartyDisplaySeconds = 5f;
    private const float RunePickupDisplaySeconds = 3.5f;
    private const float HealingNoticeDisplaySeconds = 3.5f;
    private const float MapRefreshSeconds = 0.15f;
    private readonly Dictionary<int, RosterSlot> rosterByIndex = new();
    private Transform mapTarget;
    private PlayerInputController playerInput;
    private RenderTexture mapTexture;
    private int activeIndex = -1;
    private int selectedIndex = -1;
    private float partyVisibleUntil;
    private float runePickupVisibleUntil;
    private float healingNoticeVisibleUntil;
    private Tween healingFlashTween;
    private float nextMapRefresh;
    private float? timeScaleBeforeModal;
    private bool m_devSubscribed;
    private readonly Vector2[] m_deltaBasePositions = new Vector2[4];
    private readonly bool[] m_deltaBaseCached = new bool[4];
    private Color[] m_summaryBaseColors;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        UIPanelTransition.HideImmediately(partyPopup.gameObject);
        UIPanelTransition.HideImmediately(characterPanel.gameObject);
        closeButton.onClick.AddListener(CloseCharacterPanel);
        runeTab.onClick.AddListener(OpenRuneWindow);
        skillTab.onClick.AddListener(OpenSkillWindow);
        for (int i = 0; i < statRows.Length; i++)
        {
            if (statRows[i]?.addButton == null) continue;
            CharacterStatType statType = (CharacterStatType)i;
            statRows[i].addButton.onClick.AddListener(() => AllocateStat(statType));
        }
        if (runePickupNotice != null) UIPanelTransition.HideImmediately(runePickupNotice.gameObject);
        if (healingRestNotice != null) UIPanelTransition.HideImmediately(healingRestNotice.gameObject);
        if (healingAuraFlash != null) healingAuraFlash.gameObject.SetActive(false);
        preview.Initialize(modelImage);
        if (dialogue != null) dialogue.Initialize(ResumeFromModal);
        EnsureRuneLoadout();
        EnsureSkillWindow();
        SubscribeDevEvents();

        if (mapCamera == null || mapImage == null || mapArrow == null) return;

        mapTexture = new RenderTexture(240, 240, 16, RenderTextureFormat.ARGB32) { name = "Field minimap" };
        mapCamera.targetTexture = mapTexture;
        mapImage.texture = mapTexture;
        mapImage.enabled = true;
    }

    private void Start()
    {
        var party = FindAnyObjectByType<PartyManager>();
        if (party != null)
        {
            mapTarget = party.transform;
            playerInput = party.GetComponent<PlayerInputController>();
        }
        var gm = GameManager.Instance;
        if (gm == null) return;
        SubscribeDevEvents();

        BindRoster(gm.partyMembers);
        if (activeIndex < 0) UpdatePartyUI(gm.currentPartyIndex, false);
    }

    private void Update()
    {
        HandleFieldUIInput();

        if (partyPopup.gameObject.activeSelf && Time.unscaledTime >= partyVisibleUntil)
            UIPanelTransition.Hide(partyPopup.gameObject);
        if (runePickupNotice != null && runePickupNotice.gameObject.activeSelf &&
            Time.unscaledTime >= runePickupVisibleUntil)
            UIPanelTransition.Hide(runePickupNotice.gameObject);
        if (healingRestNotice != null && healingRestNotice.gameObject.activeSelf &&
            Time.unscaledTime >= healingNoticeVisibleUntil)
            UIPanelTransition.Hide(healingRestNotice.gameObject);
    }

    private void HandleFieldUIInput()
    {
        var keyboard = Keyboard.current;
        bool interact = playerInput != null && playerInput.InteractPressedThisFrame;
        if (dialogue != null && dialogue.IsOpen)
        {
            if (keyboard?.escapeKey.wasPressedThisFrame == true) dialogue.Close();
            else if (interact) dialogue.Advance();
            return;
        }

        if (keyboard?.pKey.wasPressedThisFrame == true) ToggleCharacterPanel();
        else if (IsCharacterPanelOpen && keyboard?.escapeKey.wasPressedThisFrame == true)
        {
            if (runeLoadout != null && runeLoadout.IsOpen) runeLoadout.Close();
            else if (skillWindow != null && skillWindow.IsOpen) skillWindow.Close();
            else CloseCharacterPanel();
        }

        var gm = GameManager.Instance;
        bool canInteract = !IsCharacterPanelOpen && gm != null && !gm.IsTransitioningToBattle && playerInput != null;
        if (dialogue == null) return;
        dialogue.RefreshTarget(canInteract ? playerInput.transform : null);
        if (!canInteract || !interact) return;

        var target = dialogue.OpenNearbyDialogue();
        if (target == null) return;

        PauseForModal();
        if (target.RestoresPartyHP)
        {
            gm.RestAtHealingObject();
            PlayHealingStatueFeedback(target, playerInput.transform);
        }
        if (gm.TryAcquireRune(target.RewardRune)) ShowRunePickup(target.RewardRune);
    }

    private void PlayHealingStatueFeedback(FieldDialogueTarget target, Transform player)
    {
        if (target != null)
            HitSparkFx.HealingBlessing(target.transform.position);
        if (player != null)
            HitSparkFx.HealingBlessing(player.position);

        if (healingAuraFlash != null)
        {
            healingFlashTween?.Kill();
            Color baseColor = new Color(0.28f, 0.80f, 0.58f, 0f);
            healingAuraFlash.color = baseColor;
            healingAuraFlash.gameObject.SetActive(true);
            healingFlashTween = DOTween.Sequence()
                .SetUpdate(true)
                .Append(healingAuraFlash.DOFade(0.50f, 0.22f).SetEase(Ease.OutQuad))
                .Append(healingAuraFlash.DOFade(0f, 0.85f).SetEase(Ease.InQuad))
                .OnComplete(() =>
                {
                    if (healingAuraFlash != null)
                        healingAuraFlash.gameObject.SetActive(false);
                });
        }

        if (healingRestNotice != null)
        {
            if (healingRestTitle != null) healingRestTitle.text = "성소의 축복";
            if (healingRestDetail != null) healingRestDetail.text = "파티 체력 및 포션(1/1/1)이 회복되었습니다";
            healingNoticeVisibleUntil = Time.unscaledTime + HealingNoticeDisplaySeconds;
            UIPanelTransition.Show(healingRestNotice.gameObject);
            UIPanelTransition.Emphasize(healingRestNotice.gameObject);
        }
    }

    private void ShowRunePickup(RuneType rune)
    {
        if (runePickupNotice == null || rune == RuneType.None) return;

        runePickupTitle.text = $"{RuneEffects.GetDisplayName(rune)} 획득";
        runePickupVisibleUntil = Time.unscaledTime + RunePickupDisplaySeconds;
        UIPanelTransition.Show(runePickupNotice.gameObject);
        UIPanelTransition.Emphasize(runePickupNotice.gameObject);
    }

    private void LateUpdate()
    {
        if (mapTexture == null || mapTarget == null || IsFieldInputBlocked) return;
        mapArrow.localRotation = Quaternion.Euler(0, 0, -mapTarget.eulerAngles.y);
        if (Time.unscaledTime < nextMapRefresh) return;

        nextMapRefresh = Time.unscaledTime + MapRefreshSeconds;
        mapCamera.transform.position = mapTarget.position + Vector3.up * 85f;
        mapCamera.Render();
    }

    private void OnDisable()
    {
        if (!timeScaleBeforeModal.HasValue) return;
        if (IsCharacterPanelOpen)
        {
            UIPanelTransition.HideImmediately(characterPanel.gameObject);
            FinishCharacterPanelClose();
        }
        else if (dialogue != null && dialogue.IsOpen) dialogue.CloseImmediately();
        ResumeFromModal();
    }

    private void OnDestroy()
    {
        healingFlashTween?.Kill();
        healingFlashTween = null;
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged -= OnDevStateChanged;
        if (Instance != this) return;
        Instance = null;
        if (mapCamera != null) mapCamera.targetTexture = null;
        if (mapTexture == null) return;
        mapTexture.Release();
        Destroy(mapTexture);
    }

    private void SubscribeDevEvents()
    {
        if (m_devSubscribed || GameManager.Instance == null) return;
        GameManager.Instance.DevStateChanged += OnDevStateChanged;
        m_devSubscribed = true;
    }

    private void OnDevStateChanged()
    {
        if (IsCharacterPanelOpen && selectedIndex >= 0)
            RefreshCharacterStats(selectedIndex);
    }

    private void BindRoster(PlayerDataSO[] party)
    {
        foreach (var slot in rosterSlots) slot.button.gameObject.SetActive(false);
        if (party == null) return;
        int position = 0;
        for (int i = 0; i < party.Length && position < rosterSlots.Length; i++)
        {
            if (party[i] == null) continue;
            int index = i;
            var slot = rosterSlots[position++];
            if (slot.portrait != null)
            {
                slot.portrait.sprite = party[i].FacePortrait;
                slot.portrait.enabled = slot.portrait.sprite != null;
            }
            if (slot.label != null) slot.label.text = party[i].playerName.ToUpperInvariant();
            if (slot.button != null)
            {
                slot.button.onClick.AddListener(() => SelectCharacter(index));
                slot.button.gameObject.SetActive(true);
            }
            rosterByIndex.Add(i, slot);
        }
    }

    public void UpdatePartyUI(int index, bool showPopup = true)
    {
        var party = GameManager.Instance?.partyMembers;
        if (party == null || index < 0 || index >= party.Length || party[index] == null) return;
        activeIndex = index;
        activePortrait.sprite = party[index].FacePortrait;
        activePortrait.enabled = activePortrait.sprite != null;
        activeName.text = party[index].playerName.ToUpperInvariant();

        int position = 0;
        for (int i = 0; i < party.Length && position < partyThumbnails.Length; i++)
        {
            if (i == index || party[i] == null || party[i].FacePortrait == null) continue;
            var thumbnail = partyThumbnails[position++];
            thumbnail.portrait.sprite = party[i].FacePortrait;
            thumbnail.panel.SetActive(true);
        }
        for (int i = position; i < partyThumbnails.Length; i++)
            partyThumbnails[i].panel.SetActive(false);

        if (!showPopup) return;
        partyVisibleUntil = Time.unscaledTime + PartyDisplaySeconds;
        if (!IsFieldInputBlocked) UIPanelTransition.Show(partyPopup.gameObject);
    }

    public void ToggleCharacterPanel()
    {
        if (UIPanelTransition.WantsVisible(characterPanel.gameObject))
        {
            CloseCharacterPanel();
            return;
        }
        if (IsCharacterPanelOpen)
        {
            // 닫히는 도중 P를 다시 눌렀으면 현재 위치와 투명도에서 열기를 이어 갑니다.
            UIPanelTransition.Show(characterPanel.gameObject);
            return;
        }

        var gm = GameManager.Instance;
        if (gm == null || gm.IsTransitioningToBattle || IsFieldInputBlocked || gm.partyMembers == null) return;
        int index = Array.FindIndex(gm.partyMembers, member => member != null);
        if (index < 0) return;

        PauseForModal();
        selectedIndex = -1;
        UIPanelTransition.Show(characterPanel.gameObject);
        preview.ShowLineup(gm.partyMembers, index, SelectCharacter, AlignRosterSlotsUnderCharacters);
        SelectCharacter(index);
    }

    private void CloseCharacterPanel()
    {
        runeLoadout?.Close();
        skillWindow?.Close();
        if (!UIPanelTransition.WantsVisible(characterPanel.gameObject)) return;
        UIPanelTransition.Hide(characterPanel.gameObject, FinishCharacterPanelClose);
    }

    private void FinishCharacterPanelClose()
    {
        selectedIndex = -1;
        if (preview != null) preview.Clear();
        ResumeFromModal();
    }

    private void PauseForModal()
    {
        timeScaleBeforeModal ??= Time.timeScale;
        Time.timeScale = 0f;
        UIPanelTransition.Hide(partyPopup.gameObject);
    }

    private void ResumeFromModal()
    {
        if (timeScaleBeforeModal is not float timeScale) return;
        Time.timeScale = timeScale;
        timeScaleBeforeModal = null;
        if (isActiveAndEnabled && partyPopup != null && Time.unscaledTime < partyVisibleUntil)
            UIPanelTransition.Show(partyPopup.gameObject);
        nextMapRefresh = 0;
    }

    private void SelectCharacter(int index)
    {
        var gm = GameManager.Instance;
        if (gm?.partyMembers == null || index < 0 || index >= gm.partyMembers.Length) return;
        var data = gm.partyMembers[index];
        if (data == null || selectedIndex == index) return;
        selectedIndex = index;
        ResetStatFeedbackTweens();
        RefreshCharacterStats(index);

        foreach (var entry in rosterByIndex)
        {
            bool active = entry.Key == index;
            if (entry.Value.highlight != null) entry.Value.highlight.enabled = active;
            if (entry.Value.label != null)
                entry.Value.label.color = active ? new Color(0.87f, 0.77f, 0.52f, 1f) : new Color(0.70f, 0.72f, 0.78f, 0.85f);
            Transform frame = entry.Value.button != null ? entry.Value.button.transform.Find("Frame") : null;
            if (frame != null && frame.TryGetComponent<Image>(out Image frameImg))
                frameImg.color = active ? new Color(0.87f, 0.75f, 0.46f, 0.96f) : new Color(0.36f, 0.41f, 0.49f, 0.78f);
        }
        preview.SetSelectedIndex(index);
    }

    private void AlignRosterSlotsUnderCharacters()
    {
        if (modelImage == null || preview == null || rosterByIndex.Count == 0) return;

        RectTransform stageRt = modelImage.rectTransform;
        Vector3[] stageCorners = new Vector3[4];
        stageRt.GetWorldCorners(stageCorners); // 0: bottom-left, 3: bottom-right
        Vector3 bottomLeft = stageCorners[0];
        Vector3 bottomRight = stageCorners[3];

        foreach (var entry in rosterByIndex)
        {
            if (entry.Value?.button == null) continue;
            RectTransform slotRt = entry.Value.button.GetComponent<RectTransform>();
            if (slotRt == null) continue;

            if (slotRt.parent != null && slotRt.parent.TryGetComponent<LayoutGroup>(out LayoutGroup lg) && lg.enabled)
                lg.enabled = false;

            float vx = preview.GetViewportX(entry.Key);
            Vector3 worldAnchor = Vector3.Lerp(bottomLeft, bottomRight, vx);
            Vector3 pos = slotRt.position;
            pos.x = worldAnchor.x;
            pos.y = bottomLeft.y;
            slotRt.position = pos;
        }
    }

    private void AllocateStat(CharacterStatType statType)
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0 || selectedIndex >= gm.partyMembers.Length) return;
        PlayerDataSO data = gm.partyMembers[selectedIndex];
        if (data == null) return;

        int prevStat = gm.GetStatValue(data, statType);
        int prevMaxHp = gm.GetMaxHealth(data);
        int prevAtk = gm.GetAttack(data);
        int prevDef = gm.GetDefense(data);
        float prevCrit = gm.GetCritChance(data);

        if (!gm.TrySpendStatPoint(data, statType)) return;

        RefreshCharacterStats(selectedIndex);

        int statDelta = gm.GetStatValue(data, statType) - prevStat;
        int hpDelta = gm.GetMaxHealth(data) - prevMaxHp;
        int atkDelta = gm.GetAttack(data) - prevAtk;
        int defDelta = gm.GetDefense(data) - prevDef;
        float critDeltaPct = (gm.GetCritChance(data) - prevCrit) * 100f;

        (string deltaLabel, Color accentColor) = statType switch
        {
            CharacterStatType.Vitality => (hpDelta > 0 ? $"+{hpDelta} HP" : $"+{statDelta}", new Color(0.42f, 0.94f, 0.64f, 1f)),
            CharacterStatType.Power => (atkDelta > 0 ? $"+{atkDelta} ATK" : $"+{statDelta}", new Color(1.0f, 0.74f, 0.36f, 1f)),
            CharacterStatType.Defense => (defDelta > 0 ? $"+{defDelta} DEF" : $"+{statDelta} 스탯", new Color(0.58f, 0.84f, 1.0f, 1f)),
            CharacterStatType.Luck => ($"+{critDeltaPct:0.##}% 치명", new Color(1.0f, 0.89f, 0.44f, 1f)),
            _ => ($"+{statDelta}", new Color(0.95f, 0.86f, 0.50f, 1f))
        };

        PlayStatUpgradeFeedback(statType, deltaLabel, accentColor);
    }

    private void PlayStatUpgradeFeedback(CharacterStatType statType, string deltaLabel, Color accentColor)
    {
        int rowIndex = (int)statType;
        Color creamText = new(0.95f, 0.92f, 0.86f, 1f);
        if (rowIndex >= 0 && rowIndex < statRows.Length)
        {
            StatAllocationRow row = statRows[rowIndex];
            if (row != null)
            {
                if (row.flashImage != null)
                {
                    row.flashImage.DOKill();
                    row.flashImage.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.34f);
                    row.flashImage.DOFade(0f, 0.42f).SetEase(Ease.OutQuad).SetUpdate(true);
                }

                if (row.valueText != null)
                {
                    RectTransform valRt = row.valueText.rectTransform;
                    valRt.DOKill();
                    valRt.localScale = Vector3.one;
                    valRt.DOPunchScale(Vector3.one * 0.28f, 0.28f, 6, 0.6f).SetUpdate(true);

                    Color targetCol = row.valueText.color;
                    row.valueText.DOKill();
                    row.valueText.color = accentColor;
                    row.valueText.DOColor(targetCol, 0.45f).SetEase(Ease.OutQuad).SetUpdate(true);
                }

                if (row.addButton != null)
                {
                    RectTransform btnRt = row.addButton.GetComponent<RectTransform>();
                    btnRt.DOKill();
                    btnRt.localScale = Vector3.one;
                    btnRt.DOPunchScale(Vector3.one * 0.18f, 0.22f, 6, 0.5f).SetUpdate(true);
                }

                if (row.deltaText != null)
                {
                    RectTransform deltaRt = row.deltaText.rectTransform;
                    if (rowIndex < m_deltaBasePositions.Length)
                    {
                        if (!m_deltaBaseCached[rowIndex])
                        {
                            m_deltaBasePositions[rowIndex] = deltaRt.anchoredPosition;
                            m_deltaBaseCached[rowIndex] = true;
                        }
                        deltaRt.anchoredPosition = m_deltaBasePositions[rowIndex];
                    }

                    deltaRt.DOKill();
                    row.deltaText.DOKill();
                    row.deltaText.text = deltaLabel;
                    row.deltaText.color = new Color(accentColor.r, accentColor.g, accentColor.b, 1f);
                    deltaRt.localScale = Vector3.one * 1.12f;

                    DOTween.Sequence()
                        .SetUpdate(true)
                        .Join(deltaRt.DOAnchorPosY(deltaRt.anchoredPosition.y + 18f, 0.72f).SetEase(Ease.OutCubic))
                        .Join(deltaRt.DOScale(1f, 0.22f).SetEase(Ease.OutBack))
                        .Join(row.deltaText.DOFade(0f, 0.45f).SetDelay(0.28f).SetEase(Ease.InQuad));
                }

                if (statType == CharacterStatType.Luck && row.labelText != null)
                {
                    RectTransform lblRt = row.labelText.rectTransform;
                    lblRt.DOKill();
                    lblRt.localScale = Vector3.one;
                    lblRt.DOPunchScale(new Vector3(0.06f, 0.14f, 0f), 0.28f, 5, 0.5f).SetUpdate(true);
                }
            }
        }

        TMP_Text summaryTarget = statType switch
        {
            CharacterStatType.Vitality => hp,
            CharacterStatType.Power => attack,
            CharacterStatType.Defense => defense,
            _ => null
        };
        if (summaryTarget != null)
        {
            m_summaryBaseColors ??= new[]
            {
                hp != null ? hp.color : creamText,
                attack != null ? attack.color : creamText,
                defense != null ? defense.color : creamText
            };
            Color baseSummaryColor = statType switch
            {
                CharacterStatType.Vitality => m_summaryBaseColors[0],
                CharacterStatType.Power => m_summaryBaseColors[1],
                CharacterStatType.Defense => m_summaryBaseColors[2],
                _ => creamText
            };

            RectTransform rt = summaryTarget.rectTransform;
            rt.DOKill();
            rt.localScale = Vector3.one;
            rt.DOPunchScale(Vector3.one * 0.20f, 0.28f, 6, 0.6f).SetUpdate(true);

            summaryTarget.DOKill();
            summaryTarget.color = accentColor;
            summaryTarget.DOColor(baseSummaryColor, 0.48f).SetEase(Ease.OutQuad).SetUpdate(true);
        }

        if (statPointsText != null)
        {
            RectTransform ptsRt = statPointsText.rectTransform;
            ptsRt.DOKill();
            ptsRt.localScale = Vector3.one;
            ptsRt.DOPunchScale(Vector3.one * 0.14f, 0.22f, 5, 0.5f).SetUpdate(true);
        }

        preview?.PulseStatUpgrade(statType);
    }

    private void ResetStatFeedbackTweens()
    {
        for (int i = 0; i < statRows.Length; i++)
        {
            StatAllocationRow row = statRows[i];
            if (row == null) continue;
            if (row.flashImage != null)
            {
                row.flashImage.DOKill();
                Color fc = row.flashImage.color;
                fc.a = 0f;
                row.flashImage.color = fc;
            }
            if (row.valueText != null)
            {
                row.valueText.DOKill();
                row.valueText.rectTransform.DOKill();
                row.valueText.rectTransform.localScale = Vector3.one;
            }
            if (row.addButton != null)
            {
                RectTransform btnRt = row.addButton.GetComponent<RectTransform>();
                btnRt.DOKill();
                btnRt.localScale = Vector3.one;
            }
            if (row.labelText != null)
            {
                row.labelText.rectTransform.DOKill();
                row.labelText.rectTransform.localScale = Vector3.one;
            }
            if (row.deltaText != null)
            {
                row.deltaText.DOKill();
                row.deltaText.rectTransform.DOKill();
                row.deltaText.text = string.Empty;
                if (i < m_deltaBaseCached.Length && m_deltaBaseCached[i])
                    row.deltaText.rectTransform.anchoredPosition = m_deltaBasePositions[i];
            }
        }

        if (m_summaryBaseColors != null)
        {
            if (hp != null) { hp.DOKill(); hp.rectTransform.DOKill(); hp.rectTransform.localScale = Vector3.one; hp.color = m_summaryBaseColors[0]; }
            if (attack != null) { attack.DOKill(); attack.rectTransform.DOKill(); attack.rectTransform.localScale = Vector3.one; attack.color = m_summaryBaseColors[1]; }
            if (defense != null) { defense.DOKill(); defense.rectTransform.DOKill(); defense.rectTransform.localScale = Vector3.one; defense.color = m_summaryBaseColors[2]; }
        }
        if (statPointsText != null)
        {
            statPointsText.rectTransform.DOKill();
            statPointsText.rectTransform.localScale = Vector3.one;
        }
    }

    private void RefreshCharacterStats(int index)
    {
        var gm = GameManager.Instance;
        var data = gm != null && index >= 0 && index < gm.partyMembers.Length ? gm.partyMembers[index] : null;
        if (gm == null || data == null) return;

        int level = gm.PartyLevel;
        string expLabel = level >= GameManager.MaxPartyLevel ? "MAX" : $"XP {gm.PartyExperience}/{gm.ExperienceForNextLevel}";
        characterName.text = $"{data.playerName.ToUpperInvariant()}  <size=60%>LV. {level}   {expLabel}</size>";
        hp.text = $"{gm.GetPartyHP(index)} / {gm.GetMaxHealth(data)}";
        attack.text = gm.GetAttack(data).ToString();
        defense.text = gm.GetDefense(data).ToString();
        if (speed != null) speed.text = gm.GetSpeed(data).ToString();

        int unspent = gm.GetUnspentStatPoints(data);
        if (statPointsText != null)
        {
            statPointsText.text = $"잔여 포인트  {unspent}";
            statPointsText.color = unspent > 0 ? new Color(0.92f, 0.80f, 0.45f, 1f) : new Color(0.62f, 0.65f, 0.72f, 1f);
        }

        float critPercent = gm.GetCritChance(data) * 100f;
        for (int i = 0; i < statRows.Length && i < 4; i++)
        {
            StatAllocationRow row = statRows[i];
            if (row == null) continue;
            CharacterStatType statType = (CharacterStatType)i;
            int val = gm.GetStatValue(data, statType);
            int cost = gm.GetStatUpgradeCost(data, statType);
            float weight = data.GetStatWeight(statType);

            if (row.labelText != null)
            {
                string title = statType switch
                {
                    CharacterStatType.Vitality => "체력",
                    CharacterStatType.Power => "무력",
                    CharacterStatType.Defense => "방어력",
                    CharacterStatType.Luck => "행운",
                    _ => statType.ToString()
                };
                row.labelText.text = statType == CharacterStatType.Luck
                    ? $"{title} <size=80%><color=#9AA0B0>(×{weight:0.##} · 치명 {critPercent:0.##}%)</color></size>"
                    : $"{title} <size=80%><color=#9AA0B0>(×{weight:0.##})</color></size>";
            }
            bool maxed = val >= PlayerDataSO.MaxStatValue;
            bool canUpgrade = !maxed && unspent >= cost;
            if (row.valueText != null)
            {
                row.valueText.text = val.ToString();
                row.valueText.color = maxed
                    ? new Color(0.92f, 0.77f, 0.42f, 1f)
                    : new Color(0.95f, 0.92f, 0.86f, 1f);
            }
            if (row.addLabel != null)
            {
                row.addLabel.text = maxed ? "MAX" : "+1";
                row.addLabel.color = canUpgrade
                    ? new Color(0.95f, 0.92f, 0.86f, 1f)
                    : new Color(0.55f, 0.57f, 0.64f, 0.7f);
            }
            if (row.addButton != null)
                row.addButton.interactable = canUpgrade;
        }
    }

    private void OpenRuneWindow()
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0 || selectedIndex >= gm.partyMembers.Length) return;
        skillWindow?.Close();
        EnsureRuneLoadout();
        runeLoadout?.Open(selectedIndex, gm.partyMembers[selectedIndex]);
    }

    private void OpenSkillWindow()
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0 || selectedIndex >= gm.partyMembers.Length) return;
        runeLoadout?.Close();
        EnsureSkillWindow();
        skillWindow?.Open(selectedIndex, gm.partyMembers[selectedIndex]);
    }

    private void EnsureRuneLoadout()
    {
        if (runeLoadout == null)
        {
            Transform searchRoot = characterPanel != null && characterPanel.parent != null ? characterPanel.parent : transform.root;
            runeLoadout = searchRoot.GetComponentInChildren<FieldRuneLoadoutUI>(true);
        }
        if (runeLoadout != null && !runeLoadoutInitialized)
        {
            runeLoadoutInitialized = true;
            runeLoadout.Initialize(OnRuneLoadoutChanged, SelectCharacter, OpenSkillWindow);
        }
    }

    private void EnsureSkillWindow()
    {
        if (skillWindow == null)
        {
            Transform searchRoot = characterPanel != null && characterPanel.parent != null ? characterPanel.parent : transform.root;
            skillWindow = searchRoot.GetComponentInChildren<FieldSkillWindowUI>(true);
        }
        if (skillWindow != null && !skillWindowInitialized)
        {
            skillWindowInitialized = true;
            skillWindow.Initialize(null, SelectCharacter, OpenRuneWindow);
        }
    }

    private void OnRuneLoadoutChanged()
    {
        if (selectedIndex >= 0)
            RefreshCharacterStats(selectedIndex);
    }
}
