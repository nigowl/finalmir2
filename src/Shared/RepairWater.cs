public static class RepairWater
{
    public const string Name = "修复神水";
    public const short Shape = 1002;
    public const uint Price = 10000;
    public const string Description = "修复全身已穿装备，补满当前耐久且不降低上限；禁止特殊修理的装备除外。英雄窗口打开时用于英雄。";
    public static bool IsItem(ItemInfo item) => item?.Type == ItemType.Scroll && item.Shape == Shape;
    public static bool Supports(UserItem item) => item?.Info is { IsEquipment: true, Durability: > 0 } info &&
        info.Type is not (ItemType.Mount or ItemType.Torch) && !MagicBloodStone.IsStone(info) && item.MaxDura > 0;
}
