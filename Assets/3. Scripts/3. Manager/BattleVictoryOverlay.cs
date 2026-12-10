using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>전투 승리 오버레이 화면에 전달할 집계 정보입니다.</summary>
public readonly struct BattleVictorySummary
{
    public readonly struct EnemyEntry
    {
        public readonly string name;
        public readonly int count;

        public EnemyEntry(string name, int count)
        {
            this.name = name;
            this.count = count;
        }
    }

    public readonly struct PartyEntry
    {
        public readonly string name;
        public readonly Sprite portrait;
        public readonly int hp;
        public readonly int maxHP;
        public readonly IReadOnlyList<RuneType> equippedRunes;

        public PartyEntry(string name, Sprite portrait, int hp, int maxHP, IReadOnlyList<RuneType> equippedRunes)
        {
            this.name = name;
            this.portrait = portrait;
            this.hp = hp;
            this.maxHP = maxHP;
            this.equippedRunes = equippedRunes;
        }
    }

    public readonly long gainedExperience;
    public readonly RuneType acquiredRune;
    public readonly int previousLevel;
    public readonly int newLevel;
    public readonly long newExperience;
    public readonly long newRequiredExperience;
    public readonly float elapsedSeconds;
    public readonly int highestSingleDamage;
    public readonly int totalDamageDealt;
    public readonly int totalDamageTaken;
    public readonly int parrySuccessCount;
    public readonly int dodgeSuccessCount;
    public readonly IReadOnlyList<EnemyEntry> defeatedEnemies;
    public readonly IReadOnlyList<PartyEntry> party;

    public BattleVictorySummary(
        long gainedExperience,
        RuneType acquiredRune,
        int previousLevel,
        int newLevel,
        long newExperience,
        long newRequiredExperience,
        float elapsedSeconds,
        int highestSingleDamage,
        int totalDamageDealt,
        int totalDamageTaken,
        int parrySuccessCount,
        int dodgeSuccessCount,
        IReadOnlyList<EnemyEntry> defeatedEnemies,
        IReadOnlyList<PartyEntry> party)
    {
        this.gainedExperience = gainedExperience;
        this.acquiredRune = acquiredRune;
        this.previousLevel = previousLevel;
        this.newLevel = newLevel;
        this.newExperience = newExperience;
        this.newRequiredExperience = newRequiredExperience;
        this.elapsedSeconds = elapsedSeconds;
        this.highestSingleDamage = highestSingleDamage;
        this.totalDamageDealt = totalDamageDealt;
        this.totalDamageTaken = totalDamageTaken;
        this.parrySuccessCount = parrySuccessCount;
        this.dodgeSuccessCount = dodgeSuccessCount;
        this.defeatedEnemies = defeatedEnemies;
        this.party = party;
    }
}

/// <summary>
/// BattleVictoryOverlay.prefab에 연결되어 전투 승리 정산 화면을 채우고 F 입력으로 필드로 복귀시킵니다.
/// </summary>
public sealed class BattleVictoryOverlay : MonoBehaviour
{
    [Header("좌측 전리품 & 처치")]
    [SerializeField] private CanvasGroup rootCanvasGroup;
    [SerializeField] private GameObject runeLootCard;
    [SerializeField] private Image runeLootIcon;
    [SerializeField] private TMP_Text runeLootNameText;
    [SerializeField] private TMP_Text runeLootDescText;
    [SerializeField] private TMP_Text expLootLineText;
    [SerializeField] private TMP_Text levelUpCalloutText;
    [SerializeField] private Transform defeatedListContainer;
    [SerializeField] private GameObject defeatedEntryTemplate;

    [Header("우측 경험치 & 파티 카드")]
    [SerializeField] private TMP_Text totalExpText;
    [SerializeField] private Transform partyCardContainer;
    [SerializeField] private GameObject partyCardTemplate;

    [Header("하단 전투 기록 & 복귀")]
    [SerializeField] private TMP_Text statHighestDamage;
    [SerializeField] private TMP_Text statTotalDamageDealt;
    [SerializeField] private TMP_Text statTotalDamageTaken;
    [SerializeField] private TMP_Text statTime;
    [SerializeField] private TMP_Text statParryCount;
    [SerializeField] private TMP_Text statDodgeCount;
    [SerializeField] private Button continueButton;
    [SerializeField] private CanvasGroup promptPulseGroup;

