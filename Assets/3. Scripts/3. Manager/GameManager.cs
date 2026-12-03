using System.Collections;
using System.Collections.Generic;
using UnityEngine;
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

    public int PartyLevel { get; private set; } = 1;
    public long PartyExperience { get; private set; }
    public long ExperienceForNextLevel => 5L * PartyLevel * (PartyLevel + 1L);

    private readonly HashSet<RuneType> acquiredRunes = new();
    private readonly Dictionary<PlayerDataSO, RuneType> equippedRunes = new();
    private readonly Dictionary<PlayerDataSO, BattleSkill[]> equippedSkills = new();
    private bool m_battleVictoryRecorded;

    private int[] m_partyHP;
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

    public bool TryAcquireRune(RuneType rune)
    {
        if (rune == RuneType.None || !acquiredRunes.Add(rune)) return false;

        FieldDialogueTarget.HideCollectedRuneGlow(rune);
        return true;
    }

    public bool HasRune(RuneType rune) => acquiredRunes.Contains(rune);

    public void ToggleRune(RuneType rune, PlayerDataSO member)
    {
        if (!HasRune(rune) || member == null || partyMembers == null ||
            System.Array.IndexOf(partyMembers, member) < 0) return;

        if (IsRuneEquippedBy(rune, member)) equippedRunes.Remove(member);
        else equippedRunes[member] = rune;
    }

    public bool IsRuneEquippedBy(RuneType rune, PlayerDataSO member) =>
        member != null && equippedRunes.TryGetValue(member, out RuneType equipped) && equipped == rune;

    public BattleSkill GetEquippedSkill(PlayerDataSO member, int slot)
    {
        if (slot < 0 || slot >= BattleSkill.SlotCount) return null;
        var slots = GetSkillSlots(member);
        var skill = slots?[slot];
        return skill != null && skill.IsUnlockedAtLevel(PartyLevel) ? skill : null;
    }

    public int GetEquippedSkillSlot(PlayerDataSO member, BattleSkill skill)
    {
        var slots = GetSkillSlots(member);
        return slots != null && skill != null ? System.Array.IndexOf(slots, skill) : -1;
    }

    public bool TryEquipSkill(PlayerDataSO member, BattleSkill skill, int slot)
    {
        if (slot < 0 || slot >= BattleSkill.SlotCount || skill == null ||
            !skill.IsUnlockedAtLevel(PartyLevel) || member == null || member.battleSkills?.Contains(skill) != true)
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
        if (member.battleSkills is { Count: > 0 } && member.battleSkills[0]?.IsUnlockedAtLevel(1) == true)
            slots[0] = member.battleSkills[0];

        equippedSkills.Add(member, slots);
        return slots;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 필드로 돌아오면 잠깐 동안 전투가 다시 걸리지 않게 합니다.
        if (scene.name != SceneNames.Battle) m_battleBlockedUntil = Time.unscaledTime + battleCooldownAfterReturn;
    }

    // ==========================================
    // [1] 파티 HP
    // ==========================================
    private void InitPartyHP()
    {
        int count = partyMembers != null ? partyMembers.Length : 0;
        m_partyHP = new int[count];
        for (int i = 0; i < count; i++)
        {
            PlayerDataSO data = partyMembers[i];
            m_partyHP[i] = data != null ? Mathf.Clamp(data.currentHealth, 0, data.MaxHealthAtLevel(PartyLevel)) : 0;
        }
    }

    internal void RestAtHealingObject()
    {
        RestorePartyHP();
        RespawnDefeatedFieldEnemies();
    }

    public void RestorePartyHP()
    {
        for (int i = 0; i < m_partyHP.Length; i++)
            m_partyHP[i] = partyMembers[i] != null ? partyMembers[i].MaxHealthAtLevel(PartyLevel) : 0;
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
        StartBattleTransition(new[] { enemy.m_eData }, enemy.EncounterId, player, playerFirstStrike);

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
    /// 승리: 몬스터를 쓰러뜨린 것으로 기록하고, 전투 후 HP를 저장합니다.
    /// partyHP: 파티 인덱스 → 전투 종료 시 HP
    /// </summary>
    public void OnBattleWon(Dictionary<int, int> partyHP, long experience)
    {
        if (m_battleVictoryRecorded) return;
        m_battleVictoryRecorded = true;
        if (!string.IsNullOrEmpty(m_currentEncounterId)) m_defeatedEncounters.Add(m_currentEncounterId);

        int previousLevel = PartyLevel;
        PartyExperience += System.Math.Max(0L, experience);
        while (PartyExperience >= ExperienceForNextLevel)
        {
            PartyExperience -= ExperienceForNextLevel;
            PartyLevel++;
        }

        for (int i = 0; i < m_partyHP.Length; i++)
        {
            PlayerDataSO member = partyMembers[i];
            if (member == null) continue;
            int maxHP = member.MaxHealthAtLevel(PartyLevel);
            bool fought = partyHP.TryGetValue(i, out int battleHP);
            if (fought && battleHP <= 0)
            {
                m_partyHP[i] = Mathf.Clamp(reviveHPAfterVictory, 0, maxHP);
                continue;
            }

            int remainingHP = fought ? battleHP : m_partyHP[i];
            int healthGain = remainingHP > 0 ? maxHP - member.MaxHealthAtLevel(previousLevel) : 0;
            m_partyHP[i] = Mathf.Clamp(remainingHP + healthGain, 0, maxHP);
        }

        m_lastBattleWon = true;
        m_showPartyOnFieldReturn = true;
        PlayerFirstStrike = false;
    }

    /// <summary>
    /// 패배: 파티 HP를 모두 회복하고 필드 시작 위치로 돌아갑니다. 몬스터는 그대로 남습니다.
    /// (나중에 체크포인트가 생기면 그 위치로 돌아가도록 바꾸면 됩니다.)
    /// </summary>
    public void OnBattleLost()
    {
        RestorePartyHP();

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
