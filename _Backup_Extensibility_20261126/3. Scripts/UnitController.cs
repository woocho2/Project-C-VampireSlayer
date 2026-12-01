using UnityEngine;

/// <summary>
/// 전투 씬의 유닛 한 칸 (아군/적 스테이션에 붙어 있음).
/// 데이터(PlayerDataSO / EnemyDataSO)로 셋업되면 스탯을 복사하고, 스테이션 아래에 모델을 생성합니다.
/// HP/AP 변화와 그에 따른 UI 갱신(아군 상태창, 적 HP 바)을 담당합니다.
/// </summary>
public class UnitController : MonoBehaviour
{
    [Header("유닛 정보")]
    public string unitName;
    public int maxHP;
    public int currentHP;
    public int defense;
    public int maxAP;
    public int currentAP;
    public int power;
    public bool isPlayer;

    [Header("위치")]
    [Tooltip("셋업 시점의 위치. 돌진·접근 후 이 자리로 돌아옵니다.")]
    public Vector3 originalPosition;

    [Header("턴")]
    public Sprite unitPortrait;
    [Tooltip("행동 속도. 행동값 = 10000 / 속도")]
    public float speed = 100f;
    [Tooltip("행동값: 가장 낮은 유닛이 다음 차례가 됩니다.")]
    public float currentActionValue;

    /// <summary>적 유닛일 때 셋업에 쓰인 데이터 (공격 패턴 목록 등). 아군이면 null</summary>
    public EnemyDataSO EnemyData { get; private set; }
    /// <summary>아군 유닛일 때 셋업에 쓰인 데이터 (스킬 모션 등). 적이면 null</summary>
    public PlayerDataSO PlayerData { get; private set; }

    [Header("쓰러짐 (적)")]
    [Tooltip("적의 HP가 0이 되면 재생할 애니메이터 상태 이름. 끝나면 쓰러진 자세로 멈춥니다.")]
    public string deathState = "Z_FallingBack";

    /// <summary>쓰러지는 모션이 재생 중인지. BattleManager가 끝날 때까지 기다렸다가 승리 화면을 띄웁니다.</summary>
    public bool IsPlayingDeath { get; private set; }
    private bool m_deathStarted;

    private GameObject spawnedVisualModel;
    private PlayerStatusUI myStatusUI;

    // ==========================================
    // [1] 셋업
    // ==========================================
    public void Setup(PlayerDataSO data) => Setup(data, data.currentHealth);

    /// <summary>아군 셋업. startHP는 전투를 넘어 유지되는 HP(GameManager 보관)입니다.</summary>
    public void Setup(PlayerDataSO data, int startHP)
    {
        PlayerData = data;
        unitName = data.playerName;
        maxHP = data.maxHealth;
        currentHP = Mathf.Clamp(startHP, 0, data.maxHealth);
        defense = data.defense;
        maxAP = data.maxAP;
        currentAP = data.currentAP;
        power = data.power;
        speed = data.baseSpeed;
        isPlayer = true;

        originalPosition = transform.position;
        unitPortrait = data.FacePortrait;

        InitializeActionValue();
        SpawnVisualModel(data.playerPrefab);
    }

    /// <summary>적 셋업. 전투마다 최대 체력으로 시작하고, 화면 상단 적 HP 바를 초기화합니다.</summary>
    public void Setup(EnemyDataSO data)
    {
        EnemyData = data;
        unitName = data.monsterName;
        maxHP = data.maxHealth;
        currentHP = maxHP;
        defense = 0;
        maxAP = 0;
        currentAP = 0;
        power = data.power;
        speed = data.baseSpeed;
        isPlayer = false;

        originalPosition = transform.position;
        unitPortrait = data.FacePortrait;

        InitializeActionValue();
        SpawnVisualModel(data.monsterPrefab);

        if (BattleUIManager.Instance != null) BattleUIManager.Instance.SetupEnemyHPBar(maxHP, currentHP, unitName);
    }

    /// <summary>스테이션 아래에 캐릭터 모델을 생성합니다. (기존 모델이 있으면 교체)</summary>
    private void SpawnVisualModel(GameObject prefab)
    {
        if (spawnedVisualModel != null) Destroy(spawnedVisualModel);

        if (prefab != null)
        {
            spawnedVisualModel = Instantiate(prefab, transform);
            spawnedVisualModel.transform.localPosition = Vector3.zero;
            spawnedVisualModel.transform.localRotation = Quaternion.identity;
        }
        else
        {
            Debug.LogError($"{unitName}의 데이터에 모델 프리팹이 비어 있습니다.");
        }
    }

