using System.Collections.Generic;
using UnityEngine;

public enum RuneType
{
    None = 0,
    Counter = 1,
    Impact = 2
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
