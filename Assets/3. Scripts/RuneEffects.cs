using System.Collections.Generic;
using UnityEngine;

public enum RuneType
{
    None = 0,
    Counter = 1,
    Impact = 2,
    Shot = 3
}

/// <summary>
/// 룬 효과 표. 룬 하나 = "어떤 종류의 데미지를 몇 배로 하는지".
/// 새 룬 추가 = RuneType에 값을 넣고 아래 표에 한 줄 (데미지를 주는 쪽 코드는 고치지 않음)
/// </summary>
public static class RuneEffects
{
    private static readonly Dictionary<RuneType, (DamageSource source, float multiplier)> Table =
        new Dictionary<RuneType, (DamageSource, float)>
        {
            { RuneType.Counter, (DamageSource.Counter, 2f) }, // 패링 반격·협공
            { RuneType.Impact, (DamageSource.Attack, 2f) },   // 일반 공격
            { RuneType.Shot, (DamageSource.FreeAim, 2f) },    // 자유 조준 사격
        };

    public readonly struct StatBonus
    {
        public readonly int maxHealth;
        public readonly float power;
        public readonly float speedMultiplier;

        public StatBonus(int maxHealth = 0, float power = 0f, float speedMultiplier = 1f)
        {
            this.maxHealth = maxHealth;
            this.power = power;
            this.speedMultiplier = speedMultiplier;
        }
    }

    private static readonly Dictionary<RuneType, StatBonus> StatBonuses =
        new Dictionary<RuneType, StatBonus>
        {
            { RuneType.Counter, new StatBonus(maxHealth: 30) },      // 반격의 룬: 최대 체력 +30
            { RuneType.Impact,  new StatBonus(power: 2f) },          // 충격의 룬: 공격력 +2
            { RuneType.Shot,    new StatBonus(speedMultiplier: 1.1f) }, // 사격의 룬: 속도 +10%
        };

    public static readonly RuneType[] AllRunes =
    {
        RuneType.Counter,
        RuneType.Impact,
        RuneType.Shot
    };

    public static Color GetAccentColor(RuneType rune) => rune switch
    {
        RuneType.Counter => new Color(0.28f, 0.90f, 0.62f, 1f),
        RuneType.Impact => new Color(0.95f, 0.34f, 0.30f, 1f),
        RuneType.Shot => new Color(0.36f, 0.78f, 1f, 1f),
        _ => new Color(0.87f, 0.75f, 0.46f, 1f)
    };

    public static StatBonus GetStatBonus(RuneType rune) =>
        StatBonuses.TryGetValue(rune, out StatBonus bonus) ? bonus : new StatBonus(0, 0f, 1f);

    public static StatBonus GetStatBonus(IReadOnlyList<RuneType> runes)
    {
        int hp = 0;
        float atk = 0f;
        float spd = 1f;
        if (runes != null)
        {
            for (int i = 0; i < runes.Count; i++)
            {
                if (runes[i] == RuneType.None) continue;
                StatBonus b = GetStatBonus(runes[i]);
                hp += b.maxHealth;
                atk += b.power;
                spd *= b.speedMultiplier;
            }
        }
        return new StatBonus(hp, atk, spd);
    }

    public static string GetDisplayName(RuneType rune) => rune switch
    {
        RuneType.Counter => "반격의 룬",
        RuneType.Impact => "충격의 룬",
        RuneType.Shot => "사격의 룬",
        _ => string.Empty
    };

    public static string GetDescription(RuneType rune) => rune switch
    {
        RuneType.Counter => "패링 반격·협공 피해 2배 · 최대 체력 +30",
        RuneType.Impact => "일반 공격 피해 2배 · 공격력 +2",
        RuneType.Shot => "자유 조준 피해 2배 · 속도 +10%",
        _ => "장착된 룬 효과 없음"
    };

    /// <summary>공격자가 장착한 룬 중 이 데미지 종류에 해당하는 배율을 모두 곱합니다. (아군만 룬을 가짐)</summary>
    public static int Apply(UnitController attacker, DamageSource source, int damage)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || attacker == null || attacker.PlayerData == null) return damage;

        float multiplier = 1f;
        foreach (KeyValuePair<RuneType, (DamageSource source, float multiplier)> rune in Table)
        {
            if (rune.Value.source == source && gm.IsRuneEquippedBy(rune.Key, attacker.PlayerData))
                multiplier *= rune.Value.multiplier;
        }
        return Mathf.RoundToInt(damage * multiplier);
    }
}
