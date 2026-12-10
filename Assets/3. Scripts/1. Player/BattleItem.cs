using UnityEngine;

public enum BattleItemType
{
    HealPotion = 0,
    RevivePotion = 1,
    ManaPotion = 2
}

/// <summary>
/// 전투에서 사용할 수 있는 포션 아이템 메타데이터와 설명을 제공합니다.
/// </summary>
public static class BattleItemCatalog
{
    public static readonly BattleItemType[] AllTypes =
    {
        BattleItemType.HealPotion,
        BattleItemType.RevivePotion,
        BattleItemType.ManaPotion
    };

    public static string GetDisplayName(BattleItemType type) => type switch
    {
        BattleItemType.HealPotion => "회복포션",
        BattleItemType.RevivePotion => "부활포션",
        BattleItemType.ManaPotion => "마나포션",
        _ => string.Empty
    };

    public static string GetDescription(BattleItemType type) => type switch
    {
        BattleItemType.HealPotion => "아군 1명의 체력을 최대 체력의 50% 회복",
        BattleItemType.RevivePotion => "쓰러진 아군을 최대 체력의 30%로 부활",
        BattleItemType.ManaPotion => "아군 1명의 AP를 5 회복",
        _ => string.Empty
    };

    public static bool TargetsDeadAlly(BattleItemType type) => type == BattleItemType.RevivePotion;

    public static Color GetAccentColor(BattleItemType type) => type switch
    {
        BattleItemType.HealPotion => new Color(0.42f, 0.90f, 0.56f, 1f),
        BattleItemType.RevivePotion => new Color(1f, 0.82f, 0.38f, 1f),
        BattleItemType.ManaPotion => new Color(0.45f, 0.78f, 1f, 1f),
        _ => Color.white
    };
}
