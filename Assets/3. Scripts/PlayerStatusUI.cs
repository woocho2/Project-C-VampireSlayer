using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class StatusBadgeSlot
{
    public GameObject root = null;
    public Image border = null;
    public Image icon = null;
    public TMP_Text turnsText = null;
}

public static class StatusBadgeUtility
{
    private static readonly Color BuffGold = new Color(0.90f, 0.76f, 0.45f, 0.95f);
    private static readonly Color RegenTeal = new Color(0.42f, 0.88f, 0.66f, 0.95f);
    private static readonly Color BurnFlame = new Color(1.00f, 0.48f, 0.30f, 0.95f);
    private static readonly Color BleedCrimson = new Color(0.91f, 0.29f, 0.37f, 0.95f);
    private static readonly Color ShockAzure = new Color(0.36f, 0.78f, 1.00f, 0.95f);
    private static readonly Color ConfusionViolet = new Color(0.78f, 0.56f, 1.00f, 0.95f);

    public static void Refresh(
        GameObject barRoot,
        StatusBadgeSlot[] slots,
        UnitController unit,
        Sprite attackBuffSprite,
        Sprite regenSprite,
        Sprite burnSprite,
        Sprite bleedSprite,
        Sprite shockSprite,
        Sprite confusionSprite)
    {
        if (slots == null || slots.Length == 0) return;

        int idx = 0;
        if (unit != null && unit.currentHP > 0)
        {
            Push(slots, ref idx, unit.AttackBuffTurns, attackBuffSprite, BuffGold);
            Push(slots, ref idx, unit.RegenTurns, regenSprite, RegenTeal);
            Push(slots, ref idx, unit.BurnTurns, burnSprite, BurnFlame);
            Push(slots, ref idx, unit.BleedTurns, bleedSprite, BleedCrimson);
            Push(slots, ref idx, unit.ShockTurns, shockSprite, ShockAzure);
            Push(slots, ref idx, unit.ConfusionTurns, confusionSprite, ConfusionViolet);
        }

        for (int i = idx; i < slots.Length; i++)
        {
            if (slots[i]?.root != null)
                slots[i].root.SetActive(false);
        }

        if (barRoot != null)
            barRoot.SetActive(idx > 0);
    }

    private static void Push(StatusBadgeSlot[] slots, ref int index, int turns, Sprite sprite, Color accent)
    {
        if (turns <= 0 || index >= slots.Length) return;
        StatusBadgeSlot badge = slots[index++];
        if (badge == null || badge.root == null) return;

        badge.root.SetActive(true);
        if (badge.border != null) badge.border.color = accent;
        if (badge.icon != null)
        {
            badge.icon.sprite = sprite;
            badge.icon.enabled = sprite != null;
            badge.icon.color = Color.white;
        }
        if (badge.turnsText != null)
            badge.turnsText.text = turns.ToString();
    }
}

/// <summary>
/// 전투 화면 하단의 아군 상태창 한 칸 (초상화, 이름, HP 바, AP 바).
/// BattleManager가 전투 시작 때 아군 유닛과 연결(UnitController.LinkUI)하고, 이후 값이 바뀔 때마다 갱신됩니다.
/// </summary>
public class PlayerStatusUI : MonoBehaviour
{
    [Header("UI 연결")]
    public Image portraitImage;
    public Slider hpSlider;
    public Slider apSlider;
    public TextMeshProUGUI txt_Name;
    [SerializeField] private TextMeshProUGUI hpValue;
    [SerializeField] private TextMeshProUGUI apValue;
    [SerializeField] private TextMeshProUGUI statusText;
    [SerializeField] private GameObject statusBarRoot;
    [SerializeField] private StatusBadgeSlot[] statusBadges = System.Array.Empty<StatusBadgeSlot>();
    [SerializeField] private Sprite statusBurnSprite;
    [SerializeField] private Sprite statusBleedSprite;
    [SerializeField] private Sprite statusShockSprite;
    [SerializeField] private Sprite statusConfusionSprite;
    [SerializeField] private Sprite statusAttackBuffSprite;
    [SerializeField] private Sprite statusRegenSprite;

    private GameObject m_statusContainer;

    /// <summary>유닛이 전투에 배치될 때 한 번 호출되어 기본값을 채우고 상태창을 켭니다.</summary>
    public void SetupUI(Sprite portrait, int maxHP, int currentHP, int maxAP, int currentAP, string name)
    {
        if (portraitImage != null) portraitImage.sprite = portrait;
        if (txt_Name != null) txt_Name.text = (name ?? string.Empty).ToUpperInvariant();

        if (hpSlider != null)
        {
            hpSlider.maxValue = maxHP;
            UpdateHP(currentHP);
        }

        if (apSlider != null)
        {
            apSlider.maxValue = maxAP;
            UpdateAP(currentAP);
        }

        gameObject.SetActive(true);
    }

    public void UpdateHP(int currentHP)
    {
        if (hpSlider == null) return;
        hpSlider.value = currentHP;
        if (hpValue != null) hpValue.SetText("{0:0} / {1:0}", hpSlider.value, hpSlider.maxValue);
    }

    public void UpdateAP(int currentAP)
    {
        if (apSlider == null) return;
        apSlider.value = currentAP;
        if (apValue != null) apValue.SetText("{0:0} / {1:0}", apSlider.value, apSlider.maxValue);
    }

    public void UpdateStatuses(UnitController unit)
    {
        if (statusBadges != null && statusBadges.Length > 0)
        {
            if (m_statusContainer != null) m_statusContainer.SetActive(false);
            StatusBadgeUtility.Refresh(
                statusBarRoot, statusBadges, unit,
                statusAttackBuffSprite, statusRegenSprite, statusBurnSprite,
                statusBleedSprite, statusShockSprite, statusConfusionSprite);
            return;
        }

        string statusSummary = unit != null && unit.currentHP > 0 ? unit.FormatStatusTags() : string.Empty;
        bool hasStatus = !string.IsNullOrEmpty(statusSummary);
        if (hasStatus && statusText == null)
            CreateRuntimeStatusStrip();

        if (m_statusContainer != null)
            m_statusContainer.SetActive(hasStatus);
        else if (statusText != null)
            statusText.gameObject.SetActive(hasStatus);

        if (hasStatus && statusText != null)
            statusText.text = statusSummary;
    }

    private void CreateRuntimeStatusStrip()
    {
        var holder = new GameObject("Status Strip", typeof(RectTransform), typeof(Image));
        holder.transform.SetParent(transform, false);
        RectTransform rt = (RectTransform)holder.transform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 4f);
        rt.sizeDelta = new Vector2(0f, 22f);

        Image bg = holder.GetComponent<Image>();
        bg.color = new Color(0.045f, 0.052f, 0.075f, 0.88f);
        bg.raycastTarget = false;

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(holder.transform, false);
        RectTransform trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(6f, 0f);
        trt.offsetMax = new Vector2(-6f, 0f);

        statusText = txtGo.GetComponent<TextMeshProUGUI>();
        if (txt_Name != null) statusText.font = txt_Name.font;
        statusText.fontSize = 12f;
        statusText.fontStyle = FontStyles.Bold;
        statusText.alignment = TextAlignmentOptions.Center;
        statusText.raycastTarget = false;
        m_statusContainer = holder;
    }
}
