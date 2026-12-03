using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>필드 캐릭터 창의 스킬 목록과 장착 슬롯을 표시합니다.</summary>
public sealed class FieldSkillLoadoutUI : MonoBehaviour
{
    [Serializable]
    private class Slot
    {
        public Button button;
        public TMP_Text skillName;
        public Graphic selected;
    }

    private const string KeyLabels = "QWE";

    [SerializeField] private ScrollRect skillScroll;
    [SerializeField] private Button cardTemplate;
    [SerializeField] private GameObject emptyList;
    [SerializeField] private TMP_Text slotPrompt;
    [SerializeField] private Button unequip;
    [SerializeField] private Slot[] slots;

    private readonly List<(BattleSkill skill, Button button, TMP_Text label)> cards = new();
    private PlayerDataSO member;
    private BattleSkill selectedSkill;

    private void Awake()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            int slot = i;
            slots[i].button.onClick.AddListener(() => Equip(slot));
        }
        unequip.onClick.AddListener(Unequip);
    }

    private void OnDisable() => selectedSkill = null;

    internal void Show(PlayerDataSO character)
    {
        if (member != character)
        {
            member = character;
            selectedSkill = null;
            BuildSkillCards();
        }
        Refresh();
    }

    private void BuildSkillCards()
    {
        foreach (var card in cards)
        {
            card.button.gameObject.SetActive(false);
            Destroy(card.button.gameObject);
        }
        cards.Clear();

        if (member != null && member.battleSkills != null)
        {
            foreach (var skill in member.battleSkills)
            {
                if (skill == null) continue;
                var button = Instantiate(cardTemplate, skillScroll.content);
                button.name = skill.displayName;
                button.onClick.AddListener(() => SelectSkill(skill));
                button.gameObject.SetActive(true);
                cards.Add((skill, button, button.GetComponentInChildren<TMP_Text>()));
            }
        }

        emptyList.SetActive(cards.Count == 0);
        LayoutRebuilder.ForceRebuildLayoutImmediate(skillScroll.content);
        skillScroll.verticalNormalizedPosition = 1f;
    }

    private void SelectSkill(BattleSkill skill)
    {
        if (!skill.IsUnlockedAtLevel(GameManager.Instance.PartyLevel)) return;
        selectedSkill = skill;
        Refresh();
    }

    private void Equip(int slot)
    {
        if (GameManager.Instance.TryEquipSkill(member, selectedSkill, slot)) Refresh();
    }

    private void Unequip()
    {
        if (GameManager.Instance.TryUnequipSkill(member, selectedSkill)) Refresh();
    }

    private void Refresh()
    {
        var gm = GameManager.Instance;
        if (gm == null || member == null) return;

        int selectedSlot = gm.GetEquippedSkillSlot(member, selectedSkill);
        foreach (var card in cards)
        {
            var skill = card.skill;
            bool unlocked = skill.IsUnlockedAtLevel(gm.PartyLevel);
            int slot = gm.GetEquippedSkillSlot(member, skill);
            string status = slot >= 0 ? $"{slot / BattleSkill.SlotsPerPage + 1}P {KeyLabels[slot % BattleSkill.SlotsPerPage]} 장착 중"
                : unlocked ? "장착 가능" : $"Lv. {skill.requiredLevel} 해금";
            int damage = BattleDamage.BaseDamage(member.AttackAtLevel(gm.PartyLevel), skill.damageMultiplier);
            card.button.interactable = unlocked;
            card.label.text = $"<b>{skill.displayName}</b>\n<size=85%>AP {skill.apCost}  ·  기본 피해 {damage}  ·  {status}</size>";
        }

        slotPrompt.text = selectedSkill == null ? "스킬을 선택하세요" : $"{selectedSkill.displayName} · 장착할 슬롯 선택";
        unequip.gameObject.SetActive(selectedSlot >= 0);
        for (int i = 0; i < slots.Length; i++)
        {
            var skill = gm.GetEquippedSkill(member, i);
            slots[i].skillName.text = skill != null ? skill.displayName : "비어 있음";
            slots[i].selected.enabled = i == selectedSlot;
            slots[i].button.interactable = selectedSkill != null;
        }
    }
}
