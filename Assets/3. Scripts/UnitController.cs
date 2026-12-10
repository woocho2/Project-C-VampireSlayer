using UnityEngine;

public enum BattlePopupKind
{
    Damage = 0,
    Critical = 1,
    Burn = 2,
    Bleed = 3,
    Heal = 4,
    Mana = 5,
    Parry = 6,
    Dodge = 7
}

/// <summary>
/// 전투 씬의 유닛 한 칸 (아군/적 스테이션에 붙어 있음).
/// 데이터(PlayerDataSO / EnemyDataSO)로 셋업되면 스탯을 복사하고, 스테이션 아래에 모델을 생성합니다.
/// HP/AP 변화와 아군 상태창 갱신을 담당합니다. 적 HP 바는 HealthChanged 이벤트를 받는 BattleUIManager가 갱신합니다.
/// </summary>
public class UnitController : MonoBehaviour
{
    [Header("유닛 정보")]
    public string unitName;
    public int maxHP;
    public int currentHP;
    public float defense;
    public int maxAP;
    public int currentAP;
    public float power;
    [Range(0f, 1f)] public float critChance;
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

    /// <summary>HP가 바뀔 때마다 호출됩니다. (적 HP 바 등 UI가 구독)</summary>
    public event System.Action<UnitController> HealthChanged;
    /// <summary>버프·디버프 상태가 바뀔 때마다 호출됩니다.</summary>
    public event System.Action<UnitController> StatusChanged;

    private const float ShockSpeedMultiplier = 0.8f; // 감전 시 속도 20% 감소
    private int burnDamage;
    private int burnTurns;
    private int bleedTurns;
    private float bleedDefenseReduction;
    private float bleedMaxHpRatio;
    private int shockTurns;
    private int confusionTurns;
    private float attackBuffRatio;
    private int attackBuffTurns;
    private bool m_attackBuffFresh;
    private int regenTurns;
    private float regenMaxHpRatio;

    public bool IsShocked => shockTurns > 0;
    public bool IsBleeding => bleedTurns > 0;
    public bool IsConfused => confusionTurns > 0;
    public int BurnTurns => burnTurns;
    public int BleedTurns => bleedTurns;
    public int ShockTurns => shockTurns;
    public int ConfusionTurns => confusionTurns;
    public int AttackBuffTurns => attackBuffTurns;
    public int RegenTurns => regenTurns;
    public float EffectivePower => power * (1f + attackBuffRatio);
    public float DefenseReductionRate => bleedTurns > 0 ? bleedDefenseReduction : 0f;

    public string FormatStatusTags()
    {
        var tags = new System.Collections.Generic.List<string>(6);
        if (attackBuffTurns > 0)
            tags.Add($"<color=#E6C273>공격+{Mathf.RoundToInt(attackBuffRatio * 100f)}% {attackBuffTurns}</color>");
        if (regenTurns > 0)
            tags.Add($"<color=#6BE0A8>재생 {regenTurns}</color>");
        if (burnTurns > 0)
            tags.Add($"<color=#FF7A4D>화상 {burnTurns}</color>");
        if (bleedTurns > 0)
            tags.Add($"<color=#E84A5F>출혈 {bleedTurns}</color>");
        if (shockTurns > 0)
            tags.Add($"<color=#5CC8FF>감전 {shockTurns}</color>");
        if (confusionTurns > 0)
            tags.Add($"<color=#C68EFF>혼란 {confusionTurns}</color>");
        return tags.Count > 0 ? string.Join("  ·  ", tags) : string.Empty;
    }

    private void NotifyStatusChanged()
    {
        if (myStatusUI != null) myStatusUI.UpdateStatuses(this);
        StatusChanged?.Invoke(this);
    }

    internal float BaseActionValue => 10000f / Mathf.Max(1f, speed);
    public float FullActionValue => IsShocked ? BaseActionValue / ShockSpeedMultiplier : BaseActionValue;

    /// <summary>패링 성공 시 얻는 AP (캐릭터 데이터 값, 적은 0)</summary>
    public int ApGainOnParry => PlayerData != null ? PlayerData.apGainOnParry : 0;

    /// <summary>쓰러지는 모션이 재생 중인지. BattleManager가 끝날 때까지 기다렸다가 결과를 표시합니다.</summary>
    public bool IsPlayingDeath { get; private set; }
    private bool m_deathStarted;

    private GameObject spawnedVisualModel;
    private PlayerStatusUI myStatusUI;

    // ==========================================
    // [1] 셋업
    // ==========================================
    public void Setup(PlayerDataSO data) => Setup(data, data.currentHealth);

