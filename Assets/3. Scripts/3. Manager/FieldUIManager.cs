using System;
using System.Collections.Generic;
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
        public Button button;
        public Image portrait;
        public TextMeshProUGUI label;
        public Graphic highlight;
    }

    [Serializable]
    private class ThumbnailSlot
    {
        public GameObject panel;
        public Image portrait;
    }

    [Serializable]
    private class RuneCard
    {
        public RuneType rune;
        public RectTransform panel;
        public TMP_Text title;
        public TMP_Text status;
        public Button equipButton;
        public TMP_Text equipLabel;
        [NonSerialized] public Vector2 slotPosition;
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

    [Header("룬과 스킬")]
    [SerializeField] private Button runeTab;
    [SerializeField] private Button skillTab;
    [SerializeField] private Graphic runeHighlight;
    [SerializeField] private Graphic skillHighlight;
    [SerializeField] private TextMeshProUGUI loadoutTitle;
    [SerializeField] private FieldSkillLoadoutUI skillLoadout;

    [Header("룬 장착")]
    [SerializeField] private RuneCard[] runeCards = Array.Empty<RuneCard>();
    [SerializeField] private RectTransform runePickupNotice;
    [SerializeField] private TMP_Text runePickupTitle;

    [Header("필드 대화")]
    [SerializeField] private FieldDialogueUI dialogue;

    private const float PartyDisplaySeconds = 5f;
    private const float RunePickupDisplaySeconds = 3.5f;
    private const float MapRefreshSeconds = 0.15f;
    private readonly Dictionary<int, RosterSlot> rosterByIndex = new();
    private Transform mapTarget;
    private PlayerInputController playerInput;
    private RenderTexture mapTexture;
    private int activeIndex = -1;
    private int selectedIndex = -1;
    private float partyVisibleUntil;
    private float runePickupVisibleUntil;
    private float nextMapRefresh;
    private float? timeScaleBeforeModal;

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
        runeTab.onClick.AddListener(() => ShowLoadoutTab(false));
        skillTab.onClick.AddListener(() => ShowLoadoutTab(true));
        foreach (var card in runeCards)
        {
            card.slotPosition = card.panel.anchoredPosition;
            card.equipButton.onClick.AddListener(() => ToggleRune(card.rune));
        }
        if (runePickupNotice != null) UIPanelTransition.HideImmediately(runePickupNotice.gameObject);
        preview.Initialize(modelImage);
        if (dialogue != null) dialogue.Initialize(ResumeFromModal);

        if (mapCamera == null || mapImage == null || mapArrow == null) return;

        mapTexture = new RenderTexture(240, 240, 16, RenderTextureFormat.ARGB32) { name = "Field minimap" };
        mapCamera.targetTexture = mapTexture;
        mapImage.texture = mapTexture;
        mapImage.enabled = true;
    }

    private void Start()
    {
        var party = FindFirstObjectByType<PartyManager>();
        if (party != null)
        {
            mapTarget = party.transform;
            playerInput = party.GetComponent<PlayerInputController>();
        }
        var gm = GameManager.Instance;
        if (gm == null) return;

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
        else if (IsCharacterPanelOpen && keyboard?.escapeKey.wasPressedThisFrame == true) CloseCharacterPanel();

        var gm = GameManager.Instance;
        bool canInteract = !IsCharacterPanelOpen && gm != null && !gm.IsTransitioningToBattle && playerInput != null;
        if (dialogue == null) return;
        dialogue.RefreshTarget(canInteract ? playerInput.transform : null);
        if (!canInteract || !interact) return;

        var target = dialogue.OpenNearbyDialogue();
        if (target == null) return;

        PauseForModal();
        if (target.RestoresPartyHP) gm.RestAtHealingObject();
        if (gm.TryAcquireRune(target.RewardRune)) ShowRunePickup(target.RewardRune);
    }

    private void ShowRunePickup(RuneType rune)
    {
        var card = Array.Find(runeCards, entry => entry.rune == rune);
        if (runePickupNotice == null || card == null) return;

        runePickupTitle.text = $"{card.title.text} 획득";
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
        if (Instance != this) return;
        Instance = null;
        if (mapCamera != null) mapCamera.targetTexture = null;
        if (mapTexture == null) return;
        mapTexture.Release();
        Destroy(mapTexture);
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
            slot.portrait.sprite = party[i].FacePortrait;
            slot.portrait.enabled = slot.portrait.sprite != null;
            slot.label.text = party[i].playerName;
            slot.button.onClick.AddListener(() => SelectCharacter(index));
            slot.button.gameObject.SetActive(true);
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
        activeName.text = party[index].playerName;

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
        UIPanelTransition.Show(characterPanel.gameObject);
        ShowLoadoutTab(false);
        SelectCharacter(index);
    }

    private void CloseCharacterPanel()
    {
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
        var data = gm.partyMembers[index];
        if (data == null || selectedIndex == index) return;
        selectedIndex = index;
        int level = gm.PartyLevel;
        characterName.text = $"{data.playerName}  <size=60%>Lv. {level}   XP {gm.PartyExperience}/{gm.ExperienceForNextLevel}</size>";
        hp.text = $"{gm.GetPartyHP(index)} / {data.MaxHealthAtLevel(level)}";
        attack.text = data.AttackAtLevel(level).ToString("0.##");
        defense.text = data.DefenseAtLevel(level).ToString("0.##");

        foreach (var entry in rosterByIndex) entry.Value.highlight.enabled = entry.Key == index;
        preview.Show(data);
        RefreshLoadout(skillHighlight.enabled);
    }

    private void ShowLoadoutTab(bool skills)
    {
        runeHighlight.enabled = !skills;
        skillHighlight.enabled = skills;
        loadoutTitle.text = skills ? "Character skills" : "Rune equipment";
        if (skillLoadout != null) skillLoadout.gameObject.SetActive(skills);
        RefreshLoadout(skills);
    }

    private void RefreshLoadout(bool skills)
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0) return;

        RefreshRuneCards(gm, showCards: !skills);
        if (skills) skillLoadout?.Show(gm.partyMembers[selectedIndex]);
    }

    private void ToggleRune(RuneType rune)
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0) return;

        gm.ToggleRune(rune, gm.partyMembers[selectedIndex]);
        RefreshRuneCards(gm, showCards: true);
    }

    private void RefreshRuneCards(GameManager gm, bool showCards)
    {
        var member = gm.partyMembers[selectedIndex];
        int visibleIndex = 0;
        foreach (var card in runeCards)
        {
            bool visible = showCards && gm.HasRune(card.rune);
            card.equipButton.interactable = visible;
            card.panel.gameObject.SetActive(visible);
            if (!visible) continue;

            card.panel.anchoredPosition = runeCards[visibleIndex++].slotPosition;
            bool equipped = gm.IsRuneEquippedBy(card.rune, member);
            card.status.text = equipped ? "장착 중" : "장착 가능";
            card.equipLabel.text = equipped ? "해제" : "장착";
        }
    }
}
