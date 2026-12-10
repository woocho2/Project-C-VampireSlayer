using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RuneEquipmentWindow.prefab에 연결되어 동작하는 전용 룬 장착 창 컨트롤러.
/// </summary>
public sealed class FieldRuneLoadoutUI : MonoBehaviour
{
    [Serializable]
    private class MemberTab
    {
        public Button button = null;
        public TMP_Text label = null;
        public Image underline = null;
    }

    [Serializable]
    private class SlotWidget
    {
        public Button button = null;
        public Image radialAura = null;
        public Image icon = null;
        public TMP_Text titleText = null;
        public TMP_Text nameText = null;
        public TMP_Text effectText = null;
    }

    private sealed class RuneListRow
    {
        public RuneType rune;
        public GameObject root;
        public Button button;
        public Image fill;
        public Image border;
        public Image icon;
        public TMP_Text nameText;
        public TMP_Text effectText;
        public TMP_Text statusText;
    }

    [Header("헤더 & 캐릭터 탭")]
    [SerializeField] private TMP_Text statsSummaryText;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button switchToSkillsButton;
    [SerializeField] private MemberTab[] memberTabs = Array.Empty<MemberTab>();

    [Header("보유 룬 목록 (왼쪽)")]
    [SerializeField] private RectTransform listContent;
    [SerializeField] private GameObject rowTemplate;
    [SerializeField] private GameObject emptyNotice;

    [Header("캐릭터 룬 4슬롯 (오른쪽)")]
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private TMP_Text unlockCountText;
    [SerializeField] private Button unequipButton;
    [SerializeField] private Image unequipBorder;
    [SerializeField] private TMP_Text unequipLabel;
    [SerializeField] private SlotWidget[] slots = Array.Empty<SlotWidget>();

    [Header("룬 · 소켓 스프라이트 에셋")]
    [SerializeField] private Sprite counterRuneSprite;
    [SerializeField] private Sprite impactRuneSprite;
    [SerializeField] private Sprite shotRuneSprite;
    [SerializeField] private Sprite emptySocketSprite;
    [SerializeField] private Sprite lockedSocketSprite;

    private static readonly string[] RomanNumerals = { "I", "II", "III", "IV" };
    private static readonly Color ChampagneGold = new(0.87f, 0.75f, 0.46f, 0.94f);
    private static readonly Color CardSmokeFill = new(0.055f, 0.062f, 0.088f, 0.88f);
    private static readonly Color MutedHairline = new(0.56f, 0.60f, 0.68f, 0.34f);
    private static readonly Color CrimsonAccent = new(0.76f, 0.24f, 0.28f, 0.88f);
    private static readonly Color CreamText = new(0.95f, 0.92f, 0.86f, 1f);
    private static readonly Color SubText = new(0.72f, 0.74f, 0.80f, 0.90f);

    private readonly List<RuneListRow> m_rows = new();
    private Action m_onRunesChanged;
    private Action<int> m_onCharacterTabSelected;
    private Action m_onSwitchToSkills;
    private bool m_initialized;

    private int m_memberIndex = -1;
    private PlayerDataSO m_member;
    private RuneType m_selectedRune = RuneType.None;
    private int m_selectedSlot = -1;
    private string m_customNotice;

    public bool IsOpen => gameObject.activeSelf;

    public void Initialize(Action onRunesChanged, Action<int> onCharacterTabSelected = null, Action onSwitchToSkills = null)
    {
        m_onRunesChanged = onRunesChanged;
        m_onCharacterTabSelected = onCharacterTabSelected;
        m_onSwitchToSkills = onSwitchToSkills;
        EnsureInitialized();
        gameObject.SetActive(false);
    }

    public void Open(int memberIndex, PlayerDataSO member)
    {
        EnsureInitialized();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        SetMember(memberIndex, member);
    }