    /// <summary>아군 하단 상태창과 연결하고 현재 값으로 채웁니다.</summary>
    public void LinkUI(PlayerStatusUI ui)
    {
        myStatusUI = ui;
        if (myStatusUI != null) myStatusUI.SetupUI(unitPortrait, maxHP, currentHP, maxAP, currentAP, unitName);
    }

    /// <summary>행동을 마친 유닛의 행동값을 다시 채웁니다. (속도가 빠를수록 작음 = 다음 차례가 빨리 옴)</summary>
    public void InitializeActionValue()
    {
        if (speed <= 0) speed = 1f;
        currentActionValue = 10000f / speed;
    }

    // ==========================================
    // [2] HP / AP
    // ==========================================
    /// <summary>데미지를 받습니다. 아군은 방어력으로 감소(최소 1). 쓰러지면 true를 반환합니다.</summary>
    public bool TakeDamage(int damage)
    {
        int finalDamage = damage;
        if (isPlayer)
        {
            float damageReduction = 100f / (defense + 100f);
            finalDamage = Mathf.Max(1, Mathf.RoundToInt(damage * damageReduction));
        }

        currentHP -= finalDamage;
        Debug.Log($"{unitName}이(가) {finalDamage}의 데미지를 입었습니다. (남은 체력: {currentHP})");

        if (myStatusUI != null) myStatusUI.UpdateHP(currentHP);

        if (!isPlayer && BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.UpdateEnemyHPBar(currentHP);
            if (currentHP <= 0) BattleUIManager.Instance.HideEnemyHPBar();
        }

        if (currentHP <= 0)
        {
            currentHP = 0;
            if (!isPlayer && !m_deathStarted) StartCoroutine(DeathRoutine());
            return true;
        }
        return false;
    }

    /// <summary>사망 모션이 끝날 때까지 재생하고 마지막 자세를 유지합니다.</summary>
    private System.Collections.IEnumerator DeathRoutine()
    {
        m_deathStarted = true;
        IsPlayingDeath = true;

        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isActiveAndEnabled && !string.IsNullOrEmpty(deathState))
        {
            int hash = Animator.StringToHash(deathState);
            if (anim.HasState(0, hash))
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.speed = 1f;
                anim.CrossFadeInFixedTime(hash, 0.1f, 0, 0f);

                yield return null;
                while (anim != null && anim.isActiveAndEnabled)
                {
                    AnimatorStateInfo state = anim.IsInTransition(0)
                        ? anim.GetNextAnimatorStateInfo(0)
                        : anim.GetCurrentAnimatorStateInfo(0);
                    if (state.shortNameHash != hash && state.fullPathHash != hash) break;
                    if (state.normalizedTime >= 1f)
                    {
                        anim.speed = 0f;
                        break;
                    }

                    yield return null;
                }
            }
            else
            {
                Debug.LogWarning($"[UnitController] {unitName}의 애니메이터에 쓰러짐 상태 '{deathState}'가 없습니다.", this);
            }
        }

        IsPlayingDeath = false;
    }

    internal int ApplyRuneDamageMultiplier(RuneType rune, int damage) =>
        GameManager.Instance?.IsRuneEquippedBy(rune, PlayerData) == true ? damage * 2 : damage;

    /// <summary>AP를 얻습니다. (일반 공격, 패링 성공 시) 최대치를 넘지 않습니다.</summary>
    public void GainAP(int amount)
    {
        if (amount <= 0) return;
        currentAP = Mathf.Min(currentAP + amount, maxAP);
        if (myStatusUI != null) myStatusUI.UpdateAP(currentAP);
    }

    /// <summary>AP를 소모합니다. 부족하면 소모하지 않고 false를 반환합니다.</summary>
    public bool ConsumeAP(int amount)
    {
        if (currentAP < amount)
        {
            Debug.Log($"{unitName}의 행동력(AP)이 부족합니다.");
            return false;
        }

        currentAP -= amount;
        if (myStatusUI != null) myStatusUI.UpdateAP(currentAP);
        return true;
    }
}
