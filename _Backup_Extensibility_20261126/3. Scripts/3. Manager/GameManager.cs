using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RuneType
{
    None = 0,
    Counter = 1,
    Impact = 2
}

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

    private const string BattleSceneName = "BattleScene";

    [Header("파티 시스템 데이터")]
    [Tooltip("전체 파티원 목록 (게임 시작 전 인스펙터에서 SO 에셋들을 미리 등록)")]
    public PlayerDataSO[] partyMembers;

    [Tooltip("현재 필드에서 조작 중인 캐릭터의 인덱스 (PartyManager가 갱신하고 참조함)")]
    public int currentPartyIndex = 0;

    [Header("현재 활성 플레이어 (자동 갱신)")]
    [Tooltip("PartyManager가 캐릭터를 교체할 때마다 자동으로 갱신하는 현재 조작 캐릭터 데이터")]
    public PlayerDataSO playerData;

    [Header("전투 연계 데이터")]
    [Tooltip("전투 시작 시 마주친 몬스터의 데이터")]
    public EnemyDataSO encounteredMonster;

    [Header("전투 후 처리")]
    [SerializeField, Tooltip("필드로 돌아온 직후 이 시간(초) 동안은 전투가 다시 시작되지 않습니다. (주변 몬스터에게 바로 다시 잡히는 것 방지)")]
    private float battleCooldownAfterReturn = 2f;
    [SerializeField, Tooltip("전투 중 쓰러진 파티원이 승리 후 갖게 되는 HP")]
    private int reviveHPAfterVictory = 1;

    /// <summary>이번 전투가 필드 선제공격으로 시작되었는지 (BattleManager가 읽음)</summary>
    public bool PlayerFirstStrike { get; private set; }
    public bool IsTransitioningToBattle => isTransitioning;

    // 보유한 룬만 키로 등록합니다. 장착하지 않은 룬의 값은 null입니다.
    private readonly Dictionary<RuneType, PlayerDataSO> runeWearers = new();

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

    private void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    public bool TryAcquireRune(RuneType rune) => rune != RuneType.None && runeWearers.TryAdd(rune, null);

    public bool HasRune(RuneType rune) => runeWearers.ContainsKey(rune);

    public PlayerDataSO GetRuneWearer(RuneType rune) =>
        runeWearers.TryGetValue(rune, out PlayerDataSO wearer) ? wearer : null;

    public void ToggleRune(RuneType rune, PlayerDataSO member)
    {
        if (!runeWearers.TryGetValue(rune, out PlayerDataSO wearer) || member == null || partyMembers == null ||
            System.Array.IndexOf(partyMembers, member) < 0) return;

        runeWearers[rune] = wearer == member ? null : member;
    }

    public bool IsRuneEquippedBy(RuneType rune, PlayerDataSO member) => member != null && GetRuneWearer(rune) == member;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 필드로 돌아오면 잠깐 동안 전투가 다시 걸리지 않게 합니다.
        if (scene.name != BattleSceneName) m_battleBlockedUntil = Time.unscaledTime + battleCooldownAfterReturn;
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
            m_partyHP[i] = data != null ? Mathf.Clamp(data.currentHealth, 0, data.maxHealth) : 0;
        }
    }

    public void RestorePartyHP()
    {
        for (int i = 0; i < m_partyHP.Length; i++)
            m_partyHP[i] = partyMembers[i] != null ? partyMembers[i].maxHealth : 0;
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
    /// <param name="encounterId">필드 몬스터 고유 ID. 승리하면 이 몬스터는 필드에서 사라집니다.</param>
    /// <param name="player">전투 후 돌아올 위치 (null이면 필드 시작 위치)</param>
    /// <param name="playerFirstStrike">필드에서 먼저 베었으면 true → 아군이 먼저 행동</param>
    public bool StartBattleTransition(EnemyDataSO targetMonsterData, string encounterId, Transform player, bool playerFirstStrike)
    {
        if (isTransitioning || FieldUIManager.Instance?.IsFieldInputBlocked == true ||
            Time.unscaledTime < m_battleBlockedUntil) return false;

        encounteredMonster = targetMonsterData;
        m_currentEncounterId = encounterId;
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

        SceneManager.LoadScene(BattleSceneName); // 전투 씬으로 이동

        isTransitioning = false;
    }

    // ==========================================
    // [3] 전투 → 필드
    // ==========================================
    /// <summary>
    /// 승리: 몬스터를 쓰러뜨린 것으로 기록하고, 전투 후 HP를 저장합니다.
    /// partyHP: 파티 인덱스 → 전투 종료 시 HP
    /// </summary>
    public void OnBattleWon(Dictionary<int, int> partyHP)
    {
        if (!string.IsNullOrEmpty(m_currentEncounterId)) m_defeatedEncounters.Add(m_currentEncounterId);

        foreach (KeyValuePair<int, int> pair in partyHP)
        {
            if (pair.Key < 0 || pair.Key >= m_partyHP.Length) continue;
            int maxHP = partyMembers[pair.Key] != null ? partyMembers[pair.Key].maxHealth : pair.Value;
            m_partyHP[pair.Key] = Mathf.Clamp(pair.Value > 0 ? pair.Value : reviveHPAfterVictory, 0, maxHP);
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
