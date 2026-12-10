using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// SkillEquipmentWindow.prefab에 연결되어 동작하는 전용 스킬 별자리 & 장착 창 컨트롤러.
/// </summary>
public sealed class FieldSkillWindowUI : MonoBehaviour
{
    [Serializable]
    private class MemberTab
    {
        public Button button = null;
        public TMP_Text label = null;
        public Image underline = null;
    }

    [Serializable]
    private class PageTab
    {
        public Button button = null;
        public TMP_Text label = null;
        public Image underline = null;
    }

    [Serializable]
    private class ConstellationNode
    {
        public Button button = null;
        public Image aura = null;
        public Image frame = null;
        public Image icon = null;
        public TMP_Text levelBadge = null;
        public TMP_Text slotBadge = null;
    }

    [Serializable]
    private class EquippedCardSlot
    {
        public Button button = null;
        public Image frame = null;
        public Image icon = null;
        public TMP_Text keyLabel = null;
        public TMP_Text nameText = null;
        public TMP_Text descriptionText = null;
        public GameObject apBadgeRoot = null;
        public TMP_Text apCostText = null;
    }

    [Header("헤더 & 캐릭터 탭")]
    [SerializeField] private TMP_Text statsSummaryText;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button switchToRunesButton;
    [SerializeField] private MemberTab[] memberTabs = Array.Empty<MemberTab>();

    [Header("스킬 별자리 (왼쪽)")]
    [SerializeField] private Image characterSilhouette;
    [SerializeField] private RectTransform[] connectors = Array.Empty<RectTransform>();
    [SerializeField] private ConstellationNode[] nodes = Array.Empty<ConstellationNode>();
    [SerializeField] private Image inspectorIcon;
    [SerializeField] private TMP_Text inspectorTitleText;
    [SerializeField] private TMP_Text inspectorDescText;
    [SerializeField] private TMP_Text actionPromptText;

    [Header("장착 스킬 카드 3슬롯 × 2페이지 (오른쪽)")]
    [SerializeField] private PageTab[] pageTabs = Array.Empty<PageTab>();
    [SerializeField] private TMP_Text equippedCountText;
    [SerializeField] private Button unequipButton;
    [SerializeField] private Image unequipBorder;
    [SerializeField] private TMP_Text unequipLabel;
    [SerializeField] private EquippedCardSlot[] slotCards = Array.Empty<EquippedCardSlot>();

    [Header("스킬 · 노드 스프라이트 에셋")]
    [SerializeField] private Sprite nodeDiamondSprite;
    [SerializeField] private Sprite nodeLockedSprite;
    [SerializeField] private Sprite meleeIconSprite;
    [SerializeField] private Sprite bleedIconSprite;
    [SerializeField] private Sprite flameBuffIconSprite;
    [SerializeField] private Sprite thunderThrustIconSprite;
    [SerializeField] private Sprite fireIconSprite;
    [SerializeField] private Sprite lightningIconSprite;
    [SerializeField] private Sprite healIconSprite;
    [SerializeField] private Sprite earthIconSprite;
    [SerializeField] private Sprite davidSilhouetteSprite;
    [SerializeField] private Sprite teresSilhouetteSprite;

    private static readonly string[] KeyLabels = { "Q", "W", "E" };
    private static readonly Color ChampagneGold = new(0.87f, 0.75f, 0.46f, 0.96f);
    private static readonly Color SteelRim = new(0.58f, 0.62f, 0.72f, 0.72f);
    private static readonly Color SealedRim = new(0.35f, 0.37f, 0.43f, 0.45f);
    private static readonly Color CrimsonAccent = new(0.95f, 0.36f, 0.36f, 1f);
    private static readonly Color CreamText = new(0.95f, 0.92f, 0.86f, 1f);
    private static readonly Color SubText = new(0.72f, 0.74f, 0.80f, 0.92f);

    private readonly struct ConstellationProfile
    {
        public readonly Vector2[] Positions;
        public readonly int[] Edges;

        public ConstellationProfile(Vector2[] positions, int[] edges)
        {
            Positions = positions;
            Edges = edges;
        }
    }

