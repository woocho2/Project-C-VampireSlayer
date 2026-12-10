using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// BattleScene Canvas에 배치된 전투 아이템(포션) 선택창을 제어합니다.
/// 포션을 고르면 창을 닫고 필드 3D 대상 선택 단계로 넘깁니다.
/// </summary>
public class BattleItemMenu : MonoBehaviour
{
    private sealed class EntryWidget
    {
        public GameObject root;
        public Button button;
        public Image fill;
        public Image border;
        public Image icon;
        public TMP_Text titleText;
        public TMP_Text detailText;
        public TMP_Text rightText;
    }

    [Header("패널 & 텍스트")]
    [SerializeField] private TMP_Text headerTitle;
    [SerializeField] private TMP_Text headerSubtitle;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private Button cancelButton;
    [SerializeField] private TMP_Text cancelLabel;
    [SerializeField] private Transform entriesContainer;
    [SerializeField] private GameObject entryTemplate;

    [Header("포션 스프라이트 에셋")]
    [SerializeField] private Sprite healPotionSprite;
    [SerializeField] private Sprite revivePotionSprite;
    [SerializeField] private Sprite manaPotionSprite;

    private static readonly Color ChampagneGold = new(0.87f, 0.75f, 0.46f, 0.94f);
    private static readonly Color BrushedSilver = new(0.68f, 0.73f, 0.82f, 0.56f);
    private static readonly Color CardSmokeFill = new(0.055f, 0.062f, 0.088f, 0.88f);
    private static readonly Color CreamText = new(0.95f, 0.92f, 0.86f, 1f);

    private readonly List<EntryWidget> m_entries = new();
    private readonly List<Action> m_activeHotkeys = new();
    private bool m_initialized;
    private int m_openedFrame = -1;

    private Action<BattleItemType> m_onPickItem;
    private Action m_onCancel;

    public bool IsOpen => gameObject.activeSelf;

    public void OpenItems(Action<BattleItemType> onPickItem, Action onCancel)
    {
        EnsureInitialized();
        m_onPickItem = onPickItem;
        m_onCancel = onCancel;
        ShowItemList();
    }