    public void Close()
    {
        m_selectedRune = RuneType.None;
        m_selectedSlot = -1;
        m_customNotice = null;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    public void Refresh()
    {
        EnsureInitialized();
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null) return;

        for (int i = 0; i < memberTabs.Length; i++)
        {
            MemberTab tab = memberTabs[i];
            if (tab?.button == null) continue;
            bool valid = gm.partyMembers != null && i < gm.partyMembers.Length && gm.partyMembers[i] != null;
            tab.button.gameObject.SetActive(valid);
            if (!valid) continue;

            bool active = i == m_memberIndex;
            if (tab.label != null)
            {
                tab.label.text = gm.partyMembers[i].playerName.ToUpperInvariant();
                tab.label.color = active ? CreamText : new Color(0.55f, 0.58f, 0.65f, 0.85f);
            }
            if (tab.underline != null) tab.underline.enabled = active;
        }

        if (statsSummaryText != null)
        {
            int idx = Mathf.Max(0, m_memberIndex);
            statsSummaryText.text =
                $"LV.{gm.PartyLevel}   ·   HP {gm.GetPartyHP(idx)}/{gm.GetMaxHealth(m_member)}   ·   " +
                $"ATK {gm.GetAttack(m_member)}   ·   SPD {gm.GetSpeed(m_member)}";
        }

        int visibleRows = 0;
        for (int i = 0; i < m_rows.Count; i++)
        {
            RuneListRow row = m_rows[i];
            bool owned = gm.HasRune(row.rune);
            row.root.SetActive(owned);
            if (!owned) continue;

            visibleRows++;
            Color accent = RuneEffects.GetAccentColor(row.rune);
            int equippedSlot = gm.GetEquippedRuneSlot(m_member, row.rune);
            bool selected = m_selectedRune == row.rune;

            if (row.icon != null) row.icon.sprite = GetRuneSprite(row.rune);
            if (row.nameText != null) row.nameText.text = RuneEffects.GetDisplayName(row.rune);
            if (row.effectText != null) row.effectText.text = RuneEffects.GetDescription(row.rune);
            if (row.statusText != null)
            {
                row.statusText.text = equippedSlot >= 0 ? $"SLOT {RomanNumerals[equippedSlot]}" : "READY";
                row.statusText.color = equippedSlot >= 0 ? accent : new Color(0.65f, 0.68f, 0.76f, 0.72f);
            }
            if (row.fill != null)
            {
                row.fill.color = selected
                    ? Color.Lerp(CardSmokeFill, ChampagneGold, 0.14f)
                    : CardSmokeFill;
            }
            if (row.border != null)
            {
                row.border.color = selected
                    ? ChampagneGold
                    : (equippedSlot >= 0 ? Color.Lerp(MutedHairline, accent, 0.52f) : MutedHairline);
            }
        }

        if (emptyNotice != null) emptyNotice.SetActive(visibleRows == 0);
        if (listContent != null) LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);

        RuneType[] equipped = gm.GetEquippedRunes(m_member);
        for (int s = 0; s < slots.Length; s++)
        {
            SlotWidget w = slots[s];
            if (w == null) continue;
            int unlockLv = gm.GetRuneSlotUnlockLevel(s);
            bool unlocked = gm.IsRuneSlotUnlocked(s);
            RuneType rune = unlocked && s < equipped.Length ? equipped[s] : RuneType.None;
            bool isSelected = m_selectedSlot == s;

            if (w.titleText != null)
            {
                w.titleText.text = unlocked
                    ? $"<color=#E0C37C>{RomanNumerals[s]}</color> · LV.{unlockLv}"
                    : $"<color=#8C7650>{RomanNumerals[s]}</color> · LV.{unlockLv}";
            }

            if (!unlocked)
            {
                if (w.icon != null) { w.icon.sprite = lockedSocketSprite; w.icon.color = Color.white; }
                if (w.nameText != null) { w.nameText.text = $"LV.{unlockLv} 해금"; w.nameText.color = new Color(0.72f, 0.64f, 0.48f, 0.92f); }
                if (w.effectText != null) w.effectText.text = string.Empty;
                if (w.radialAura != null) w.radialAura.color = isSelected ? new Color(ChampagneGold.r, ChampagneGold.g, ChampagneGold.b, 0.28f) : Color.clear;
                continue;
            }

            if (rune != RuneType.None)
            {
                Color accent = RuneEffects.GetAccentColor(rune);
                if (w.icon != null) { w.icon.sprite = GetRuneSprite(rune); w.icon.color = Color.white; }
                if (w.nameText != null) { w.nameText.text = RuneEffects.GetDisplayName(rune); w.nameText.color = CreamText; }
                if (w.effectText != null) { w.effectText.text = RuneEffects.GetDescription(rune); w.effectText.color = Color.Lerp(SubText, accent, 0.35f); }
                if (w.radialAura != null)
                {
                    Color halo = isSelected ? ChampagneGold : accent;
                    w.radialAura.color = new Color(halo.r, halo.g, halo.b, isSelected ? 0.42f : 0.24f);
                }
            }
            else
            {
                bool ready = m_selectedRune != RuneType.None;
                if (w.icon != null)
                {
                    w.icon.sprite = emptySocketSprite;
                    w.icon.color = ready ? new Color(0.95f, 0.86f, 0.62f, 0.95f) : new Color(0.80f, 0.84f, 0.92f, 0.82f);
                }
                if (w.nameText != null)
                {
                    w.nameText.text = ready ? "클릭하여 각인" : "빈 소켓";
                    w.nameText.color = ready ? ChampagneGold : new Color(0.60f, 0.64f, 0.72f, 0.85f);
                }
                if (w.effectText != null) w.effectText.text = string.Empty;
                if (w.radialAura != null)
                    w.radialAura.color = ready || isSelected ? new Color(ChampagneGold.r, ChampagneGold.g, ChampagneGold.b, 0.26f) : Color.clear;
            }
        }

