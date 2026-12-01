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
    [SerializeField] private Button modelButton;
    [SerializeField] private RosterSlot[] rosterSlots = Array.Empty<RosterSlot>();
    [SerializeField] private FieldCharacterPreview preview;
    [SerializeField] private RawImage modelImage;
    [SerializeField] private TextMeshProUGUI characterName;
    [SerializeField] private TextMeshProUGUI hp;
    [SerializeField] private TextMeshProUGUI attack;
    [SerializeField] private TextMeshProUGUI defense;

    [Header("룬과 스킬")]
    [SerializeField] private RectTransform modelClickHint;
    [SerializeField] private RectTransform loadout;
    [SerializeField] private Button runeTab;
    [SerializeField] private Button skillTab;
    [SerializeField] private Graphic runeHighlight;
    [SerializeField] private Graphic skillHighlight;
    [SerializeField] private TextMeshProUGUI loadoutTitle;
    [SerializeField] private TextMeshProUGUI loadoutMessage;

    [Header("룬 장착")]
    [SerializeField] private RuneCard[] runeCards = Array.Empty<RuneCard>();
    [SerializeField] private RectTransform runePickupNotice;
    [SerializeField] private TMP_Text runePickupTitle;
    [SerializeField] private RectTransform skillPlaceholder;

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

        partyPopup.gameObject.SetActive(false);
        characterPanel.gameObject.SetActive(false);
        closeButton.onClick.AddListener(CloseCharacterPanel);
        modelButton.onClick.AddListener(() => OpenLoadout(false));
        runeTab.onClick.AddListener(() => OpenLoadout(false));
        skillTab.onClick.AddListener(() => OpenLoadout(true));
        foreach (var card in runeCards)
            card.equipButton.onClick.AddListener(() => ToggleRune(card.rune));
        if (runePickupNotice != null) runePickupNotice.gameObject.SetActive(false);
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
            partyPopup.gameObject.SetActive(false);
        if (runePickupNotice != null && runePickupNotice.gameObject.activeSelf &&
            Time.unscaledTime >= runePickupVisibleUntil)
            runePickupNotice.gameObject.SetActive(false);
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
        if (target.RestoresPartyHP) gm.RestorePartyHP();
        if (gm.TryAcquireRune(target.RewardRune)) ShowRunePickup(target.RewardRune);
    }

    private void ShowRunePickup(RuneType rune)
    {
        var card = Array.Find(runeCards, entry => entry.rune == rune);
        if (runePickupNotice == null || card == null) return;

        runePickupTitle.text = $"{card.title.text} 획득";
        runePickupVisibleUntil = Time.unscaledTime + RunePickupDisplaySeconds;
        runePickupNotice.gameObject.SetActive(true);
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
        if (IsCharacterPanelOpen) CloseCharacterPanel();
        else if (dialogue != null && dialogue.IsOpen) dialogue.Close();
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
        partyPopup.gameObject.SetActive(!IsFieldInputBlocked);
    }

    public void ToggleCharacterPanel()
    {
        if (IsCharacterPanelOpen)
        {
            CloseCharacterPanel();
            return;
        }

        var gm = GameManager.Instance;
        if (gm == null || gm.IsTransitioningToBattle || IsFieldInputBlocked || gm.partyMembers == null) return;
        int index = activeIndex >= 0 ? activeIndex : gm.currentPartyIndex;
        if (index < 0 || index >= gm.partyMembers.Length || gm.partyMembers[index] == null) return;

        PauseForModal();
        characterPanel.gameObject.SetActive(true);
        SelectCharacter(index);
    }

    private void CloseCharacterPanel()
    {
        if (characterPanel != null) characterPanel.gameObject.SetActive(false);
        selectedIndex = -1;
        if (preview != null) preview.Clear();
        ResumeFromModal();
    }

    private void PauseForModal()
    {
        timeScaleBeforeModal = Time.timeScale;
        Time.timeScale = 0f;
        partyPopup.gameObject.SetActive(false);
    }

    private void ResumeFromModal()
    {
        if (timeScaleBeforeModal is not float timeScale) return;
        Time.timeScale = timeScale;
        timeScaleBeforeModal = null;
        if (partyPopup != null) partyPopup.gameObject.SetActive(Time.unscaledTime < partyVisibleUntil);
        nextMapRefresh = 0;
    }

    private void SelectCharacter(int index)
    {
        var gm = GameManager.Instance;
        var data = gm.partyMembers[index];
        if (data == null || selectedIndex == index) return;
        bool keepLoadoutOpen = selectedIndex >= 0 && loadout.gameObject.activeSelf;
        selectedIndex = index;
        characterName.text = data.playerName;
        hp.text = $"{gm.GetPartyHP(index)} / {data.maxHealth}";
        attack.text = data.power.ToString();
        defense.text = data.defense.ToString();

        foreach (var entry in rosterByIndex) entry.Value.highlight.enabled = entry.Key == index;
        preview.Show(data);
        loadout.gameObject.SetActive(keepLoadoutOpen);
        modelClickHint.gameObject.SetActive(!keepLoadoutOpen);
        if (keepLoadoutOpen && runeHighlight.enabled) RefreshRuneCards();
    }

    private void OpenLoadout(bool skills)
    {
        modelClickHint.gameObject.SetActive(false);
        loadout.gameObject.SetActive(true);
        runeHighlight.enabled = !skills;
        skillHighlight.enabled = skills;
        loadoutTitle.text = skills ? "Character skills" : "Rune equipment";
        loadoutMessage.text = "Learn and equip this character's skills here.";
        loadoutMessage.gameObject.SetActive(skills);
        if (skillPlaceholder != null) skillPlaceholder.gameObject.SetActive(skills);
        foreach (var card in runeCards) card.panel.gameObject.SetActive(!skills);
        if (!skills) RefreshRuneCards();
    }

    private void ToggleRune(RuneType rune)
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0) return;

        gm.ToggleRune(rune, gm.partyMembers[selectedIndex]);
        RefreshRuneCards();
    }

    private void RefreshRuneCards()
    {
        var gm = GameManager.Instance;
        if (gm == null || selectedIndex < 0) return;

        var member = gm.partyMembers[selectedIndex];
        foreach (var card in runeCards)
        {
            var wearer = gm.GetRuneWearer(card.rune);
            bool acquired = gm.HasRune(card.rune);
            bool equipped = wearer == member;
            card.equipButton.interactable = acquired;
            if (!acquired) card.status.text = "아직 획득하지 않음";
            else if (equipped) card.status.text = "장착 중";
            else if (wearer != null) card.status.text = $"{wearer.playerName} 장착 중";
            else card.status.text = "장착 가능";

            card.equipLabel.text = equipped ? "해제" : wearer != null ? "옮겨 장착" : "장착";
        }
    }
}