    public void Close()
    {
        m_activeHotkeys.Clear();
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    public void ReadInput(Keyboard kb)
    {
        if (!IsOpen || kb == null || Time.frameCount == m_openedFrame) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            HandleCancelPressed();
            return;
        }

        int slotIndex = -1;
        if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) slotIndex = 0;
        else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) slotIndex = 1;
        else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) slotIndex = 2;

        if (slotIndex >= 0 && slotIndex < m_activeHotkeys.Count)
            m_activeHotkeys[slotIndex]?.Invoke();
    }

    private void EnsureInitialized()
    {
        if (m_initialized) return;
        m_initialized = true;
        if (cancelButton != null) cancelButton.onClick.AddListener(HandleCancelPressed);
        if (entryTemplate != null) entryTemplate.SetActive(false);
    }

    private void ShowItemList()
    {
        m_openedFrame = Time.frameCount;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();

        if (headerTitle != null) headerTitle.text = "ITEMS";
        if (headerSubtitle != null) headerSubtitle.text = "포션을 고른 뒤 필드의 대상을 지정하세요 (사용 즉시 턴 종료)";
        if (hintText != null) hintText.text = "[1-3] SELECT   ·   [ESC] BACK";
        if (cancelLabel != null) cancelLabel.text = "BACK";

        var gm = GameManager.Instance;
        var party = BattleManager.Instance != null ? BattleManager.Instance.PlayerUnits : null;
        BattleItemType[] types = BattleItemCatalog.AllTypes;
        EnsureEntryCount(types.Length);
        m_activeHotkeys.Clear();

        for (int i = 0; i < m_entries.Count; i++)
        {
            EntryWidget w = m_entries[i];
            if (i >= types.Length)
            {
                w.root.SetActive(false);
                continue;
            }

            BattleItemType type = types[i];
            int count = gm != null ? gm.GetItemCount(type) : 0;
            bool needDead = BattleItemCatalog.TargetsDeadAlly(type);
            bool hasValidTarget = HasValidAlly(party, needDead);
            bool usable = count > 0 && hasValidTarget;
            Color accent = BattleItemCatalog.GetAccentColor(type);

            w.root.SetActive(true);
            if (w.icon != null)
            {
                w.icon.gameObject.SetActive(true);
                w.icon.sprite = GetPotionSprite(type);
                w.icon.color = usable ? Color.white : new Color(0.55f, 0.56f, 0.62f, 0.45f);
            }
            if (w.fill != null) w.fill.color = usable ? CardSmokeFill : new Color(0.03f, 0.035f, 0.05f, 0.65f);
            if (w.border != null) w.border.color = usable ? Color.Lerp(BrushedSilver, accent, 0.45f) : new Color(0.4f, 0.42f, 0.48f, 0.22f);

            if (w.titleText != null)
            {
                w.titleText.text = $"[{i + 1}]  {BattleItemCatalog.GetDisplayName(type)}";
                w.titleText.color = usable ? CreamText : new Color(0.52f, 0.54f, 0.60f, 0.75f);
            }
            if (w.detailText != null)
            {
                w.detailText.text = BattleItemCatalog.GetDescription(type);
                w.detailText.color = usable ? new Color(0.75f, 0.77f, 0.83f, 0.95f) : new Color(0.46f, 0.48f, 0.54f, 0.65f);
            }
            if (w.rightText != null)
            {
                w.rightText.text = count <= 0 ? "x0" : (hasValidTarget ? $"x{count}" : $"x{count}\n<size=70%>NO TARGET</size>");
                w.rightText.color = usable ? ChampagneGold : new Color(0.65f, 0.40f, 0.42f, 0.75f);
            }

            if (w.button != null)
            {
                w.button.onClick.RemoveAllListeners();
                w.button.interactable = usable;
                if (usable)
                {
                    BattleItemType captured = type;
                    Action invoke = () =>
                    {
                        Close();
                        m_onPickItem?.Invoke(captured);
                    };
                    w.button.onClick.AddListener(() => invoke());
                    m_activeHotkeys.Add(invoke);
                }
                else m_activeHotkeys.Add(null);
            }
        }
    }

    private void HandleCancelPressed()
    {
        Close();
        m_onCancel?.Invoke();
    }

    private void EnsureEntryCount(int needed)
    {
        if (entryTemplate == null || entriesContainer == null) return;
        while (m_entries.Count < needed)
        {
            GameObject row = Instantiate(entryTemplate, entriesContainer);
            row.name = $"Entry_{m_entries.Count}";
            m_entries.Add(new EntryWidget
            {
                root = row,
                button = row.GetComponent<Button>(),
                fill = row.GetComponent<Image>(),
                border = row.transform.Find("Frame")?.GetComponent<Image>(),
                icon = row.transform.Find("Icon")?.GetComponent<Image>(),
                titleText = row.transform.Find("Title")?.GetComponent<TMP_Text>(),
                detailText = row.transform.Find("Detail")?.GetComponent<TMP_Text>(),
                rightText = row.transform.Find("Right")?.GetComponent<TMP_Text>()
            });
        }
    }

    private static bool HasValidAlly(List<UnitController> party, bool targetDead)
    {
        if (party == null) return false;
        for (int i = 0; i < party.Count; i++)
        {
            UnitController ally = party[i];
            if (ally != null && targetDead == (ally.currentHP <= 0)) return true;
        }
        return false;
    }

    private Sprite GetPotionSprite(BattleItemType type) => type switch
    {
        BattleItemType.HealPotion => healPotionSprite,
        BattleItemType.RevivePotion => revivePotionSprite,
        BattleItemType.ManaPotion => manaPotionSprite,
        _ => null
    };
}
