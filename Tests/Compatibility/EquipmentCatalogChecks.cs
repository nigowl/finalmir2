using System.Text.Json;
using Mir2.Management;
using Server.ConsoleHost;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class EquipmentCatalogChecks
{
    public static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var original = world.ItemInfoList.ToArray();
        var shop = world.PublicShopCatalog; var sets = world.EquipmentSets;
        var next = world.NextUserItemID;
        try
        {
            var common = new ItemInfo { Index = 99001, Name = "测试长袍（男）", ClassBased = true, Type = ItemType.Armour,
                Durability = 10000, Price = 100, RequiredGender = RequiredGender.Male };
            common.Stats[Stat.MaxAC] = 10;
            var family = new List<ItemInfo> { common };
            foreach (var role in Enum.GetValues<MirClass>())
            {
                using var bytes = new MemoryStream();
                using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) common.Save(writer);
                bytes.Position = 0;
                family.Add(new ItemInfo(new BinaryReader(bytes)) { Index = 99002 + (int)role, Name = common.Name + ((int)role + 1),
                    RequiredClass = (RequiredClass)(1 << (int)role) });
            }
            world.ItemInfoList.Clear(); world.ItemInfoList.AddRange(family); world.EquipmentSets = new(); world.PublicShopCatalog = null;
            var old = new UserItem(family[1]) { UniqueID = 123456, CurrentDura = 3210, MaxDura = 10000 };
            void Refresh() => EquipmentCatalog.Refresh(family, world.EquipmentSets, world.PublicShopCatalog);
            Refresh();
            check(family.Skip(1).All(item => item.CatalogItem == common), "完全相同的职业款没有归并");
            check(old.ItemIndex == 99002 && old.UniqueID == 123456 && old.CurrentDura == 3210, "归并改写已有资产");
            check(world.CreateFreshItem(family[1]).Info == common && world.CreateShopItem(family[2].CatalogItem, 7).Info == common &&
                world.CreateDropItem(family[3]).Info == common, "新奖励、货架或掉落仍产生重复职业款");
            check(world.CreateShopItem(family[2], 0).Info == family[2], "配方工具/原料样本被新装备归并改写");
            check(family.Skip(1).All(item => Functions.GetRealItem(common, 50, (MirClass)(item.Index - 99002), family) == item), "归并破坏原职业匹配");
            var quest = new QuestInfo { FixedRewards = [new() { Item = family[1], Count = 2 }, new() { Item = common }],
                SelectRewards = [new() { Item = family[1] }, new() { Item = family[2] }, new() { Item = family[2], Count = 2 }] };
            check(quest.EnabledFixedRewards.Sum(reward => reward.Count) == 3 && quest.EnabledSelectRewards.Count() == 2 &&
                quest.EnabledSelectRewards.All(reward => reward.Item == common), "奖励归并丢数量或保留重复选项");
            foreach (var mutate in new Action<ItemInfo>[] { item => item.Stats[Stat.MaxDC] = 3, item => item.Shape++, item => item.Bind = BindMode.DontSell,
                         item => item.Price++, item => item.Durability++, item => item.CanFastRun = true })
            {
                using var bytes = new MemoryStream(); using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) family[1].Save(writer);
                mutate(family[1]); Refresh(); check(family.All(item => item.CatalogAlias == null), "不同属性/外观/规则被误归并");
                bytes.Position = 0; family[1] = new(new BinaryReader(bytes)); world.ItemInfoList[1] = family[1];
            }
            family[1].TradingPrices = new() { ItemIndex = family[1].Index, Buy = 101 }; Refresh();
            check(family.All(item => item.CatalogAlias == null), "独立价格被归并覆盖"); family[1].TradingPrices = null;
            world.EquipmentSets = new() { Sets = [new() { Id = 1, Name = "测试", Items = [family[1].Index] }] }; Refresh();
            check(family.All(item => item.CatalogAlias == null), "归并破坏套装编号"); world.EquipmentSets = new();
            world.PublicShopCatalog = new() { Tabs = [new() { Id = 0, Name = "测试", Products = [new() { ItemIndex = common.Index }, new() { ItemIndex = family[1].Index }] }] };
            Refresh(); var catalog = JsonSerializer.Serialize(world.PublicShopCatalog);
            check(PublicShopCatalogRules.Current(world).Tabs[0].Products.Length == 1 && JsonSerializer.Serialize(world.PublicShopCatalog) == catalog,
                "公开商城未归并或读取改写已保存配置");
            world.PublicShopCatalog.Tabs[0].Products[1].PriceRate = 2; Refresh();
            check(family.All(item => item.CatalogAlias == null), "不同商城倍率被归并覆盖");
            world.PublicShopCatalog = null; Refresh();
            var rows = new ItemPriceSettings(null!, null!).Read();
            check(rows.Length == 1 && rows[0].Details.Contains("防御 0 - 10") && rows[0].Details.Any(line => line.Contains("耐久 10")), "悬浮属性未提供基础数值");
            family[2].Stats[Stat.MaxMC] = 8; Refresh();
            rows = new ItemPriceSettings(null!, null!).Read();
            check(rows.Length == 6 && rows[0].Details.Any(line => line.Contains("法师方案") && line.Contains("魔法 0 - 8")), "差异款或适配属性详情缺失");
            check(new ItemInfo { Name = "布衣（男）", Type = ItemType.Armour }.FriendlyName == "布甲" &&
                new ItemInfo { Name = "布衣（女）", Type = ItemType.Armour }.FriendlyName == "布衣", "男女基础衣服未使用不同名称");
            check(new ItemInfo { Name = "昆仑神圣轻剑(寶)1", Type = ItemType.Weapon, ClassBased = true, RequiredClass = RequiredClass.Warrior }.FriendlyName == "昆仑神圣战刃·宝阶",
                "阶数挡住武器器型归一化");
            check(new ItemInfo { Name = "魔血石（小）", Type = ItemType.Stone }.FriendlyName == "魔血石小型" &&
                new ItemInfo { Name = "青宝头盔（法师）", Type = ItemType.Helmet }.FriendlyName == "玄灵青宝头盔", "装备规格或职业字样仍带括号");
        }
        finally
        {
            world.ItemInfoList.Clear(); world.ItemInfoList.AddRange(original); world.PublicShopCatalog = shop; world.EquipmentSets = sets;
            world.NextUserItemID = next; EquipmentCatalog.Refresh(original, sets, shop);
        }
    }
}