    /// <summary>아군 셋업. startHP는 전투를 넘어 유지되는 HP(GameManager 보관)입니다.</summary>
    public void Setup(PlayerDataSO data, int startHP, int level = 1)
    {
        PlayerData = data;
        unitName = data.playerName;
        ApplyPlayerStats(level, clampToHp: startHP);
        maxAP = data.maxAP;
        currentAP = data.currentAP;
        isPlayer = true;

        originalPosition = transform.position;
        unitPortrait = data.FacePortrait;

        InitializeActionValue();
        SpawnVisualModel(data.playerPrefab);
    }

    /// <summary>개발자 레벨업 등으로 스탯이 바뀌었을 때 전투 중인 아군 스탯·UI를 즉시 동기화합니다.</summary>
    public void RefreshPlayerStatsFromGameManager(bool healAliveToFull = false)
    {
        if (!isPlayer || PlayerData == null) return;
        int level = GameManager.Instance != null ? GameManager.Instance.PartyLevel : 1;
        int targetHp = healAliveToFull && currentHP > 0 ? int.MaxValue : currentHP;
        ApplyPlayerStats(level, clampToHp: targetHp);
        if (myStatusUI != null)
            myStatusUI.SetupUI(unitPortrait, maxHP, currentHP, maxAP, currentAP, unitName);
        HealthChanged?.Invoke(this);
    }

    private void ApplyPlayerStats(int level, int clampToHp)
    {
        GameManager gm = GameManager.Instance;
        maxHP = gm != null ? gm.GetMaxHealth(PlayerData) : PlayerData.MaxHealthAtLevel(level);
        currentHP = clampToHp == int.MaxValue ? maxHP : Mathf.Clamp(clampToHp, 0, maxHP);
        defense = gm != null ? gm.GetDefense(PlayerData) : PlayerData.DefenseAtLevel(level);
        power = gm != null ? gm.GetAttack(PlayerData) : PlayerData.AttackAtLevel(level);
        critChance = gm != null ? gm.GetCritChance(PlayerData) : PlayerData.ComputeCritChance(PlayerData.baseLuck);
        speed = gm != null ? gm.GetSpeed(PlayerData) : PlayerData.baseSpeed;
    }

    /// <summary>적 셋업. 전투마다 최대 체력으로 시작합니다.</summary>
    public void Setup(EnemyDataSO data)
    {
        EnemyData = data;
        unitName = data.monsterName;
        maxHP = data.maxHealth;
        currentHP = maxHP;
        defense = data.defense;
        maxAP = 0;
        currentAP = 0;
        power = data.power;
        speed = data.baseSpeed;
        isPlayer = false;

        originalPosition = transform.position;
        unitPortrait = data.FacePortrait;

        InitializeActionValue();
        SpawnVisualModel(data.monsterPrefab);
        EnsureBattleHitbox();
    }

    /// <summary>
    /// 전투 적 모델에 히트스캔용 콜라이더가 없으면 렌더러 크기에 맞춰 몸통 캡슐 콜라이더를 자동으로 붙입니다.
    /// 프리팹에 부위별 콜라이더를 직접 배치한 경우에는 그 콜라이더를 그대로 사용합니다.
    /// </summary>
    private void EnsureBattleHitbox()
    {
        Collider[] existing = GetComponentsInChildren<Collider>(false);
        foreach (Collider col in existing)
        {
            if (col != null && col.enabled && !col.isTrigger) return;
        }

        Bounds localBounds = new Bounds(new Vector3(0f, 1.0f, 0f), new Vector3(0.9f, 2.0f, 0.9f));
        if (spawnedVisualModel != null)
        {
            Renderer[] renderers = spawnedVisualModel.GetComponentsInChildren<Renderer>(false);
            bool hasBounds = false;
            foreach (Renderer r in renderers)
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                Bounds b = r.bounds;
                if (b.size.sqrMagnitude < 0.0001f) continue;

                Vector3 center = transform.InverseTransformPoint(b.center);
                Vector3 extents = transform.InverseTransformVector(b.extents);
                extents = new Vector3(Mathf.Abs(extents.x), Mathf.Abs(extents.y), Mathf.Abs(extents.z));
                Bounds transformed = new Bounds(center, extents * 2f);
                if (!hasBounds)
                {
                    localBounds = transformed;
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(transformed);
                }
            }
        }

        var hitboxGo = new GameObject("BattleHitbox");
        hitboxGo.transform.SetParent(transform, false);
        hitboxGo.layer = gameObject.layer;