    // 데이비드: 전방 돌파형 창끝 / 십자(Spearhead Cross) 별자리 (11노드)
    private static readonly ConstellationProfile DavidConstellation = new(
        new[]
        {
            new Vector2(-150f,   0f), // 0: 기사의 돌진 (Root)
            new Vector2( -40f,  88f), // 1: 예리한 칼날 (Upper)
            new Vector2( -40f, -88f), // 2: 불꽃 몸 (Lower)
            new Vector2(  72f,   0f), // 3: 전격 찌르기 (Spearhead)
            new Vector2( 185f,   0f), // 4: 선봉 극점 (Locked)
            new Vector2(-150f, 110f), // 5: 좌상 방패
            new Vector2(-150f,-110f), // 6: 좌하 방패
            new Vector2(  72f, 110f), // 7: 우상 수호
            new Vector2(  72f,-110f), // 8: 우하 수호
            new Vector2(-245f,  56f), // 9: 외곽 상단
            new Vector2(-245f, -56f)  // 10: 외곽 하단
        },
        new[]
        {
            0, 1,  0, 2,  1, 3,  2, 3,  3, 4,
            0, 5,  0, 6,  1, 7,  2, 8,
            5, 9,  6, 10, 9, 10
        }
    );

    // 테레스: 천체 원소 왕관(Elemental Crown Star) 별자리 (12노드)
    private static readonly ConstellationProfile TeresConstellation = new(
        new[]
        {
            new Vector2(   0f,-126f), // 0: 화염구 (Base Ember)
            new Vector2(-116f, -10f), // 1: 낙뢰 (Left Storm)
            new Vector2( 116f, -10f), // 2: 치유의 바람 (Right Gale)
            new Vector2(   0f, 126f), // 3: 대지의 분노 (Apex Crown)
            new Vector2(   0f, -10f), // 4: 중심 핵 (Locked Core)
            new Vector2(-116f, 102f), // 5: 좌상 별
            new Vector2( 116f, 102f), // 6: 우상 별
            new Vector2(-215f,  48f), // 7: 좌외곽 상
            new Vector2(-215f, -68f), // 8: 좌외곽 하
            new Vector2( 210f,  48f), // 9: 우외곽 상
            new Vector2( 210f, -68f), // 10: 우외곽 하
            new Vector2(   0f, -10f)  // 11: 예비(비활성)
        },
        new[]
        {
            0, 1,  0, 2,  0, 4,
            1, 4,  2, 4,  4, 3,
            1, 3,  2, 3,
            1, 5,  5, 3,  2, 6,  6, 3,
            1, 7,  1, 8,  7, 8,
            2, 9,  2, 10, 9, 10
        }
    );

    private Action m_onSkillsChanged;
    private Action<int> m_onCharacterTabSelected;
    private Action m_onSwitchToRunes;
    private bool m_initialized;

    private int m_memberIndex = -1;
    private PlayerDataSO m_member;
    private PlayerDataSO m_layoutMember;
    private BattleSkill m_selectedSkill;
    private int m_selectedSlot = -1;
    private int m_page;

    public bool IsOpen => gameObject.activeSelf;

    public void Initialize(Action onSkillsChanged, Action<int> onCharacterTabSelected = null, Action onSwitchToRunes = null)
    {
        m_onSkillsChanged = onSkillsChanged;
        m_onCharacterTabSelected = onCharacterTabSelected;
        m_onSwitchToRunes = onSwitchToRunes;
        EnsureInitialized();
        gameObject.SetActive(false);
    }

    public void Open(int memberIndex, PlayerDataSO member)
    {
        EnsureInitialized();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        m_page = 0;
        SetMember(memberIndex, member);
    }

