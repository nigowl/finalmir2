// 宠物等级沿用原宠物模板编号持久化，不增加第二套角色/物品存档。
public static class PetCompanions
{
    public const int MaxLevel = 9;
    public const string PetScript = "Companions/MengchongPetStore", MountScript = "Companions/MengchongStable";
    public const string MountName = "青骢马";
    public const string PetFragment = "宠物碎片", MountFragment = "坐骑碎片";
    public static readonly string[] PetNames = ["灵鸡", "梅花鹿", "小香猪", "绒毛小鸡", "虎斑猫", "蓝帽骷髅", "白豚宝宝", "小卫士", "小黑猫", "幼翼龙", "圣火精灵", "小雪人", "青蛙", "蓝帽灵猴", "紫羽灵鸟", "赤耳灵狐", "药师灵鼠", "银纹小猫", "银甲骷髅", "迷你石魔"];
    public static readonly string[] MountNames = ["碧纹虎", "赤纹虎", "暗影豹", "金钱豹", "玄纹虎", "夜蓝虎", "雪纹虎", "霜牙狼", "苍影狼", "棕鬃狼", "墨影狼", "雪原狼", "银甲战狮", "玄甲战狮", "白龙马", "夜行龙驹", "紫甲战虎", "青甲战虎", "青鬃马", "银鬃马", "乌骓马", "银甲龙驹", "冰晶龙驹", "白甲龙驹", "玄甲战虎", "玉角龙驹", "紫焰龙驹", "铁甲战虎", "银甲战虎", "玄甲战狼", "蓝甲战狼", "寒霜兽", "银甲圣驹", "碧甲战驹", "银铠巨犀", "幽翼魔龙", "重甲战象", "玄甲战象", "冰焰虎", "幽影虎", "赤鞍骏马", "紫鞍骏马", "蓝鞍骏马", "碧甲灵鹿", "雷角神鹿", "霜角神鹿", "幽蓝灵狐"];
    public static int Family(IntelligentCreatureType type) => (byte)type >= 40 && ((byte)type - 40) / 10 < PetNames.Length && ((byte)type - 40) % 10 < MaxLevel ? ((byte)type - 40) / 10 : -1;
    public static bool IsPet(IntelligentCreatureType type) => Family(type) >= 0;
    public static int Level(IntelligentCreatureType type) => IsPet(type) ? ((byte)type - 40) % 10 + 1 : 0;
    public static IntelligentCreatureType Type(int family, int level)
    {
        if (family < 0 || family >= PetNames.Length || level is < 1 or > MaxLevel) throw new ArgumentOutOfRangeException();
        return (IntelligentCreatureType)(40 + family * 10 + level - 1);
    }
    public static string Name(IntelligentCreatureType type) => IsPet(type) ? PetNames[Family(type)] : "拾取宠物";
    public static int PickupRange(IntelligentCreatureType type) => IsPet(type) ? 6 + Level(type) : 0;
    public static ushort MoveMilliseconds(IntelligentCreatureType type) => (ushort)(IsPet(type) ? (520 - Level(type) * 40) / 2 : 400);
    public static int PickupMilliseconds(IntelligentCreatureType type) => IsPet(type) ? (1100 - Level(type) * 100) / 2 : 1000;
    public static Stats Bonus(IntelligentCreatureType type) => IsPet(type) ? new Stats { [Stat.HP] = Level(type) * 10, [Stat.MP] = Level(type) * 5 } : new Stats();
    public static uint UpgradeCost(int level) => checked((uint)(level * 10000));
    public static ushort UpgradeFragments(int level) => checked((ushort)(level * 10));
    public static int RecoveryPerSecond(int level) => level is >= 1 and <= MaxLevel ? level * 5 : 0;
    public static decimal FragmentDropPercent(int monsterLevel) => Math.Clamp(.2m + monsterLevel * .05m, .2m, 5m);
    public static ushort PetImage(int family) => (ushort)(family == 0 ? Monster.Hen : family == 1 ? Monster.Deer : (Monster)(10000 + family - 2));
    public static int PetIcon(int family) => family == 0 ? 501 : family == 1 ? 500 : 500 + Math.Min(14, family - 2);
    public static uint PetPrice(int family) => checked(20000u + (uint)family * 10000u);
    public static uint PetSellPrice(IntelligentCreatureType type) => (PetPrice(Family(type)) + (uint)(Level(type) * (Level(type) - 1) / 2 * 10000)) / 2;
    public static string MountItemName(int level, int family = -1) => (family < 0 ? MountName : MountNames[family]) + "·" + level + "阶";
    public static int MountLevel(ItemInfo item)
    {
        if (item?.Type != ItemType.Mount || item.Name.Length < 4 || item.Name[^3] != '·' || item.Name[^1] != '阶' || item.Name[^2] is < '1' or > '9') return 0;
        // 原青骢马编号和外观保留，新品种按实际素材编号校验，不能只凭名称冒充进阶坐骑。
        var family = item.Shape;
        if (family < 0 || family >= MountNames.Length) return 0;
        var name = item.Name.AsSpan(0, item.Name.Length - 3);
        return name.SequenceEqual(MountNames[family].AsSpan()) || family == 0 && name.SequenceEqual(MountName.AsSpan()) ? item.Name[^2] - '0' : 0;
    }
    public static string NextMountName(ItemInfo item) => MountItemName(MountLevel(item) + 1, item.Name.StartsWith(MountName + "·", StringComparison.Ordinal) ? -1 : item.Shape);
    public static string Description(IntelligentCreatureType type) => $"{Level(type)}级 · 拾取间隔{PickupMilliseconds(type) / 1000.0:0.##}秒\n移动间隔{MoveMilliseconds(type) / 1000.0:0.00}秒 · 拾取范围{PickupRange(type)}格\n生命+{Level(type) * 10}，魔力+{Level(type) * 5}\n每秒恢复生命、魔力各{RecoveryPerSecond(Level(type))}点";
}