    [Header("룬 아이콘 스프라이트")]
    [SerializeField] private Sprite counterRuneSprite;
    [SerializeField] private Sprite impactRuneSprite;
    [SerializeField] private Sprite shotRuneSprite;

    private static readonly Color GoldHeader = new(0.87f, 0.75f, 0.46f, 1f);
    private static readonly Color MutedRuneColor = new(0.58f, 0.55f, 0.60f, 0.85f);

    private readonly List<GameObject> m_spawnedItems = new();
    private Action m_onContinue;
    private bool m_initialized;
    private bool m_isShowing;
    private bool m_canContinue;
    private bool m_continued;

    public void Show(BattleVictorySummary summary, Action onContinue)
    {
        EnsureInitialized();
        m_onContinue = onContinue;
        m_isShowing = true;
        m_canContinue = false;
        m_continued = false;

        ClearSpawned();
        Populate(summary);

        gameObject.SetActive(true);
        transform.SetAsLastSibling();

        if (rootCanvasGroup != null)
        {
            rootCanvasGroup.DOKill();
            rootCanvasGroup.alpha = 0f;
            rootCanvasGroup.DOFade(1f, 0.35f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        }

        if (promptPulseGroup != null)
        {
            promptPulseGroup.DOKill();
            promptPulseGroup.alpha = 1f;
            promptPulseGroup.DOFade(0.42f, 0.9f)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true)
                .SetLink(gameObject);
        }

        DOVirtual.DelayedCall(0.35f, () => m_canContinue = true)
            .SetUpdate(true)
            .SetLink(gameObject);
    }

