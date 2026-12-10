using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// 씬이 바뀌어도 유지되는 게임 전체 상태를 관리합니다. (싱글톤, DontDestroyOnLoad)
/// - 파티 구성과 현재 조작 캐릭터
/// - 필드 ↔ 전투 연결: 마주친 몬스터, 선제공격 여부, 전투 후 돌아올 위치
/// - 전투를 넘어 유지되는 상태: 파티원 HP, 쓰러뜨린 몬스터 목록
///
/// HP는 PlayerDataSO에 직접 쓰지 않습니다. 에디터에서 SO를 바꾸면 에셋 파일 자체가 바뀌어
/// 플레이를 끝내도 값이 남기 때문입니다. SO의 currentHealth는 "게임 시작 시 HP"로만 사용합니다.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("파티 시스템 데이터")]
    [Tooltip("전체 파티원 목록 (게임 시작 전 인스펙터에서 SO 에셋들을 미리 등록)")]
    public PlayerDataSO[] partyMembers;

    [Tooltip("현재 필드에서 조작 중인 캐릭터의 인덱스 (PartyManager가 갱신하고 참조함)")]
    public int currentPartyIndex = 0;

    [Header("현재 활성 플레이어 (자동 갱신)")]
    [Tooltip("PartyManager가 캐릭터를 교체할 때마다 자동으로 갱신하는 현재 조작 캐릭터 데이터")]
    public PlayerDataSO playerData;

    /// <summary>이번 전투에 나오는 몬스터들 (BattleManager가 적 스테이션에 배치). 지금 필드에서는 1마리씩 마주칩니다.</summary>
    public IReadOnlyList<EnemyDataSO> EncounteredMonsters => m_encounteredMonsters;
    private readonly List<EnemyDataSO> m_encounteredMonsters = new List<EnemyDataSO>();

    [Header("전투 후 처리")]
    [SerializeField, Tooltip("필드로 돌아온 직후 이 시간(초) 동안은 전투가 다시 시작되지 않습니다. (주변 몬스터에게 바로 다시 잡히는 것 방지)")]
    private float battleCooldownAfterReturn = 2f;
    [SerializeField, Tooltip("전투 중 쓰러진 파티원이 승리 후 갖게 되는 HP")]
    private int reviveHPAfterVictory = 1;

    /// <summary>이번 전투가 필드 선제공격으로 시작되었는지 (BattleManager가 읽음)</summary>
    public bool PlayerFirstStrike { get; private set; }
    public bool IsTransitioningToBattle => isTransitioning;
    public bool IsDevMode { get; private set; }
    public event Action DevStateChanged;

    public const int MaxPartyLevel = 100;
    public const int StatPointsPerLevel = 3;

    public int PartyLevel { get; private set; } = 1;
    public long PartyExperience { get; private set; }
    public long ExperienceForNextLevel => PartyLevel >= MaxPartyLevel ? 0L : GetExperienceForNextLevel(PartyLevel);
    public static long GetExperienceForNextLevel(int level) => 5L * level * (level + 1L);

    public readonly struct BattleRewardSnapshot
    {
        public readonly int previousLevel;
        public readonly long previousExperience;
        public readonly long previousRequiredExperience;
        public readonly int newLevel;
        public readonly long newExperience;
        public readonly long newRequiredExperience;
        public readonly RuneType acquiredRune;

        public BattleRewardSnapshot(int previousLevel, long previousExperience, long previousRequiredExperience,
            int newLevel, long newExperience, long newRequiredExperience, RuneType acquiredRune)
        {
            this.previousLevel = previousLevel;
            this.previousExperience = previousExperience;
            this.previousRequiredExperience = previousRequiredExperience;
            this.newLevel = newLevel;
            this.newExperience = newExperience;
            this.newRequiredExperience = newRequiredExperience;
            this.acquiredRune = acquiredRune;
        }
    }

    public BattleRewardSnapshot LastBattleReward { get; private set; }

    public const int MaxRuneSlots = 4;
    public static readonly int[] RuneSlotUnlockLevels = { 1, 5, 10, 20 };

    private readonly HashSet<RuneType> acquiredRunes = new();
    private readonly Dictionary<PlayerDataSO, RuneType[]> equippedRunes = new();
    private readonly Dictionary<PlayerDataSO, BattleSkill[]> equippedSkills = new();
    private readonly Dictionary<PlayerDataSO, int[]> m_memberStats = new();
    private readonly Dictionary<PlayerDataSO, int> m_unspentStatPoints = new();
    private bool m_battleVictoryRecorded;

    private int[] m_partyHP;
    private int[] m_partyHPAtBattleStart;
    private readonly Dictionary<BattleItemType, int> m_itemCounts = new();
    private bool m_hasBattleEntrySnapshot;
    private readonly HashSet<string> m_defeatedEncounters = new HashSet<string>();
    private string m_currentEncounterId;
    private bool m_hasReturnPoint;
    private Vector3 m_returnPosition;
    private Quaternion m_returnRotation;
    private float m_battleBlockedUntil;
    private bool m_lastBattleWon = true;
    private bool m_showPartyOnFieldReturn;

    private bool isTransitioning = false; // 중복 전투 전환을 막기 위한 플래그

    private void Awake()
    {
        // 싱글톤 초기화: 이미 존재하지 않으면 자신을 등록하고 씬 전환 시 파괴되지 않도록 설정
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitPartyHP();
            InitItems();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        else
        {
            Destroy(gameObject); // 중복 생성된 GameManager 파괴
        }
    }

    private void RespawnDefeatedFieldEnemies()
    {
        Scene field = SceneManager.GetActiveScene();
        if (field.name != SceneNames.Field || isTransitioning || m_defeatedEncounters.Count == 0) return;

        foreach (var enemy in FindObjectsByType<EnemyController>(FindObjectsInactive.Include))
        {
            if (enemy.gameObject.scene != field || enemy.gameObject.activeSelf ||
                !m_defeatedEncounters.Remove(enemy.EncounterId)) continue;

            // 소환 위치에 플레이어가 서 있어도 곧바로 전투에 들어가지 않게 합니다.
            m_battleBlockedUntil = Mathf.Max(m_battleBlockedUntil, Time.unscaledTime + battleCooldownAfterReturn);
            enemy.gameObject.SetActive(true);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame)
        {
            IsDevMode = !IsDevMode;
            Debug.Log($"[DEV] 개발자 모드 {(IsDevMode ? "ON" : "OFF")}");
            DevStateChanged?.Invoke();
        }
        else if (IsDevMode && (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame))
        {
            DevLevelUpParty();
        }
    }

    private GUIStyle m_devStyle;
    private void OnGUI()
    {
        if (!IsDevMode) return;
        if (m_devStyle == null)
        {
            m_devStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 4, 4)
            };
            m_devStyle.normal.textColor = new Color(0.95f, 0.85f, 0.52f, 1f);
        }
        string status = $"DEV MODE  |  LV.{PartyLevel}  |  [1] +1 LEVEL UP  |  [0] OFF";
        GUI.Box(new Rect(14f, 12f, 390f, 28f), status, m_devStyle);
    }

    public bool TryAcquireRune(RuneType rune)
    {
        if (rune == RuneType.None || !acquiredRunes.Add(rune)) return false;

        FieldDialogueTarget.HideCollectedRuneGlow(rune);
        return true;
    }

    public bool HasRune(RuneType rune) => acquiredRunes.Contains(rune);

    public int GetRuneSlotUnlockLevel(int slot) =>
        slot >= 0 && slot < RuneSlotUnlockLevels.Length ? RuneSlotUnlockLevels[slot] : int.MaxValue;

    public bool IsRuneSlotUnlocked(int slot) =>
        slot >= 0 && slot < MaxRuneSlots && PartyLevel >= GetRuneSlotUnlockLevel(slot);

    public int UnlockedRuneSlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < MaxRuneSlots; i++)
                if (IsRuneSlotUnlocked(i)) count++;
            return count;
        }
    }

    private RuneType[] GetOrCreateRuneSlots(PlayerDataSO member)
    {
        if (member == null) return null;
        if (!equippedRunes.TryGetValue(member, out RuneType[] slots) || slots == null || slots.Length != MaxRuneSlots)
        {
            slots = new RuneType[MaxRuneSlots];
            equippedRunes[member] = slots;
        }
        return slots;
    }

    public RuneType[] GetEquippedRunes(PlayerDataSO member)
    {
        var result = new RuneType[MaxRuneSlots];
        if (member == null || !equippedRunes.TryGetValue(member, out RuneType[] slots) || slots == null)
            return result;
        for (int i = 0; i < MaxRuneSlots; i++)
            result[i] = IsRuneSlotUnlocked(i) ? slots[i] : RuneType.None;
        return result;
    }

    public bool TryEquipRune(RuneType rune, PlayerDataSO member, int slot)
    {
        if (!HasRune(rune) || member == null || partyMembers == null || !IsRuneSlotUnlocked(slot)) return false;
        int memberIndex = System.Array.IndexOf(partyMembers, member);
        if (memberIndex < 0) return false;

        RuneType[] slots = GetOrCreateRuneSlots(member);
        int previousMax = GetMaxHealth(member);

        // 같은 캐릭터의 다른 슬롯에 동일 룬이 이미 장착되어 있으면 이동시킵니다.
        int existingSlot = System.Array.IndexOf(slots, rune);
        if (existingSlot == slot) return false;
        if (existingSlot >= 0) slots[existingSlot] = RuneType.None;
        slots[slot] = rune;

        ClampPartyHPToMax(memberIndex, previousMax, GetMaxHealth(member));
        return true;
    }

    public bool TryUnequipRune(PlayerDataSO member, int slot)
    {
        if (member == null || partyMembers == null || slot < 0 || slot >= MaxRuneSlots) return false;
        int memberIndex = System.Array.IndexOf(partyMembers, member);
        if (memberIndex < 0) return false;

        RuneType[] slots = GetOrCreateRuneSlots(member);
        if (slots[slot] == RuneType.None) return false;

        int previousMax = GetMaxHealth(member);
        slots[slot] = RuneType.None;
        ClampPartyHPToMax(memberIndex, previousMax, GetMaxHealth(member));
        return true;
    }

    public void ToggleRune(RuneType rune, PlayerDataSO member)
    {
        if (!HasRune(rune) || member == null || partyMembers == null) return;
        int existingSlot = GetEquippedRuneSlot(member, rune);
        if (existingSlot >= 0)
        {
            TryUnequipRune(member, existingSlot);
            return;
        }

        RuneType[] slots = GetOrCreateRuneSlots(member);
        for (int i = 0; i < MaxRuneSlots; i++)
        {
            if (IsRuneSlotUnlocked(i) && slots[i] == RuneType.None)
            {
                TryEquipRune(rune, member, i);
                return;
            }
        }
        TryEquipRune(rune, member, 0);
    }

    private void ClampPartyHPToMax(int memberIndex, int previousMax, int newMax)
    {
        if (m_partyHP != null && memberIndex < m_partyHP.Length && newMax != previousMax)
            m_partyHP[memberIndex] = Mathf.Clamp(m_partyHP[memberIndex], 0, newMax);
    }

    public int GetEquippedRuneSlot(PlayerDataSO member, RuneType rune)
    {
        if (member == null || rune == RuneType.None) return -1;
        if (!equippedRunes.TryGetValue(member, out RuneType[] slots) || slots == null) return -1;
        for (int i = 0; i < MaxRuneSlots; i++)
            if (IsRuneSlotUnlocked(i) && slots[i] == rune) return i;
        return -1;
    }

    public RuneType GetEquippedRune(PlayerDataSO member, int slot = 0)
    {
        if (member == null || !IsRuneSlotUnlocked(slot)) return RuneType.None;
        return equippedRunes.TryGetValue(member, out RuneType[] slots) && slots != null ? slots[slot] : RuneType.None;
    }

    public bool IsRuneEquippedBy(RuneType rune, PlayerDataSO member) =>
        rune != RuneType.None && GetEquippedRuneSlot(member, rune) >= 0;

    public RuneEffects.StatBonus GetCombinedRuneStatBonus(PlayerDataSO member)
    {
        if (member == null || !equippedRunes.TryGetValue(member, out RuneType[] slots) || slots == null)
            return new RuneEffects.StatBonus(0, 0f, 1f);

        int hp = 0;
        float atk = 0f;
        float spd = 1f;
        for (int i = 0; i < slots.Length && i < MaxRuneSlots; i++)
        {
            if (slots[i] == RuneType.None || !IsRuneSlotUnlocked(i)) continue;
            RuneEffects.StatBonus b = RuneEffects.GetStatBonus(slots[i]);
            hp += b.maxHealth;
            atk += b.power;
            spd *= b.speedMultiplier;
        }
        return new RuneEffects.StatBonus(hp, atk, spd);
    }

    private int[] GetOrCreateMemberStats(PlayerDataSO member)
    {
        if (member == null) return null;
        if (!m_memberStats.TryGetValue(member, out int[] stats) || stats == null || stats.Length != 4)
        {
            stats = new[]
            {
                member.GetBaseStat(CharacterStatType.Vitality),
                member.GetBaseStat(CharacterStatType.Power),
                member.GetBaseStat(CharacterStatType.Defense),
                member.GetBaseStat(CharacterStatType.Luck)
            };
            m_memberStats[member] = stats;
        }
        return stats;
    }

    public int GetStatValue(PlayerDataSO member, CharacterStatType type)
    {
        int[] stats = GetOrCreateMemberStats(member);
        int idx = (int)type;
        return stats != null && idx >= 0 && idx < stats.Length ? stats[idx] : 0;
    }

    public int GetUnspentStatPoints(PlayerDataSO member) =>
        member != null && m_unspentStatPoints.TryGetValue(member, out int pts) ? pts : 0;

    public int GetStatUpgradeCost(PlayerDataSO member, CharacterStatType type) =>
        PlayerDataSO.GetStatUpgradeCost(GetStatValue(member, type));

    public bool TrySpendStatPoint(PlayerDataSO member, CharacterStatType type)
    {
        if (member == null || partyMembers == null) return false;
        int memberIndex = System.Array.IndexOf(partyMembers, member);
        if (memberIndex < 0) return false;

        int[] stats = GetOrCreateMemberStats(member);
        int idx = (int)type;
        if (stats == null || idx < 0 || idx >= stats.Length || stats[idx] >= PlayerDataSO.MaxStatValue) return false;

        int cost = PlayerDataSO.GetStatUpgradeCost(stats[idx]);
        int unspent = GetUnspentStatPoints(member);
        if (unspent < cost) return false;

        int prevMax = GetMaxHealth(member);
        m_unspentStatPoints[member] = unspent - cost;
        stats[idx]++;

        if (type == CharacterStatType.Vitality && m_partyHP != null && memberIndex < m_partyHP.Length)
        {
            int newMax = GetMaxHealth(member);
            int delta = Mathf.Max(0, newMax - prevMax);
            if (m_partyHP[memberIndex] > 0)
                m_partyHP[memberIndex] = Mathf.Clamp(m_partyHP[memberIndex] + delta, 1, newMax);
        }

        DevStateChanged?.Invoke();
        return true;
    }

    private void GrantLevelUpStatPoints(int levelsGained)
    {
        if (levelsGained <= 0 || partyMembers == null) return;
        int gain = levelsGained * StatPointsPerLevel;
        foreach (PlayerDataSO member in partyMembers)
        {
            if (member == null) continue;
            GetOrCreateMemberStats(member);
            m_unspentStatPoints[member] = GetUnspentStatPoints(member) + gain;
        }
    }

    public int GetMaxHealth(PlayerDataSO member) =>
        member != null ? member.ComputeMaxHealth(GetStatValue(member, CharacterStatType.Vitality)) + GetCombinedRuneStatBonus(member).maxHealth : 0;

    public int GetAttack(PlayerDataSO member) =>
        member != null ? Mathf.Max(1, Mathf.RoundToInt(member.ComputeAttack(GetStatValue(member, CharacterStatType.Power)) + GetCombinedRuneStatBonus(member).power)) : 0;

    public int GetDefense(PlayerDataSO member) =>
        member != null ? member.ComputeDefense(GetStatValue(member, CharacterStatType.Defense)) : 0;

    public float GetCritChance(PlayerDataSO member) =>
        member != null ? member.ComputeCritChance(GetStatValue(member, CharacterStatType.Luck)) : 0f;

    public int GetSpeed(PlayerDataSO member) =>
        member != null ? Mathf.Max(1, Mathf.RoundToInt(member.baseSpeed * GetCombinedRuneStatBonus(member).speedMultiplier)) : 0;

    public bool IsSkillUnlocked(BattleSkill skill) =>
        skill != null && skill.IsUnlockedAtLevel(PartyLevel);

    public void DevLevelUpParty()
    {
        if (PartyLevel >= MaxPartyLevel) return;
        PartyLevel++;
        GrantLevelUpStatPoints(1);
        if (partyMembers != null && m_partyHP != null)
        {
            for (int i = 0; i < partyMembers.Length && i < m_partyHP.Length; i++)
            {
                if (partyMembers[i] != null)
                    m_partyHP[i] = GetMaxHealth(partyMembers[i]);
            }
        }
        Debug.Log($"[DEV] 파티 레벨업 → LV.{PartyLevel}");
        DevStateChanged?.Invoke();
    }

    public BattleSkill GetEquippedSkill(PlayerDataSO member, int slot)
    {
        if (slot < 0 || slot >= BattleSkill.SlotCount) return null;
        var slots = GetSkillSlots(member);
        var skill = slots?[slot];
        return IsSkillUnlocked(skill) ? skill : null;
    }

    public int GetEquippedSkillSlot(PlayerDataSO member, BattleSkill skill)
    {
        var slots = GetSkillSlots(member);
        return slots != null && skill != null ? System.Array.IndexOf(slots, skill) : -1;
    }

    public bool TryEquipSkill(PlayerDataSO member, BattleSkill skill, int slot)
    {
        if (slot < 0 || slot >= BattleSkill.SlotCount || !IsSkillUnlocked(skill) ||
            member == null || member.battleSkills?.Contains(skill) != true)
            return false;

        var slots = GetSkillSlots(member);
        if (slots == null) return false;

        int previousSlot = System.Array.IndexOf(slots, skill);
        if (previousSlot >= 0) slots[previousSlot] = null;
        slots[slot] = skill;
        return true;
    }

    public bool TryUnequipSkill(PlayerDataSO member, BattleSkill skill)
    {
        int slot = GetEquippedSkillSlot(member, skill);
        if (slot < 0) return false;

        equippedSkills[member][slot] = null;
        return true;
    }

    private BattleSkill[] GetSkillSlots(PlayerDataSO member)
    {
        if (member == null || partyMembers == null || System.Array.IndexOf(partyMembers, member) < 0) return null;
        if (equippedSkills.TryGetValue(member, out var slots)) return slots;

        slots = new BattleSkill[BattleSkill.SlotCount];
        if (member.battleSkills != null)
        {
            int nextSlot = 0;
            for (int i = 0; i < member.battleSkills.Count && nextSlot < BattleSkill.SlotCount; i++)
            {
                BattleSkill s = member.battleSkills[i];
                if (s != null && s.IsUnlockedAtLevel(1))
                    slots[nextSlot++] = s;
            }
        }

        equippedSkills.Add(member, slots);
        return slots;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 필드로 돌아오면 잠깐 동안 전투가 다시 걸리지 않게 합니다.
        if (scene.name != SceneNames.Battle)
        {
            m_battleBlockedUntil = Time.unscaledTime + battleCooldownAfterReturn;
            m_hasBattleEntrySnapshot = false;
        }
    }

    // ==========================================
    // [1] 파티 HP
    // ==========================================
    private void InitPartyHP()
    {
        int count = partyMembers != null ? partyMembers.Length : 0;
        m_partyHP = new int[count];
        m_partyHPAtBattleStart = new int[count];
        for (int i = 0; i < count; i++)
        {
            PlayerDataSO data = partyMembers[i];
            if (data != null)
            {
                GetOrCreateMemberStats(data);
                if (!m_unspentStatPoints.ContainsKey(data)) m_unspentStatPoints[data] = 0;
            }
            int computedMax = GetMaxHealth(data);
            int startHP = data == null ? 0
                : data.currentHealth >= data.maxHealth ? computedMax
                : Mathf.Clamp(data.currentHealth, 0, computedMax);
            m_partyHP[i] = startHP;
            m_partyHPAtBattleStart[i] = startHP;
        }
    }

    private const int DefaultPotionCapacity = 1;

    /// <summary>포션 종류별 최대 보유 한도입니다. (현재 1/1/1 고정, 추후 레벨 성장과 연동)</summary>
    public int GetMaxPotionCount(BattleItemType type) => DefaultPotionCapacity;

    private void InitItems()
    {
        RefillPotions();
    }

    /// <summary>포션을 현재 최대 보유 한도(1/1/1)로 리필합니다. (치유의 석상 상호작용 시 호출)</summary>
    public void RefillPotions()
    {
        foreach (BattleItemType item in BattleItemCatalog.AllTypes)
            m_itemCounts[item] = GetMaxPotionCount(item);
    }

    public int GetItemCount(BattleItemType type) =>
        m_itemCounts.TryGetValue(type, out int count) ? count : 0;

    public bool TryConsumeItem(BattleItemType type)
    {
        int count = GetItemCount(type);
        if (count <= 0) return false;
        m_itemCounts[type] = count - 1;
        return true;
    }

    public void SnapshotBattleEntryPartyHP()
    {
        if (m_partyHP == null) return;
        if (m_partyHPAtBattleStart == null || m_partyHPAtBattleStart.Length != m_partyHP.Length)
            m_partyHPAtBattleStart = new int[m_partyHP.Length];
        System.Array.Copy(m_partyHP, m_partyHPAtBattleStart, m_partyHP.Length);
        m_hasBattleEntrySnapshot = true;
    }

    public void EnsureBattleEntrySnapshot()
    {
        if (!m_hasBattleEntrySnapshot) SnapshotBattleEntryPartyHP();
    }

    public void RestoreBattleEntryPartyHP()
    {
        if (!m_hasBattleEntrySnapshot || m_partyHP == null || m_partyHPAtBattleStart == null) return;
        int len = Mathf.Min(m_partyHP.Length, m_partyHPAtBattleStart.Length);
        for (int i = 0; i < len; i++)
        {
            PlayerDataSO member = partyMembers != null && i < partyMembers.Length ? partyMembers[i] : null;
            int maxHP = member != null ? GetMaxHealth(member) : m_partyHPAtBattleStart[i];
            m_partyHP[i] = Mathf.Clamp(m_partyHPAtBattleStart[i], 0, maxHP);
        }
    }

    internal void RestAtHealingObject()
    {
        RestorePartyHP();
        RefillPotions();
        RespawnDefeatedFieldEnemies();
    }

    public void RestorePartyHP()
    {
        for (int i = 0; i < m_partyHP.Length; i++)
            m_partyHP[i] = partyMembers[i] != null ? GetMaxHealth(partyMembers[i]) : 0;
    }

    public int GetPartyHP(int partyIndex)
    {
        if (m_partyHP == null || partyIndex < 0 || partyIndex >= m_partyHP.Length) return 0;
        return m_partyHP[partyIndex];
    }

    // ==========================================
    // [2] 필드 → 전투
    // ==========================================
    public bool IsEncounterDefeated(string encounterId) =>
        !string.IsNullOrEmpty(encounterId) && m_defeatedEncounters.Contains(encounterId);

    /// <summary>
    /// 전투 전환을 요청합니다. 이미 전환 중이거나 필드 복귀 직후라 거절되면 false를 반환합니다.
    /// </summary>
    /// <param name="enemy">전투를 시작한 필드 몬스터</param>
    /// <param name="player">전투 후 돌아올 위치 (null이면 필드 시작 위치)</param>
    /// <param name="playerFirstStrike">필드에서 먼저 베었으면 true → 아군이 먼저 행동</param>
    public bool StartBattleTransition(EnemyController enemy, Transform player, bool playerFirstStrike) =>
        StartBattleTransition(enemy.BuildEncounterMonsters(), enemy.EncounterId, player, playerFirstStrike);

    public bool StartBattleTransition(EnemyDataSO targetMonsterData, string encounterId, Transform player, bool playerFirstStrike) =>
        StartBattleTransition(new[] { targetMonsterData }, encounterId, player, playerFirstStrike);

    /// <summary>몬스터 여러 마리와의 전투 전환. 승리하면 encounterId 하나가 필드에서 사라집니다.</summary>
    public bool StartBattleTransition(IReadOnlyList<EnemyDataSO> monsters, string encounterId, Transform player,
        bool playerFirstStrike)
    {
        if (isTransitioning || FieldUIManager.Instance?.IsFieldInputBlocked == true ||
            Time.unscaledTime < m_battleBlockedUntil) return false;

        m_encounteredMonsters.Clear();
        foreach (EnemyDataSO monster in monsters)
        {
            if (monster != null) m_encounteredMonsters.Add(monster);
        }
        m_currentEncounterId = encounterId;
        m_battleVictoryRecorded = false;
        PlayerFirstStrike = playerFirstStrike;
        SnapshotBattleEntryPartyHP();

        m_hasReturnPoint = player != null;
        if (m_hasReturnPoint)
        {
            m_returnPosition = player.position;
            m_returnRotation = player.rotation;
        }

        StartCoroutine(BattleTransitionRoutine());
        return true;
    }

    // 슬로우 모션 연출 후 전투 씬으로 이동하는 코루틴
    private IEnumerator BattleTransitionRoutine()
    {
        isTransitioning = true;

        Time.timeScale = 0.01f; // 게임 속도를 극단적으로 늦춰 슬로우 모션 연출
        yield return new WaitForSecondsRealtime(2f); // 현실 시간 기준 2초 대기
        Time.timeScale = 1f; // 게임 속도를 원래대로 복구

        SceneManager.LoadScene(SceneNames.Battle); // 전투 씬으로 이동

        isTransitioning = false;
    }

    // ==========================================
    // [3] 전투 → 필드
    // ==========================================
    /// <summary>
    /// 승리: 몬스터를 쓰러뜨린 것으로 기록하고, 전투 후 HP와 첫 필드 처치 룬을 저장합니다.
    /// partyHP: 파티 인덱스 → 전투 종료 시 HP
    /// </summary>
    public RuneType OnBattleWon(Dictionary<int, int> partyHP, long experience)
    {
        if (m_battleVictoryRecorded) return RuneType.None;
        m_battleVictoryRecorded = true;

        RuneType acquiredRune = RuneType.None;
        if (!string.IsNullOrEmpty(m_currentEncounterId))
        {
            m_defeatedEncounters.Add(m_currentEncounterId);
            if (TryAcquireRune(RuneType.Shot))
                acquiredRune = RuneType.Shot;
        }

        int previousLevel = PartyLevel;
        long previousExp = PartyExperience;
        long previousRequired = ExperienceForNextLevel;
        if (PartyLevel < MaxPartyLevel)
        {
            PartyExperience += System.Math.Max(0L, experience);
            while (PartyLevel < MaxPartyLevel && PartyExperience >= ExperienceForNextLevel)
            {
                PartyExperience -= ExperienceForNextLevel;
                PartyLevel++;
            }
            if (PartyLevel >= MaxPartyLevel) PartyExperience = 0;
        }

        int levelsGained = PartyLevel - previousLevel;
        if (levelsGained > 0) GrantLevelUpStatPoints(levelsGained);

        LastBattleReward = new BattleRewardSnapshot(
            previousLevel, previousExp, previousRequired,
            PartyLevel, PartyExperience, ExperienceForNextLevel,
            acquiredRune);

        bool leveledUp = levelsGained > 0;
        for (int i = 0; i < m_partyHP.Length; i++)
        {
            PlayerDataSO member = partyMembers[i];
            if (member == null) continue;
            int maxHP = GetMaxHealth(member);
            if (leveledUp)
            {
                m_partyHP[i] = maxHP;
                continue;
            }

            int battleHP = 0;
            bool fought = partyHP != null && partyHP.TryGetValue(i, out battleHP);
            if (fought && battleHP <= 0)
            {
                m_partyHP[i] = Mathf.Clamp(reviveHPAfterVictory, 0, maxHP);
                continue;
            }

            int remainingHP = fought ? battleHP : m_partyHP[i];
            m_partyHP[i] = Mathf.Clamp(remainingHP, 0, maxHP);
        }

        m_lastBattleWon = true;
        m_showPartyOnFieldReturn = true;
        PlayerFirstStrike = false;
        return acquiredRune;
    }

    /// <summary>
    /// 패배: 체력은 회복하지 않고 전투 입장 당시 HP 그대로 복구하며 필드 시작 위치로 돌아갑니다. 몬스터는 그대로 남습니다.
    /// </summary>
    public void OnBattleLost()
    {
        RestoreBattleEntryPartyHP();

        // 돌아올 위치는 지우지 않습니다. "다시 도전"으로 이기면 원래 자리로 돌아가야 하기 때문입니다.
        m_lastBattleWon = false;
        m_showPartyOnFieldReturn = true;
    }

    /// <summary>
    /// 필드 로드 시 PartyManager가 호출합니다. 마지막 전투에서 이겼을 때만 그 자리로 돌려보냅니다.
    /// (졌으면 필드 시작 위치)
    /// </summary>
    public bool TryConsumeReturnPoint(out Vector3 position, out Quaternion rotation)
    {
        position = m_returnPosition;
        rotation = m_returnRotation;
        if (!m_hasReturnPoint) return false;
        m_hasReturnPoint = false;
        return m_lastBattleWon;
    }

    public bool ConsumeBattlePartyPopup()
    {
        bool pending = m_showPartyOnFieldReturn;
        m_showPartyOnFieldReturn = false;
        return pending;
    }
}