        bool canUnequipSlot = m_selectedSlot >= 0 && gm.IsRuneSlotUnlocked(m_selectedSlot) && m_selectedSlot < equipped.Length && equipped[m_selectedSlot] != RuneType.None;
        bool canUnequipRune = m_selectedRune != RuneType.None && gm.IsRuneEquippedBy(m_selectedRune, m_member);
        if (unequipButton != null)
        {
            bool canUnequip = canUnequipSlot || canUnequipRune;
            unequipButton.interactable = canUnequip;
            if (unequipBorder != null) unequipBorder.color = canUnequip ? CrimsonAccent : new Color(0.45f, 0.46f, 0.52f, 0.25f);
            if (unequipLabel != null) unequipLabel.color = canUnequip ? CreamText : new Color(0.55f, 0.56f, 0.62f, 0.45f);
        }

        if (unlockCountText != null)
            unlockCountText.text = $"UNLOCKED  {gm.UnlockedRuneSlotCount} / {GameManager.MaxRuneSlots}";

        if (promptText != null)
        {
            if (!string.IsNullOrEmpty(m_customNotice))
                promptText.text = m_customNotice;
            else if (m_selectedRune != RuneType.None)
                promptText.text = $"<color=#DEC078>{RuneEffects.GetDisplayName(m_selectedRune)}</color>  ·  장착할 오른쪽 소켓을 선택하세요";
            else if (canUnequipSlot)
                promptText.text = $"SLOT {RomanNumerals[m_selectedSlot]} 선택됨  ·  다시 클릭하거나 UNEQUIP으로 해제";
            else
                promptText.text = visibleRows > 0
                    ? "왼쪽 목록에서 룬을 선택한 뒤 오른쪽 소켓에 각인하세요"
                    : "필드와 전투에서 룬을 획득하면 이곳에 나타납니다";
        }
    }

    private void EnsureInitialized()
    {
        if (m_initialized) return;
        m_initialized = true;

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (switchToSkillsButton != null) switchToSkillsButton.onClick.AddListener(() => m_onSwitchToSkills?.Invoke());
        if (unequipButton != null) unequipButton.onClick.AddListener(OnUnequipClicked);
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged += HandleDevStateChanged;

        for (int i = 0; i < memberTabs.Length; i++)
        {
            if (memberTabs[i]?.button == null) continue;
            int captured = i;
            memberTabs[i].button.onClick.AddListener(() => OnMemberTabClicked(captured));
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i]?.button == null) continue;
            int captured = i;
            slots[i].button.onClick.AddListener(() => OnSlotClicked(captured));
        }

        if (rowTemplate != null && listContent != null)
        {
            rowTemplate.SetActive(false);
            foreach (RuneType rune in RuneEffects.AllRunes)
            {
                GameObject rowGo = Instantiate(rowTemplate, listContent);
                rowGo.name = $"RuneRow_{rune}";
                RuneType captured = rune;
                Button btn = rowGo.GetComponent<Button>();
                if (btn != null) btn.onClick.AddListener(() => OnRuneClicked(captured));

                m_rows.Add(new RuneListRow
                {
                    rune = rune,
                    root = rowGo,
                    button = btn,
                    fill = rowGo.GetComponent<Image>(),
                    border = rowGo.transform.Find("Frame")?.GetComponent<Image>(),
                    icon = rowGo.transform.Find("Icon")?.GetComponent<Image>(),
                    nameText = rowGo.transform.Find("Name")?.GetComponent<TMP_Text>(),
                    effectText = rowGo.transform.Find("Effect")?.GetComponent<TMP_Text>(),
                    statusText = rowGo.transform.Find("Status")?.GetComponent<TMP_Text>()
                });
            }
        }
    }

    private void SetMember(int memberIndex, PlayerDataSO member)
    {
        if (m_member != member || m_memberIndex != memberIndex)
        {
            m_memberIndex = memberIndex;
            m_member = member;
            m_selectedRune = RuneType.None;
            m_selectedSlot = -1;
            m_customNotice = null;
        }
        Refresh();
    }

    private void OnDisable()
    {
        m_selectedRune = RuneType.None;
        m_selectedSlot = -1;
        m_customNotice = null;
    }

    private void OnMemberTabClicked(int index)
    {
        GameManager gm = GameManager.Instance;
        if (gm?.partyMembers == null || index < 0 || index >= gm.partyMembers.Length || gm.partyMembers[index] == null)
            return;
        m_onCharacterTabSelected?.Invoke(index);
        SetMember(index, gm.partyMembers[index]);
    }

    private void OnRuneClicked(RuneType rune)
    {
        m_customNotice = null;
        if (GameManager.Instance == null || !GameManager.Instance.HasRune(rune)) return;

        m_selectedSlot = -1;
        m_selectedRune = m_selectedRune == rune ? RuneType.None : rune;
        Refresh();
    }

    private void OnSlotClicked(int slot)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null) return;

        if (!gm.IsRuneSlotUnlocked(slot))
        {
            int unlockLv = gm.GetRuneSlotUnlockLevel(slot);
            m_selectedSlot = slot;
            m_customNotice = $"<color=#DEC078>파티 LV.{unlockLv}</color> 도달 시 봉인이 해제됩니다";
            Refresh();
            return;
        }

        m_customNotice = null;
        if (m_selectedRune != RuneType.None)
        {
            if (gm.TryEquipRune(m_selectedRune, m_member, slot))
            {
                m_selectedRune = RuneType.None;
                m_selectedSlot = slot;
                m_onRunesChanged?.Invoke();
            }
            Refresh();
            return;
        }

        RuneType current = gm.GetEquippedRune(m_member, slot);
        if (current != RuneType.None && m_selectedSlot == slot)
        {
            if (gm.TryUnequipRune(m_member, slot))
            {
                m_selectedSlot = -1;
                m_onRunesChanged?.Invoke();
            }
            Refresh();
            return;
        }

        m_selectedSlot = slot;
        Refresh();
    }

    private void OnUnequipClicked()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null) return;
        m_customNotice = null;

        bool changed = false;
        if (m_selectedSlot >= 0)
        {
            changed = gm.TryUnequipRune(m_member, m_selectedSlot);
            if (changed) m_selectedSlot = -1;
        }
        else if (m_selectedRune != RuneType.None)
        {
            int slot = gm.GetEquippedRuneSlot(m_member, m_selectedRune);
            if (slot >= 0) changed = gm.TryUnequipRune(m_member, slot);
        }

        if (changed) m_onRunesChanged?.Invoke();
        Refresh();
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged -= HandleDevStateChanged;
    }

    private void HandleDevStateChanged()
    {
        if (IsOpen) Refresh();
    }

    private Sprite GetRuneSprite(RuneType rune) => rune switch
    {
        RuneType.Counter => counterRuneSprite,
        RuneType.Impact => impactRuneSprite,
        RuneType.Shot => shotRuneSprite,
        _ => emptySocketSprite
    };
}