    public void Hide()
    {
        m_isShowing = false;
        m_canContinue = false;
        if (rootCanvasGroup != null) rootCanvasGroup.DOKill();
        if (promptPulseGroup != null) promptPulseGroup.DOKill();
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!m_isShowing || !m_canContinue || m_continued) return;
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.fKey.wasPressedThisFrame)
            TriggerContinue();
    }

    private void TriggerContinue()
    {
        if (!m_canContinue || m_continued) return;
        m_continued = true;
        m_isShowing = false;
        if (promptPulseGroup != null) promptPulseGroup.DOKill();
        m_onContinue?.Invoke();
    }

    private void EnsureInitialized()
    {
        if (m_initialized) return;
        m_initialized = true;
        if (continueButton != null) continueButton.onClick.AddListener(TriggerContinue);
        if (defeatedEntryTemplate != null) defeatedEntryTemplate.SetActive(false);
        if (partyCardTemplate != null) partyCardTemplate.SetActive(false);
    }

    private void ClearSpawned()
    {
        for (int i = 0; i < m_spawnedItems.Count; i++)
            if (m_spawnedItems[i] != null) Destroy(m_spawnedItems[i]);
        m_spawnedItems.Clear();
    }

    private void Populate(BattleVictorySummary s)
    {
        bool hasRune = s.acquiredRune != RuneType.None;
        if (runeLootCard != null) runeLootCard.SetActive(hasRune);
        if (expLootLineText != null)
        {
            expLootLineText.gameObject.SetActive(!hasRune);
            if (!hasRune) expLootLineText.text = $"◆  전투 경험치  +{s.gainedExperience} XP";
        }
        if (hasRune)
        {
            if (runeLootIcon != null) runeLootIcon.sprite = GetRuneSprite(s.acquiredRune);
            if (runeLootNameText != null) runeLootNameText.text = RuneEffects.GetDisplayName(s.acquiredRune);
            if (runeLootDescText != null) runeLootDescText.text = RuneEffects.GetDescription(s.acquiredRune);
        }

        if (levelUpCalloutText != null)
        {
            bool lvUp = s.newLevel > s.previousLevel;
            levelUpCalloutText.gameObject.SetActive(lvUp);
            if (lvUp) levelUpCalloutText.text = $"★  파티 레벨 상승  LV.{s.previousLevel} → LV.{s.newLevel}";
        }

        if (defeatedEntryTemplate != null && defeatedListContainer != null && s.defeatedEnemies != null)
        {
            for (int i = 0; i < s.defeatedEnemies.Count; i++)
            {
                BattleVictorySummary.EnemyEntry enemy = s.defeatedEnemies[i];
                GameObject row = Instantiate(defeatedEntryTemplate, defeatedListContainer);
                row.SetActive(true);
                m_spawnedItems.Add(row);
                TMP_Text label = row.GetComponent<TMP_Text>() ?? row.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    string upper = (enemy.name ?? string.Empty).ToUpperInvariant();
                    label.text = enemy.count > 1 ? $"◆  {upper}  ×{enemy.count}" : $"◆  {upper}";
                }
            }
        }

        if (totalExpText != null)
            totalExpText.text = $"<size=40><color=#DEC078><b>{s.gainedExperience}</b></color></size>  <size=17><color=#F2EDE0>경험치</color></size>";

        if (partyCardTemplate != null && partyCardContainer != null && s.party != null)
        {
            for (int i = 0; i < s.party.Count; i++)
            {
                BattleVictorySummary.PartyEntry member = s.party[i];
                GameObject card = Instantiate(partyCardTemplate, partyCardContainer);
                card.SetActive(true);
                m_spawnedItems.Add(card);
                BindPartyCard(card.transform, member, s);
            }
        }

        int totalSecs = Mathf.Max(0, Mathf.FloorToInt(s.elapsedSeconds));
        if (statHighestDamage != null) statHighestDamage.text = $"{s.highestSingleDamage:N0}";
        if (statTotalDamageDealt != null) statTotalDamageDealt.text = $"{s.totalDamageDealt:N0}";
        if (statTotalDamageTaken != null) statTotalDamageTaken.text = $"{s.totalDamageTaken:N0}";
        if (statTime != null) statTime.text = $"{totalSecs / 60}:{totalSecs % 60:00}";
        if (statParryCount != null) statParryCount.text = $"{s.parrySuccessCount:N0}";
        if (statDodgeCount != null) statDodgeCount.text = $"{s.dodgeSuccessCount:N0}";
    }

    private static void BindPartyCard(Transform root, BattleVictorySummary.PartyEntry member, BattleVictorySummary s)
    {
        Image portrait = root.Find("Portrait Frame/Portrait")?.GetComponent<Image>();
        if (portrait != null)
        {
            portrait.sprite = member.portrait;
            portrait.enabled = member.portrait != null;
        }

        SetText(root, "Name", (member.name ?? string.Empty).ToUpperInvariant());
        SetText(root, "Hp Text", $"{member.hp} / {member.maxHP}");

        RectTransform hpFill = root.Find("Hp Bar/Fill")?.GetComponent<RectTransform>();
        if (hpFill != null)
        {
            float hpRatio = member.maxHP > 0 ? Mathf.Clamp01((float)member.hp / member.maxHP) : 0f;
            hpFill.anchorMax = new Vector2(hpRatio, 1f);
        }

        string lvSuffix = s.newLevel > s.previousLevel ? "  <color=#FFD766>▲ UP</color>" : string.Empty;
        SetText(root, "Level", $"레벨 {s.newLevel}{lvSuffix}");
        SetText(root, "Exp Ratio", $"{s.newExperience} / {s.newRequiredExperience}");

        RectTransform expFill = root.Find("Exp Bar/Fill")?.GetComponent<RectTransform>();
        if (expFill != null)
        {
            float expRatio = s.newRequiredExperience > 0 ? Mathf.Clamp01((float)s.newExperience / s.newRequiredExperience) : 0f;
            expFill.anchorMax = new Vector2(expRatio, 1f);
        }

        TMP_Text runeBadge = root.Find("Rune Badge")?.GetComponent<TMP_Text>();
        if (runeBadge != null)
        {
            var names = new List<string>();
            RuneType primary = RuneType.None;
            if (member.equippedRunes != null)
            {
                for (int i = 0; i < member.equippedRunes.Count; i++)
                {
                    RuneType r = member.equippedRunes[i];
                    if (r == RuneType.None) continue;
                    if (primary == RuneType.None) primary = r;
                    names.Add(RuneEffects.GetDisplayName(r));
                }
            }
            runeBadge.text = names.Count > 0 ? $"◆  {string.Join(" · ", names)}" : "◆  장착 룬 없음";
            runeBadge.color = primary != RuneType.None ? RuneEffects.GetAccentColor(primary) : MutedRuneColor;
        }
    }

    private static void SetText(Transform root, string childName, string value)
    {
        TMP_Text t = root.Find(childName)?.GetComponent<TMP_Text>();
        if (t != null) t.text = value;
    }

    private Sprite GetRuneSprite(RuneType rune) => rune switch
    {
        RuneType.Counter => counterRuneSprite,
        RuneType.Impact => impactRuneSprite,
        RuneType.Shot => shotRuneSprite,
        _ => null
    };
}