        var capsule = hitboxGo.AddComponent<CapsuleCollider>();
        float height = Mathf.Clamp(localBounds.size.y, 1.0f, 4.5f);
        float radius = Mathf.Clamp(Mathf.Max(localBounds.size.x, localBounds.size.z) * 0.42f, 0.35f, 1.2f);
        capsule.direction = 1;
        capsule.height = Mathf.Max(height, radius * 2f);
        capsule.radius = radius;
        capsule.center = new Vector3(localBounds.center.x, Mathf.Max(localBounds.center.y, capsule.height * 0.5f), localBounds.center.z);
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
        if (myStatusUI != null)
        {
            myStatusUI.SetupUI(unitPortrait, maxHP, currentHP, maxAP, currentAP, unitName);
            myStatusUI.UpdateStatuses(this);
        }
    }

    /// <summary>행동을 마친 유닛의 행동값을 다시 채웁니다. (속도가 빠를수록 작음 = 다음 차례가 빨리 옴)</summary>
    public void InitializeActionValue()
    {
        if (speed <= 0) speed = 1f;
        currentActionValue = FullActionValue;
    }

    internal void ResetAfterTurn()
    {
        if (shockTurns > 0) shockTurns--;
        if (bleedTurns > 0)
        {
            bleedTurns--;
            if (bleedTurns == 0)
            {
                bleedDefenseReduction = 0f;
                bleedMaxHpRatio = 0f;
            }
        }
        if (m_attackBuffFresh)
        {
            m_attackBuffFresh = false;
        }
        else if (attackBuffTurns > 0)
        {
            attackBuffTurns--;
            if (attackBuffTurns == 0) attackBuffRatio = 0f;
        }
        InitializeActionValue();
        NotifyStatusChanged();
    }

    internal void ApplyBurn(int damage, int turns)
    {
        burnDamage = damage;
        burnTurns = turns;
        NotifyStatusChanged();
    }

    internal int ConsumeBurnDamage()
    {
        if (burnTurns <= 0) return 0;
        burnTurns--;
        NotifyStatusChanged();
        return burnDamage;
    }

    internal void ApplyBleed(int turns, float defenseReduction, float maxHpDamageRatio)
    {
        if (turns <= 0) return;
        bleedTurns = Mathf.Max(bleedTurns, turns);
        bleedDefenseReduction = Mathf.Max(bleedDefenseReduction, defenseReduction);
        bleedMaxHpRatio = Mathf.Max(bleedMaxHpRatio, maxHpDamageRatio);
        NotifyStatusChanged();
    }

    internal int ConsumeBleedDamage()
    {
        if (bleedTurns <= 0) return 0;
        return Mathf.Max(1, Mathf.RoundToInt(maxHP * bleedMaxHpRatio));
    }

    internal void ApplyShock(int turns = 3)
    {
        if (turns <= 0) return;
        bool wasShocked = IsShocked;
        shockTurns = Mathf.Max(shockTurns, turns);
        if (!wasShocked)
            currentActionValue /= ShockSpeedMultiplier;
        NotifyStatusChanged();
    }

    internal void ApplyAttackBuff(float ratio, int turns)
    {
        if (ratio <= 0f || turns <= 0) return;
        attackBuffRatio = Mathf.Max(attackBuffRatio, ratio);
        attackBuffTurns = Mathf.Max(attackBuffTurns, turns);
        m_attackBuffFresh = true;
        NotifyStatusChanged();
    }

    internal void ApplyRegen(int turns, float maxHpRatio)
    {
        if (turns <= 0 || maxHpRatio <= 0f) return;
        regenTurns = Mathf.Max(regenTurns, turns);
        regenMaxHpRatio = Mathf.Max(regenMaxHpRatio, maxHpRatio);
        NotifyStatusChanged();
    }

    internal int ConsumeRegenHeal()
    {
        if (regenTurns <= 0) return 0;
        regenTurns--;
        int amount = Mathf.Max(1, Mathf.RoundToInt(maxHP * regenMaxHpRatio));
        if (regenTurns == 0) regenMaxHpRatio = 0f;
        int healed = Heal(amount);
        NotifyStatusChanged();
        return healed;
    }

    internal void ApplyConfusion(int turns)
    {
        if (turns <= 0) return;
        confusionTurns = Mathf.Max(confusionTurns, turns);
        NotifyStatusChanged();
    }

    /// <summary>행동 턴 시작 시 혼란을 1턴 차감하고, 50% 확률로 행동을 건너뛸지 반환합니다.</summary>
    internal bool TryConsumeConfusionSkip()
    {
        if (confusionTurns <= 0) return false;
        confusionTurns--;
        NotifyStatusChanged();
        return Random.value < 0.5f;
    }

    public int Heal(int amount)
    {
        if (currentHP <= 0 || amount <= 0) return 0;
        int actual = Mathf.Min(amount, Mathf.Max(0, maxHP - currentHP));
        if (actual <= 0) return 0;
        currentHP += actual;
        if (myStatusUI != null) myStatusUI.UpdateHP(currentHP);
        HealthChanged?.Invoke(this);
        BattleUIManager.Instance?.ShowWorldPopup(this, $"+{actual}", BattlePopupKind.Heal);
        return actual;
    }

    public bool Revive(int healAmount)
    {
        if (currentHP > 0) return false;
        m_deathStarted = false;
        IsPlayingDeath = false;
        StopAllCoroutines();

        currentHP = Mathf.Clamp(Mathf.Max(1, healAmount), 1, maxHP);
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isActiveAndEnabled)
        {
            anim.speed = 1f;
            anim.Rebind();
            anim.Update(0f);
        }

        InitializeActionValue();
        if (myStatusUI != null) myStatusUI.UpdateHP(currentHP);
        HealthChanged?.Invoke(this);
        BattleUIManager.Instance?.ShowWorldPopup(this, $"+{currentHP}", BattlePopupKind.Heal);
        BattleManager.Instance?.RefreshTurnOrder();
        return true;
    }

    // ==========================================
    // [2] HP / AP
    // ==========================================
    /// <summary>데미지를 받습니다. 감소 계산은 BattleDamage.Incoming. 쓰러지면 true를 반환합니다.</summary>
    public bool TakeDamage(int damage) => TakeDamage(damage, ignoreDefense: false, isCritical: false, overrideKind: null);

    public bool TakeDamage(int damage, bool ignoreDefense) =>
        TakeDamage(damage, ignoreDefense, isCritical: false, overrideKind: null);

    public bool TakeDamage(int damage, bool ignoreDefense, bool isCritical, BattlePopupKind? overrideKind = null)
    {
        int finalDamage = ignoreDefense ? Mathf.Max(1, damage) : BattleDamage.Incoming(this, damage);

        currentHP -= finalDamage;
        Debug.Log($"{unitName}이(가) {finalDamage}의 데미지를 입었습니다. (남은 체력: {currentHP})");

        BattlePopupKind kind = overrideKind ?? (isCritical ? BattlePopupKind.Critical : BattlePopupKind.Damage);
        string label = kind == BattlePopupKind.Critical ? $"CRIT! {finalDamage}"
            : kind == BattlePopupKind.Burn ? $"화상 {finalDamage}"
            : kind == BattlePopupKind.Bleed ? $"출혈 {finalDamage}"
            : finalDamage.ToString();
        BattleUIManager.Instance?.ShowWorldPopup(this, label, kind);

        BattleManager.Instance?.RecordDamageTaken(this, finalDamage);

        if (myStatusUI != null) myStatusUI.UpdateHP(currentHP);
        HealthChanged?.Invoke(this);

        if (currentHP <= 0)
        {
            currentHP = 0;
            bool isFinalEnemyKill = !isPlayer && BattleManager.Instance != null && BattleManager.Instance.AreAllEnemiesDefeated();
            if (isFinalEnemyKill)
            {
                // 마지막 적을 처치한 순간에는 즉시 쓰러뜨리지 않고 피격 이펙트와 정지 프레임을 유지합니다.
                BattleManager.Instance.TriggerFinalKillMoment(this);
            }
            else if (!m_deathStarted)
            {
                StartCoroutine(DeathRoutine());
            }
            return true;
        }
        return false;
    }

    /// <summary>사망 모션이 끝날 때까지 재생하고 마지막 자세를 유지합니다.</summary>
    private System.Collections.IEnumerator DeathRoutine()
    {
        m_deathStarted = true;
        IsPlayingDeath = true;

        string deathState = isPlayer ? PlayerData?.deathState : EnemyData?.deathState;
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isActiveAndEnabled && !string.IsNullOrEmpty(deathState))
        {
            int hash = Animator.StringToHash(deathState);
            if (anim.HasState(0, hash))
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.speed = 1f;
                anim.CrossFadeInFixedTime(hash, 0.1f, 0, 0f);

                // CrossFade가 평가되기 전 프레임에는 이전 상태가 그대로 조회됩니다.
                float enterDeadline = Time.time + 0.5f;
                while (anim != null && anim.isActiveAndEnabled)
                {
                    AnimatorStateInfo state = anim.GetCurrentAnimatorStateInfo(0);
                    bool isDeathState = state.shortNameHash == hash || state.fullPathHash == hash;
                    if (isDeathState && state.normalizedTime >= 1f)
                    {
                        anim.speed = 0f;
                        break;
                    }
                    if (!isDeathState && Time.time >= enterDeadline) break;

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