    public void Close()
    {
        m_selectedSkill = null;
        m_selectedSlot = -1;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!IsOpen) return;
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.rKey.wasPressedThisFrame)
            SetPage((m_page + 1) % BattleSkill.PageCount);
        else if (kb.fKey.wasPressedThisFrame)
            QuickToggleSelectedSkill();
        else if (kb.qKey.wasPressedThisFrame)
            OnSlotClicked(0);
        else if (kb.wKey.wasPressedThisFrame)
            OnSlotClicked(1);
        else if (kb.eKey.wasPressedThisFrame)
            OnSlotClicked(2);
    }

    private void QuickToggleSelectedSkill()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null || m_selectedSkill == null || !gm.IsSkillUnlocked(m_selectedSkill))
            return;

        int equippedSlot = gm.GetEquippedSkillSlot(m_member, m_selectedSkill);
        if (equippedSlot >= 0)
        {
            if (gm.TryUnequipSkill(m_member, m_selectedSkill))
            {
                m_selectedSlot = -1;
                m_onSkillsChanged?.Invoke();
            }
            Refresh();
            return;
        }

        // 현재 페이지의 빈 슬롯 우선, 없으면 반대 페이지 빈 슬롯, 전부 차 있으면 현재 페이지 첫 슬롯에 장착
        int targetSlot = -1;
        for (int local = 0; local < BattleSkill.SlotsPerPage; local++)
        {
            int s = m_page * BattleSkill.SlotsPerPage + local;
            if (gm.GetEquippedSkill(m_member, s) == null) { targetSlot = s; break; }
        }
        if (targetSlot < 0)
        {
            for (int s = 0; s < BattleSkill.SlotCount; s++)
            {
                if (gm.GetEquippedSkill(m_member, s) == null) { targetSlot = s; break; }
            }
        }
        if (targetSlot < 0)
            targetSlot = m_selectedSlot >= 0 ? m_selectedSlot : m_page * BattleSkill.SlotsPerPage;

        if (gm.TryEquipSkill(m_member, m_selectedSkill, targetSlot))
        {
            m_page = targetSlot / BattleSkill.SlotsPerPage;
            m_selectedSlot = targetSlot;
            m_onSkillsChanged?.Invoke();
        }
        Refresh();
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

        if (characterSilhouette != null)
        {
            bool isTeres = !string.IsNullOrEmpty(m_member.playerName)
                && m_member.playerName.IndexOf("Teres", StringComparison.OrdinalIgnoreCase) >= 0;
            Sprite customBust = isTeres ? teresSilhouetteSprite : davidSilhouetteSprite;
            characterSilhouette.sprite = customBust != null ? customBust : m_member.FacePortrait;
            characterSilhouette.enabled = characterSilhouette.sprite != null;
            characterSilhouette.color = customBust != null ? new Color(1f, 1f, 1f, 0.34f) : new Color(1f, 1f, 1f, 0.16f);
        }

        if (statsSummaryText != null)
        {
            int idx = Mathf.Max(0, m_memberIndex);
            statsSummaryText.text =
                $"LV.{gm.PartyLevel}   ·   HP {gm.GetPartyHP(idx)}/{gm.GetMaxHealth(m_member)}   ·   " +
                $"ATK {gm.GetAttack(m_member)}   ·   SPD {gm.GetSpeed(m_member)}";
        }

        for (int i = 0; i < pageTabs.Length; i++)
        {
            PageTab pt = pageTabs[i];
            if (pt == null) continue;
            bool active = i == m_page;
            if (pt.label != null)
                pt.label.color = active ? ChampagneGold : new Color(0.58f, 0.62f, 0.70f, 0.85f);
            if (pt.underline != null) pt.underline.enabled = active;
        }

        var skillList = m_member.battleSkills;
        int skillCount = skillList != null ? skillList.Count : 0;
        if (m_selectedSkill == null && skillCount > 0)
            m_selectedSkill = skillList[0];

        ConstellationProfile profile = ApplyConstellationLayout(m_member, gm, skillList);

        // 별자리 노드 갱신
        for (int i = 0; i < nodes.Length; i++)
        {
            ConstellationNode node = nodes[i];
            if (node == null) continue;
            bool inProfile = i < profile.Positions.Length && !(profile.Positions == TeresConstellation.Positions && i == 11 && skillCount <= 11);
            if (node.button != null) node.button.gameObject.SetActive(inProfile);
            if (!inProfile) continue;

            BattleSkill skill = i < skillCount ? skillList[i] : null;
            if (skill == null)
            {
                if (node.button != null) node.button.transform.localScale = Vector3.one;
                if (node.frame != null) { node.frame.sprite = nodeLockedSprite; node.frame.color = new Color(0.55f, 0.57f, 0.65f, 0.65f); }
                if (node.icon != null) node.icon.enabled = false;
                if (node.levelBadge != null) node.levelBadge.text = string.Empty;
                if (node.slotBadge != null) node.slotBadge.text = string.Empty;
                if (node.aura != null) node.aura.color = Color.clear;
                if (node.button != null) node.button.interactable = false;
                continue;
            }

            if (node.button != null) node.button.interactable = true;
            bool unlocked = gm.IsSkillUnlocked(skill);
            int equippedSlot = gm.GetEquippedSkillSlot(m_member, skill);
            bool selected = ReferenceEquals(m_selectedSkill, skill);

            if (node.button != null)
                node.button.transform.localScale = selected ? Vector3.one * 1.13f : Vector3.one;

            if (node.frame != null)
            {
                node.frame.sprite = nodeDiamondSprite;
                node.frame.color = selected ? ChampagneGold
                    : unlocked ? (equippedSlot >= 0 ? new Color(0.88f, 0.85f, 0.74f, 0.96f) : SteelRim)
                    : SealedRim;
            }
            if (node.icon != null)
            {
                node.icon.sprite = GetSkillSprite(skill);
                node.icon.enabled = node.icon.sprite != null;
                node.icon.color = unlocked ? Color.white : new Color(0.32f, 0.34f, 0.40f, 0.24f);
            }
            if (node.levelBadge != null)
            {
                node.levelBadge.text = unlocked ? string.Empty : skill.requiredLevel.ToString();
                node.levelBadge.color = CrimsonAccent;
            }
            if (node.slotBadge != null)
            {
                node.slotBadge.text = equippedSlot >= 0
                    ? $"{equippedSlot / BattleSkill.SlotsPerPage + 1}P·{KeyLabels[equippedSlot % BattleSkill.SlotsPerPage]}"
                    : string.Empty;
                node.slotBadge.color = ChampagneGold;
            }
            if (node.aura != null)
            {
                node.aura.color = selected
                    ? new Color(ChampagneGold.r, ChampagneGold.g, ChampagneGold.b, 0.50f)
                    : (equippedSlot >= 0 ? new Color(ChampagneGold.r, ChampagneGold.g, ChampagneGold.b, 0.22f) : Color.clear);
            }
        }

        // 오른쪽 3장 장착 카드 (현재 페이지 1P or 2P)
        float power = gm.GetAttack(m_member);
        int totalEquipped = 0;
        for (int s = 0; s < BattleSkill.SlotCount; s++)
            if (gm.GetEquippedSkill(m_member, s) != null) totalEquipped++;

        if (equippedCountText != null)
            equippedCountText.text = $"EQUIPPED  {totalEquipped} / {BattleSkill.SlotCount}";

        for (int local = 0; local < slotCards.Length && local < BattleSkill.SlotsPerPage; local++)
        {
            EquippedCardSlot card = slotCards[local];
            if (card == null) continue;

            int globalSlot = m_page * BattleSkill.SlotsPerPage + local;
            BattleSkill equipped = gm.GetEquippedSkill(m_member, globalSlot);
            bool isSelectedSlot = m_selectedSlot == globalSlot;
            bool canAssignHere = m_selectedSkill != null && gm.IsSkillUnlocked(m_selectedSkill);

            if (card.keyLabel != null)
                card.keyLabel.text = $"{m_page + 1}P · {KeyLabels[local]}";

            if (card.frame != null)
            {
                card.frame.color = isSelectedSlot ? ChampagneGold
                    : canAssignHere ? new Color(0.82f, 0.72f, 0.48f, 0.72f)
                    : SteelRim;
            }

            if (equipped != null)
            {
                if (card.icon != null)
                {
                    card.icon.sprite = GetSkillSprite(equipped);
                    card.icon.enabled = card.icon.sprite != null;
                    card.icon.color = Color.white;
                }
                if (card.nameText != null)
                {
                    card.nameText.text = equipped.displayName;
                    card.nameText.color = CreamText;
                }
                if (card.descriptionText != null)
                {
                    card.descriptionText.text = equipped.GetDetailedDescription(power);
                    card.descriptionText.color = SubText;
                }
                if (card.apBadgeRoot != null) card.apBadgeRoot.SetActive(true);
                if (card.apCostText != null) card.apCostText.text = equipped.apCost.ToString();
            }
            else
            {
                if (card.icon != null) card.icon.enabled = false;
                if (card.nameText != null)
                {
                    card.nameText.text = canAssignHere ? "클릭하여 장착" : "빈 슬롯";
                    card.nameText.color = canAssignHere ? ChampagneGold : new Color(0.55f, 0.58f, 0.66f, 0.85f);
                }
                if (card.descriptionText != null)
                {
                    card.descriptionText.text = canAssignHere
                        ? $"{m_selectedSkill.displayName}을(를) {m_page + 1}P {KeyLabels[local]} 슬롯에 배치합니다."
                        : "왼쪽 별자리에서 스킬을 선택한 뒤 슬롯을 클릭해 장착하세요.";
                    card.descriptionText.color = new Color(0.56f, 0.59f, 0.67f, 0.82f);
                }
                if (card.apBadgeRoot != null) card.apBadgeRoot.SetActive(false);
            }
        }

        // 하단 인스펙터 & 안내
        BattleSkill inspSkill = m_selectedSkill;
        bool inspUnlocked = inspSkill != null && gm.IsSkillUnlocked(inspSkill);
        if (inspectorIcon != null)
        {
            inspectorIcon.sprite = inspSkill != null ? GetSkillSprite(inspSkill) : null;
            inspectorIcon.enabled = inspectorIcon.sprite != null;
        }
        if (inspectorTitleText != null)
        {
            inspectorTitleText.text = inspSkill != null
                ? $"{inspSkill.displayName}   <size=72%><color=#8FB5FF>AP {inspSkill.apCost}</color>  ·  {(inspUnlocked ? $"LV.{inspSkill.requiredLevel}" : $"<color=#D96468>LV.{inspSkill.requiredLevel} 필요</color>")}</size>"
                : "스킬을 선택하세요";
        }
        if (inspectorDescText != null)
            inspectorDescText.text = inspSkill != null ? inspSkill.GetDetailedDescription(power) : string.Empty;

        int equippedSlotOfSelected = inspSkill != null ? gm.GetEquippedSkillSlot(m_member, inspSkill) : -1;
        bool canUnequipSlot = m_selectedSlot >= 0 && gm.GetEquippedSkill(m_member, m_selectedSlot) != null;
        bool canUnequipSelected = inspSkill != null && equippedSlotOfSelected >= 0;
        bool canUnequip = canUnequipSlot || canUnequipSelected;

        if (unequipButton != null)
        {
            unequipButton.interactable = canUnequip;
            if (unequipBorder != null) unequipBorder.color = canUnequip ? CrimsonAccent : new Color(0.45f, 0.46f, 0.52f, 0.25f);
            if (unequipLabel != null) unequipLabel.color = canUnequip ? CreamText : new Color(0.55f, 0.56f, 0.62f, 0.45f);
        }

        if (actionPromptText != null)
        {
            if (inspSkill != null && !inspUnlocked)
                actionPromptText.text = $"파티 <color=#E0C37C>LV.{inspSkill.requiredLevel}</color> 도달 시 해금됩니다";
            else if (inspSkill != null && equippedSlotOfSelected >= 0)
                actionPromptText.text = "[F] 장착 해제   ·   슬롯 클릭 / Q·W·E 이동   ·   [R] 페이지";
            else if (inspSkill != null)
                actionPromptText.text = "[F] 빈 슬롯에 빠른 장착   ·   슬롯 클릭 / Q·W·E 배치   ·   [R] 페이지";
            else
                actionPromptText.text = "별자리 노드를 클릭해 스킬 상세와 장착 상태를 확인하세요";
        }
    }

    private void EnsureInitialized()
    {
        if (m_initialized) return;
        m_initialized = true;

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (switchToRunesButton != null) switchToRunesButton.onClick.AddListener(() => m_onSwitchToRunes?.Invoke());
        if (unequipButton != null) unequipButton.onClick.AddListener(OnUnequipClicked);
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged += HandleDevStateChanged;

        for (int i = 0; i < memberTabs.Length; i++)
        {
            if (memberTabs[i]?.button == null) continue;
            int captured = i;
            memberTabs[i].button.onClick.AddListener(() => OnMemberTabClicked(captured));
        }

        for (int i = 0; i < pageTabs.Length; i++)
        {
            if (pageTabs[i]?.button == null) continue;
            int captured = i;
            pageTabs[i].button.onClick.AddListener(() => SetPage(captured));
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i]?.button == null) continue;
            int captured = i;
            nodes[i].button.onClick.AddListener(() => OnNodeClicked(captured));
        }

        for (int i = 0; i < slotCards.Length; i++)
        {
            if (slotCards[i]?.button == null) continue;
            int captured = i;
            slotCards[i].button.onClick.AddListener(() => OnSlotClicked(captured));
        }
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.DevStateChanged -= HandleDevStateChanged;
    }

    private void HandleDevStateChanged()
    {
        if (IsOpen) Refresh();
    }

    private void SetMember(int memberIndex, PlayerDataSO member)
    {
        if (m_member != member || m_memberIndex != memberIndex)
        {
            m_memberIndex = memberIndex;
            m_member = member;
            m_selectedSkill = m_member?.battleSkills is { Count: > 0 } ? m_member.battleSkills[0] : null;
            m_selectedSlot = -1;
        }
        Refresh();
    }

    private void SetPage(int page)
    {
        m_page = Mathf.Clamp(page, 0, BattleSkill.PageCount - 1);
        Refresh();
    }

    private void OnMemberTabClicked(int index)
    {
        GameManager gm = GameManager.Instance;
        if (gm?.partyMembers == null || index < 0 || index >= gm.partyMembers.Length || gm.partyMembers[index] == null)
            return;
        m_onCharacterTabSelected?.Invoke(index);
        SetMember(index, gm.partyMembers[index]);
    }

    private void OnNodeClicked(int nodeIndex)
    {
        if (m_member?.battleSkills == null || nodeIndex < 0 || nodeIndex >= m_member.battleSkills.Count) return;
        m_selectedSkill = m_member.battleSkills[nodeIndex];
        m_selectedSlot = -1;
        Refresh();
    }

    private void OnSlotClicked(int localSlot)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null || localSlot < 0 || localSlot >= BattleSkill.SlotsPerPage) return;

        int globalSlot = m_page * BattleSkill.SlotsPerPage + localSlot;
        if (m_selectedSkill != null && gm.IsSkillUnlocked(m_selectedSkill))
        {
            if (gm.TryEquipSkill(m_member, m_selectedSkill, globalSlot))
            {
                m_selectedSlot = globalSlot;
                m_onSkillsChanged?.Invoke();
            }
            Refresh();
            return;
        }

        BattleSkill existing = gm.GetEquippedSkill(m_member, globalSlot);
        if (existing != null && m_selectedSlot == globalSlot)
        {
            if (gm.TryUnequipSkill(m_member, existing))
            {
                m_selectedSlot = -1;
                m_onSkillsChanged?.Invoke();
            }
            Refresh();
            return;
        }

        m_selectedSlot = globalSlot;
        Refresh();
    }

    private void OnUnequipClicked()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || m_member == null) return;

        bool changed = false;
        if (m_selectedSlot >= 0)
        {
            BattleSkill atSlot = gm.GetEquippedSkill(m_member, m_selectedSlot);
            if (atSlot != null && gm.TryUnequipSkill(m_member, atSlot))
            {
                m_selectedSlot = -1;
                changed = true;
            }
        }
        else if (m_selectedSkill != null && gm.GetEquippedSkillSlot(m_member, m_selectedSkill) >= 0)
        {
            changed = gm.TryUnequipSkill(m_member, m_selectedSkill);
        }

        if (changed) m_onSkillsChanged?.Invoke();
        Refresh();
    }

    private ConstellationProfile ApplyConstellationLayout(
        PlayerDataSO member, GameManager gm, System.Collections.Generic.List<BattleSkill> skillList)
    {
        bool isTeres = member != null && !string.IsNullOrEmpty(member.playerName)
            && member.playerName.IndexOf("Teres", StringComparison.OrdinalIgnoreCase) >= 0;
        ConstellationProfile profile = isTeres ? TeresConstellation : DavidConstellation;

        bool geometryDirty = m_layoutMember != member;
        if (geometryDirty)
        {
            m_layoutMember = member;
            for (int i = 0; i < nodes.Length && i < profile.Positions.Length; i++)
            {
                if (nodes[i]?.button != null && nodes[i].button.transform is RectTransform rt)
                    rt.anchoredPosition = profile.Positions[i];
            }
        }

        int skillCount = skillList != null ? skillList.Count : 0;
        Color goldLit = new(0.87f, 0.75f, 0.46f, 0.90f);
        Color lockedSteel = new(0.45f, 0.50f, 0.60f, 0.30f);

        int edgeCount = profile.Edges.Length / 2;
        for (int e = 0; e < connectors.Length; e++)
        {
            RectTransform line = connectors[e];
            if (line == null) continue;
            if (e >= edgeCount)
            {
                if (line.gameObject.activeSelf) line.gameObject.SetActive(false);
                continue;
            }

            int aIdx = profile.Edges[e * 2];
            int bIdx = profile.Edges[e * 2 + 1];
            if (aIdx >= profile.Positions.Length || bIdx >= profile.Positions.Length)
            {
                if (line.gameObject.activeSelf) line.gameObject.SetActive(false);
                continue;
            }

            if (geometryDirty)
            {
                Vector2 a = profile.Positions[aIdx];
                Vector2 b = profile.Positions[bIdx];
                Vector2 delta = b - a;
                float dist = delta.magnitude;
                float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                line.gameObject.SetActive(true);
                line.anchoredPosition = (a + b) * 0.5f;
                line.sizeDelta = new Vector2(Mathf.Max(4f, dist), 2.5f);
                line.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            bool aUnlocked = aIdx < skillCount && gm != null && gm.IsSkillUnlocked(skillList[aIdx]);
            bool bUnlocked = bIdx < skillCount && gm != null && gm.IsSkillUnlocked(skillList[bIdx]);
            if (line.TryGetComponent<Image>(out Image lineImg))
                lineImg.color = (aUnlocked && bUnlocked) ? goldLit : lockedSteel;
        }

        return profile;
    }

    private Sprite GetSkillSprite(BattleSkill skill)
    {
        if (skill == null) return null;
        if (skill.shockedDamageMultiplier > 0f)
            return thunderThrustIconSprite != null ? thunderThrustIconSprite : lightningIconSprite;
        if (skill.applyBleedOnPerfect)
            return bleedIconSprite != null ? bleedIconSprite : meleeIconSprite;

        return skill.delivery switch
        {
            BattleSkillDelivery.SelfBuff => flameBuffIconSprite != null ? flameBuffIconSprite : fireIconSprite,
            BattleSkillDelivery.Fireball => fireIconSprite,
            BattleSkillDelivery.Lightning => lightningIconSprite,
            BattleSkillDelivery.AllyHeal => healIconSprite,
            BattleSkillDelivery.EarthFury => earthIconSprite,
            _ => meleeIconSprite
        };
    }
}
