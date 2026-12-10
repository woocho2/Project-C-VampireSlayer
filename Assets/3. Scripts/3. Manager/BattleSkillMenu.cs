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
        public Button button = null;
        public TMP_Text title = null;
        public TMP_Text stats = null;
        public Image icon = null;
        public GameObject apBadgeRoot = null;
        public TMP_Text apText = null;
    }

    [SerializeField] private Slot[] slots;
    [SerializeField] private TMP_Text resource;
    [SerializeField] private TMP_Text pageNumber;
    [SerializeField] private Button pageButton;
    [SerializeField] private Button backButton;

    [Header("스킬 아이콘 에셋")]
    [SerializeField] private Sprite meleeIconSprite;
    [SerializeField] private Sprite bleedIconSprite;
    [SerializeField] private Sprite flameBuffIconSprite;
    [SerializeField] private Sprite thunderThrustIconSprite;
    [SerializeField] private Sprite fireIconSprite;
    [SerializeField] private Sprite lightningIconSprite;
    [SerializeField] private Sprite healIconSprite;
    [SerializeField] private Sprite earthIconSprite;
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

    internal void Refresh()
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
            if (slot.icon != null)
            {
                slot.icon.sprite = GetSkillSprite(skill);
                slot.icon.enabled = skill != null && slot.icon.sprite != null;
                slot.icon.color = slot.button.interactable ? Color.white : new Color(0.55f, 0.56f, 0.62f, 0.65f);
            }
            if (slot.apBadgeRoot != null) slot.apBadgeRoot.SetActive(skill != null);
            if (slot.apText != null) slot.apText.text = skill != null ? skill.apCost.ToString() : string.Empty;

            if (skill == null)
            {
                slot.stats.text = string.Empty;
                continue;
            }
            string summary = (skill.delivery == BattleSkillDelivery.SelfBuff || skill.delivery == BattleSkillDelivery.AllyHeal)
                ? skill.GetSummaryLabel(actor.EffectivePower)
                : $"기본 피해 {BattleDamage.Outgoing(actor, skill.damageMultiplier, DamageSource.Skill)}";
            string restriction = slot.button.interactable ? string.Empty : "  ·  <color=#D96468>AP 부족</color>";
            string perfect = skill.GetPerfectBonusText();
            slot.stats.text = string.IsNullOrEmpty(perfect)
                ? $"AP {skill.apCost}  ·  {summary}{restriction}"
                : $"{summary}  ·  <color=#E0C37C>올 퍼펙트</color> {perfect}{restriction}";
        }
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
