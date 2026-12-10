using UnityEngine;

/// <summary>데미지 종류. 룬처럼 "특정 공격만 강화"하는 효과가 이 값으로 대상을 고릅니다.</summary>
public enum DamageSource
{
    Attack,      // 아군 일반 공격
    Skill,       // 아군 스킬
    Counter,     // 패링 반격·협공
    FreeAim,     // 자유 조준 사격
    EnemyAttack  // 적의 공격
}

/// <summary>
/// 전투 데미지 계산을 한곳에 모읍니다. (기획: 아군 공격은 방어 무시 트루 데미지, 적 공격은 방어력으로 감소)
///  - 주는 쪽: Outgoing = 공격력 × 배율 (최소 1) → 룬 배율 → (치명타 판정 시 × 1.5)
///  - 받는 쪽: Incoming = 아군이면 데미지 × 100 / (방어력 + 100) (최소 1)
/// </summary>
public static class BattleDamage
{
    public const float CriticalMultiplier = 1.5f;

    public static int Outgoing(UnitController attacker, float multiplier, DamageSource source)
    {
        if (attacker == null) return 0;
        int damage = BaseDamage(attacker.EffectivePower, multiplier);
        return RuneEffects.Apply(attacker, source, damage);
    }

    public static int Outgoing(UnitController attacker, float multiplier, DamageSource source, out bool isCritical)
    {
        int damage = Outgoing(attacker, multiplier, source);
        isCritical = attacker != null && attacker.isPlayer && damage > 0 && attacker.critChance > 0f && Random.value < attacker.critChance;
        if (isCritical)
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * CriticalMultiplier));
        return damage;
    }

    internal static int BaseDamage(float power, float multiplier) => Mathf.Max(1, Mathf.RoundToInt(power * multiplier));

    public static int Incoming(UnitController defender, int damage)
    {
        if (defender == null) return damage;
        float reductionRate = defender.DefenseReductionRate;
        if (!defender.isPlayer && defender.defense <= 0f && reductionRate <= 0f) return damage;

        float effectiveDefense = defender.defense > 0f
            ? defender.defense * (1f - reductionRate)
            : -reductionRate * 100f;
        float damageScale = 100f / Mathf.Max(1f, effectiveDefense + 100f);
        return Mathf.Max(1, Mathf.RoundToInt(damage * damageScale));
    }
}
