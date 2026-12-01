using UnityEngine;

public class UnitController : MonoBehaviour
{
    // ==========================================
    // [변수 선언부]
    // ==========================================
    [Header("유닛 정보")]
    public string unitName;
    public int maxHP;
    public int currentHP;
    public int defense;
    public int maxAP;
    public int currentAP;
    public int power;
    public bool isPlayer;

    [Header("시각 모델 생성용")]
    private GameObject spawnedVisualModel;

    [Header("위치 정보")]
    public Vector3 originalPosition;

    [Header("턴 및 렌더링 정보")]
    public Sprite unitPortrait;
    public float speed = 100f;
    public float currentActionValue;

    [Header("UI 연동")]
    private PlayerStatusUI myStatusUI;

    /// <summary>적 유닛일 때 셋업에 쓰인 데이터 (공격 패턴 목록 등). 아군이면 null</summary>
    public EnemyDataSO EnemyData { get; private set; }

    // ==========================================
    // [1] 데이터 셋업 및 초기화
    // ==========================================
    public void Setup(PlayerDataSO data) => Setup(data, data.currentHealth);

    /// <summary>전투를 넘어 유지되는 HP(GameManager 보관)로 아군 유닛을 셋업합니다.</summary>
    public void Setup(PlayerDataSO data, int startHP)
    {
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
        unitPortrait = data.playerturnSprite;

        InitializeActionValue();
        SpawnVisualModel(data.playerPrefab);
    }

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
        unitPortrait = data.monsterturnSprite;

        InitializeActionValue();
        SpawnVisualModel(data.monsterPrefab);

        // ==========================================
        // [추가] 적 데이터 셋업 시 중앙 체력바 UI 초기화
        // ==========================================
        if (BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.SetupEnemyHPBar(maxHP, currentHP);
        }
    }

    /// <summary>
    /// 빈 깡통 위치에 실제 캐릭터 모델을 생성하여 부착하는 보조 함수
    /// </summary>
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
            Debug.LogError($"{unitName}의 데이터에 3D 모델 프리팹이 비어있습니다.");
        }
    }

    public void LinkUI(PlayerStatusUI ui)
    {
        myStatusUI = ui;
        if (myStatusUI != null)
        {
            myStatusUI.SetupUI(unitPortrait, maxHP, currentHP, maxAP, currentAP, unitName);
        }
    }

    public void InitializeActionValue()
    {
        if (speed <= 0) speed = 1f;
        currentActionValue = 10000f / speed;
    }

    // ==========================================
    // [2] 전투 상태 변화 처리 (피격, 스킬 소모)
    // ==========================================
    public bool TakeDamage(int damage)
    {
        int finalDamage = damage;

        if (isPlayer)
        {
            float damageReduction = 100f / (defense + 100f);
            finalDamage = Mathf.RoundToInt(damage * damageReduction);
            if (finalDamage <= 0) finalDamage = 1;
        }

        currentHP -= finalDamage;
        Debug.Log($"{unitName}이(가) {finalDamage}의 데미지를 입었습니다. (남은 체력: {currentHP})");

        // 플레이어일 경우 개별 상태창 UI 업데이트
        if (myStatusUI != null) myStatusUI.UpdateHP(currentHP);

        // ==========================================
        // [추가] 적일 경우 중앙 체력바 UI 업데이트 및 숨김 처리
        // ==========================================
        if (!isPlayer && BattleUIManager.Instance != null)
        {
            BattleUIManager.Instance.UpdateEnemyHPBar(currentHP);

            if (currentHP <= 0)
            {
                BattleUIManager.Instance.HideEnemyHPBar();
            }
        }

        if (currentHP <= 0)
        {
            currentHP = 0;
            return true;
        }
        return false;
    }

    /// <summary>AP를 얻습니다. (일반 공격, 패링 성공 시) 최대치를 넘지 않습니다.</summary>
    public void GainAP(int amount)
    {
        if (amount <= 0) return;
        currentAP = Mathf.Min(currentAP + amount, maxAP);
        if (myStatusUI != null) myStatusUI.UpdateAP(currentAP);
    }

    public bool ConsumeAP(int amount)
    {
        if (currentAP >= amount)
        {
            currentAP -= amount;
            if (myStatusUI != null) myStatusUI.UpdateAP(currentAP);
            return true;
        }

        Debug.Log($"{unitName}의 행동력(AP)이 부족합니다.");
        return false;
    }
}