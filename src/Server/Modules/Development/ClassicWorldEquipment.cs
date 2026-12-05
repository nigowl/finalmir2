using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.ConsoleHost;

// 安装配方只生成版本快照；战斗仍只读取SQLite中的物品和套装定义。
public static class ClassicWorldEquipment
{
    public static (List<ItemInfo> Items, List<EquipmentSetDefinition> Sets, Dictionary<int, Dictionary<int, int>> Drops) Build(Envir world)
    {
        var added = new List<ItemInfo>(); var sets = new List<EquipmentSetDefinition>();
        var drops = new Dictionary<int, Dictionary<int, int>>(); var next = world.ItemIndex;
        ItemInfo Item(int id) => world.GetItemInfo(id) ?? throw new InvalidDataException($"经典套装缺少原素材物品：{id}");
        int New(string name, int model, RequiredClass role, int level, Stats stats, string lore)
        {
            var source = Item(model); var existing = world.ItemInfoList.SingleOrDefault(item => item.Name == name);
            if (existing != null)
            {
                if (existing.Type != source.Type || existing.RequiredClass != role || existing.RequiredType != RequiredType.Level || existing.RequiredAmount != level)
                    throw new InvalidDataException("套装物品名称已被其他定义使用：" + name);
                return existing.Index;
            }
            var item = new ItemInfo { Index = checked(++next), Name = name, Type = source.Type, Image = source.Image, Shape = source.Shape,
                Weight = source.Weight, Durability = source.Durability, RequiredClass = role, RequiredGender = RequiredGender.None,
                RequiredType = RequiredType.Level, RequiredAmount = (byte)level, StackSize = 1, Price = (uint)(level * 2000), Stats = stats, ToolTip = lore };
            ClassicWorldEquipmentArt.ApplyToNew(item);
            added.Add(item); return item.Index;
        }
        void Add(string name, IEnumerable<int> items, Stat main, int four, int six, int ac, int mac, bool theme = false)
        {
            var bonuses = new List<EquipmentSetBonus> { new() { Pieces = 4, Stats = new Stats { [main] = four } } };
            if (!theme)
            {
                bonuses.Add(new() { Pieces = 6, Stats = new Stats { [main] = six, [Stat.MaxAC] = ac, [Stat.MaxMAC] = mac } });
            }
            sets.Add(new() { Name = name, Items = items.Where(id => EquipmentSets.Supports(added.SingleOrDefault(item => item.Index == id) ?? Item(id))).Distinct().ToArray(), Bonuses = bonuses.ToArray() });
        }
        void Sources(IEnumerable<int> items, int chance, params string[] names)
        {
            foreach (var name in names)
            {
                var monster = world.MonsterInfoList.SingleOrDefault(monster => monster.Name == name)
                    ?? throw new InvalidDataException("缺少套装真实掉落源：" + name);
                if (!world.MapInfoList.Any(map => !map.NoFight && !map.NoDropMonster && map.Respawns.Any(spawn => spawn.Count > 0 && spawn.MonsterIndex == monster.Index)))
                    throw new InvalidDataException("套装来源没有实际刷新点：" + name);
                if (!drops.TryGetValue(monster.Index, out var rules)) drops[monster.Index] = rules = [];
                foreach (var id in items) rules[id] = Math.Min(rules.GetValueOrDefault(id, int.MaxValue), chance);
            }
        }
        var roles = new[] { RequiredClass.Warrior, RequiredClass.Wizard, RequiredClass.Taoist };
        var mainStats = new[] { Stat.MaxDC, Stat.MaxMC, Stat.MaxSC };
        var minStats = new[] { Stat.MinDC, Stat.MinMC, Stat.MinSC };
        var headModels = new[] { 603, 598, 600 }; var weaponModels = new[] { 244, 259, 274 };
        var braceletModels = new[] { 494, 495, 491 }; var ringModels = new[] { 427, 428, 429 }; var necklaceModels = new[] { 561, 559, 560 };
        var warmaHeads = new[] { "沃玛战盔", "沃玛法冠", "沃玛道冠" };
        int[][] warma = [[489, 423, 550], [493, 421, 556], [496, 422, 557]];
        int[][] zuma = [[494, 427, 561, 603, 244], [495, 428, 559, 259], [491, 429, 560, 272]];
        for (var role = 0; role < 3; role++)
        {
            var head = New(warmaHeads[role], headModels[role], roles[role], 26,
                new Stats { [Stat.MinAC] = 2, [Stat.MaxAC] = 3, [Stat.MinMAC] = 1, [Stat.MaxMAC] = 3, [mainStats[role]] = 1 }, "以精铁嵌入温润晶石，内衬柔革，适合长途征战。");
            var pieces = warma[role].Append(head).ToArray();
            Add(new[] { "沃玛战装", "沃玛法装", "沃玛道装" }[role], pieces, mainStats[role], 2, 0, 1, 1);
            Sources(pieces, 500, "沃玛教主", "白野猪");
            var zumaPieces = zuma[role].ToList();
            if (role > 0) zumaPieces.Add(New(role == 1 ? "祖玛法冠" : "祖玛道冠", headModels[role], roles[role], 35,
                new Stats { [Stat.MinAC] = 3, [Stat.MaxAC] = 4, [Stat.MinMAC] = 2, [Stat.MaxMAC] = 3, [mainStats[role]] = 2 }, "以古铜护住额角，细密纹路中嵌着暗色灵石。"));
            Add(new[] { "祖玛战装", "祖玛法装", "祖玛道装" }[role], zumaPieces, mainStats[role], 3, 1, 1, 1);
            Sources(zumaPieces, 700, "祖玛教主", "白野猪");
            var red = new[] { "圣战", "法神", "天尊" }[role];
            var redPieces = new[] {
                New(red + "头盔", headModels[role], roles[role], 40, new Stats { [Stat.MinAC] = 4, [Stat.MaxAC] = role == 0 ? 5 : 4, [Stat.MinMAC] = role == 0 ? 2 : 1, [Stat.MaxMAC] = role == 0 ? 3 : 2, [mainStats[role]] = 1 }, "护额以寒铁锻成，内刻古老符纹，历经风霜仍不失光泽。"),
                New(red + "项链", necklaceModels[role], roles[role], 40, new Stats { [minStats[role]] = role == 0 ? 3 : role == 1 ? 1 : 2, [mainStats[role]] = role == 0 ? 6 : 7 }, "银链垂着一枚古老徽记，细看可见岁月留下的刻痕。"),
                New(red + "手镯", braceletModels[role], roles[role], 40, new Stats { [Stat.MaxAC] = 1, [minStats[role]] = role == 1 ? 0 : role == 0 ? 2 : 1, [mainStats[role]] = role == 0 ? 3 : 4 }, "精铁与秘银交错成环，古朴纹饰沿着镯身蜿蜒。"),
                New(red + "戒指", ringModels[role], roles[role], 40, new Stats { [Stat.MaxMAC] = 1, [minStats[role]] = role == 0 ? 0 : role == 1 ? 1 : 2, [mainStats[role]] = role == 1 ? 6 : 7 }, "戒面封着一缕赤色微光，相传由踏过赤月之地的匠人留下。"), weaponModels[role] };
            Add(red + "套装", redPieces, mainStats[role], 4, 1, 2, 2);
            Sources(redPieces, 900, "赤月恶魔", "牛魔王");
            foreach (var level in new[] { 45, 50 })
            {
                var family = (level == 45 ? new[] { "苍月", "赤霄", "青冥" } : new[] { "星王", "皓月", "玄门" })[role];
                var piecesAtLevel = new[] {
                    New(family + (role == 0 ? "战盔" : role == 1 ? "法冠" : "道冠"), headModels[role], roles[role], level, new Stats { [Stat.MinAC] = 5, [Stat.MaxAC] = 6, [Stat.MinMAC] = 3, [Stat.MaxMAC] = 4, [mainStats[role]] = level == 45 ? 1 : 2 }, "精铁护额衬以锦缎，温润玉石嵌在中央，做工沉稳细致。"),
                    New(family + "项链", necklaceModels[role], roles[role], level, new Stats { [minStats[role]] = role == 0 ? (level == 45 ? 3 : 4) : role == 1 ? 1 : 2, [mainStats[role]] = role == 1 && level == 50 ? 9 : 8 }, "秘银链上垂着一枚星纹玉坠，石纹在光下若隐若现。"),
                    New(family + "手镯", braceletModels[role], roles[role], level, new Stats { [Stat.MaxAC] = 1, [minStats[role]] = 2, [mainStats[role]] = level == 45 ? 3 : 4 }, "玄铁镯身嵌入细密银线，转动时能见到云纹流转。"),
                    New(family + "戒指", ringModels[role], roles[role], level, new Stats { [Stat.MaxMAC] = 1, [minStats[role]] = 1, [mainStats[role]] = level == 45 ? 7 : 8 }, "以整块灵玉磨出戒面，素净外表下藏着层层星纹。"),
                    New(family + (role == 0 ? "战刃" : role == 1 ? "法杖" : "道扇"), weaponModels[role], roles[role], level,
                        new Stats { [Stat.MinDC] = role == 0 ? (level == 45 ? 12 : 14) : 5, [Stat.MaxDC] = role == 0 ? (level == 45 ? 34 : 38) : 12,
                            [minStats[role]] = role == 0 ? (level == 45 ? 12 : 14) : level == 45 ? 4 : 5, [mainStats[role]] = role == 0 ? (level == 45 ? 34 : 38) : role == 2 && level == 45 ? 11 : 12 }, "以百炼精铁为骨，玉石为引，刃口与纹饰皆经反复打磨。") };
                Add(family + "套装", piecesAtLevel, mainStats[role], 4, 2, 2, 2);
                Sources(piecesAtLevel, level == 45 ? 1100 : 1500, level == 45 ? "黄泉教主" : "赤月恶魔", "牛魔王");
            }
            var kunlun = world.ItemInfoList.Where(item => item.RequiredClass == roles[role] && item.Name.StartsWith("昆仑", StringComparison.Ordinal) && (EquipmentSets.Supports(item) || item.Type == ItemType.Weapon)).Select(item => item.Index).ToArray();
            Add(new[] { "昆仑套装", "蓬莱套装", "瀛洲套装" }[role], kunlun, mainStats[role], 5, 2, 3, 2);
            Sources(kunlun, 2500, "远古祖玛教主", "远古黄泉教主");
            var dragon = new[] { "冰龙", "金龙", "烛龙" }[role];
            var dragonPieces = new[] { New(dragon + (role == 0 ? "战盔" : role == 1 ? "法冠" : "道冠"), headModels[role], roles[role], 65,
                new Stats { [Stat.MinAC] = 6, [Stat.MaxAC] = 7, [Stat.MinMAC] = 3, [Stat.MaxMAC] = 4, [mainStats[role]] = 2 }, "龙纹沿护额盘绕，鳞片般的金属纹理细密而坚实。"),
                role == 0 ? 1379 : role == 1 ? 1381 : 1380, 529 + role, 465 + role, 588 + role };
            Add(dragon + "套装", dragonPieces, mainStats[role], 6, 2, 3, 3);
            Sources(dragonPieces, 4000, "远古祖玛教主", "远古黄泉教主");
        }
        for (var family = 0; family < 6; family++)
        {
            var items = new[] { 442 + family, 514 + family, 571 + family };
            Add(new[] { "紫狐", "赤狐", "青狐", "紫电", "赤电", "青电" }[family] + "套装", items, mainStats[family % 3], family < 3 ? 1 : 2, 0, 0, 0, true);
            Sources(items, 1200, "白野猪", "黄泉教主");
        }
        return (added, sets, drops);
    }
}
