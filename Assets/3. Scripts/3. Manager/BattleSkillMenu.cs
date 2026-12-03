using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class BattleSkillMenu : MonoBehaviour
{
    [Serializable]
    private class Slot
    {
        public Button button;
        public TMP_Text title;
        public TMP_Text stats;
    }

    [SerializeField] private Slot[] slots;
    [SerializeField] private TMP_Text resource;
    [SerializeField] private TMP_Text pageNumber;
    [SerializeField] private Button pageButton;
    [SerializeField] private Button backButton;
    private UnitController actor;
    private Action<int> selectSkill;
    private int page;
    private int openedFrame;
    internal bool IsOpen => actor != null;

    private void Awake()
    {
        pageButton.onClick.AddListener(FlipPage);
        backButton.onClick.AddListener(Back);
        for (int i = 0; i < slots.Length; i++)
        {
            int slot = i;
            slots[i].button.onClick.AddListener(() => Select(slot));
        }
    }

    internal void Open(UnitController unit, Action<int> select)
    {
        actor = unit;
        selectSkill = select;
        page = 0;
        openedFrame = Time.frameCount;
        Refresh();
        UIPanelTransition.Show(gameObject);
    }

    internal void Close()
    {
        actor = null;
        selectSkill = null;
        UIPanelTransition.Hide(gameObject);
    }

    internal void ReadInput(Keyboard keys)
    {
        if (!IsOpen || Time.frameCount == openedFrame) return;
        if (keys.escapeKey.wasPressedThisFrame) Back();
        else if (keys.rKey.wasPressedThisFrame) FlipPage();
        else if (keys.qKey.wasPressedThisFrame) Select(0);
        else if (keys.wKey.wasPressedThisFrame) Select(1);
        else if (keys.eKey.wasPressedThisFrame) Select(2);
    }

    private void Back()
    {
        if (!IsOpen) return;
        Close();
        if (BattleCameraManager.Instance != null) BattleCameraManager.Instance.RestoreAfterSkillSelection();
        BattleUIManager.Instance.ShowPlayerActionUI(true);
    }

    private void FlipPage()
    {
        if (!IsOpen) return;
        page = (page + 1) % BattleSkill.PageCount;
        Refresh();
    }

    private void Select(int slot)
    {
        if (slots[slot].button.interactable)
            selectSkill?.Invoke(page * BattleSkill.SlotsPerPage + slot);
    }

    private void Refresh()
    {
        var gm = GameManager.Instance;
        resource.text = $"AP  {actor.currentAP} / {actor.maxAP}";
        pageNumber.text = $"{page + 1} / {BattleSkill.PageCount}";
        for (int i = 0; i < slots.Length; i++)
        {
            int index = page * BattleSkill.SlotsPerPage + i;
            var skill = gm?.GetEquippedSkill(actor.PlayerData, index);
            var slot = slots[i];
            slot.title.text = skill != null ? skill.displayName : "빈 슬롯";
            slot.button.interactable = skill != null && actor.currentAP >= skill.apCost;
            if (skill == null)
            {
                slot.stats.text = string.Empty;
                continue;
            }
            int damage = BattleDamage.Outgoing(actor, skill.damageMultiplier, DamageSource.Skill);
            string restriction = slot.button.interactable ? string.Empty : "    AP 부족";
            slot.stats.text = $"소모 AP {skill.apCost}    기본 피해 {damage}{restriction}";
        }
    }
}
