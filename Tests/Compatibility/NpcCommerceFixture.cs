using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class NpcCommerceFixture
{
    internal static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-spatial.fix.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离制作寄售夹具。");
        DataBootstrap.Prepare(paths);
        using (var initial = new SqliteDatabaseStorage(paths.Database)) initial.Import(Path.Combine(paths.Import, "Crystal Database"));
        using var gate = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            Settings.Load(); Settings.LoadBaseStats();
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("隔离世界读取失败。"); world.LoadAccounts();
            var map = world.MapInfoList.First(); var start = map.SafeZones.First(zone => zone.StartPoint).Location;
            foreach (var definition in world.MapInfoList) definition.Respawns.Clear();
            ItemInfo Add(string name, ItemType type, ushort image, ushort dura = 0)
            {
                var item = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = type, Image = image, Price = 10000, StackSize = type == ItemType.Weapon ? (ushort)1 : (ushort)999,
                    Durability = dura, RequiredClass = (RequiredClass)31, RequiredGender = RequiredGender.Male | RequiredGender.Female };
                world.ItemInfoList.Add(item); return item;
            }
            var model = world.ItemInfoList.First(item => item.Type == ItemType.Potion);
            var material = Add("制作回归晶石", ItemType.CraftingMaterial, model.Image);
            var product = Add("制作回归成品", ItemType.Potion, model.Image);
            var failed = Add("制作回归失败品", ItemType.Potion, model.Image);
            var tool = Add("制作回归工具", ItemType.Weapon, world.ItemInfoList.First(item => item.Type == ItemType.Weapon).Image, 10000);
            Directory.CreateDirectory(Settings.NPCPath); Directory.CreateDirectory(Settings.RecipePath);
            foreach (var (info, chance) in new[] { (product, 100), (failed, 0) })
                File.WriteAllText(Path.Combine(Settings.RecipePath, info.Name + ".txt"), $"[recipe]\nchance {chance}\ngold 37\n[tools]\n{tool.Name}\n[ingredients]\n{material.Name} 2\n");
            File.WriteAllText(Path.Combine(Settings.NPCPath, "CommerceFixture.txt"), $"[@MAIN]\n#SAY\n<制造合成/@CRAFT> <寄售市场/@MARKET> <寄售物品/@CONSIGN>\n[@CRAFT]\n#SAY\n[Recipe]\n{product.Name}\n{failed.Name}\n");
            world.NPCInfoList = [new NPCInfo { Index = ++world.NPCIndex, MapIndex = map.Index, Name = "制作寄售试炼商", FileName = "CommerceFixture", Location = new(start.X - 1, start.Y) }];
            UserItem Item(ItemInfo info, ushort count = 1) { var item = world.CreateFreshItem(info); item.Count = count; return item; }
            var role = world.CharacterList.Single(role => role.Name == "TradeRight");
            role.AccountInfo.Password = "Native123"; role.AccountInfo.Gold = 1000000; role.CurrentMapIndex = role.BindMapIndex = map.Index;
            role.CurrentLocation = role.BindLocation = start; role.Level = 30; role.HP = 100; role.Inventory = new UserItem[80]; role.Equipment = new UserItem[14]; role.QuestInventory = new UserItem[40];
            role.Inventory[6] = Item(tool); role.Inventory[7] = Item(product, 3); role.QuestInventory[0] = Item(material, 12);
            var other = world.CharacterList.Single(role => role.Name == "TradeLeft");
            for (var i = 0; i < 13; i++)
            {
                var auction = new AuctionInfo(other, Item(product), (uint)(5000 + i), MarketItemType.Consign) { ConsignmentDate = DateTime.UtcNow };
                other.AccountInfo.Auctions.AddLast(auction); world.Auctions.AddLast(auction);
            }
            var sold = new AuctionInfo(role, Item(product), 6000, MarketItemType.Consign) { Sold = true, ConsignmentDate = DateTime.UtcNow };
            role.AccountInfo.Auctions.AddLast(sold); world.Auctions.AddLast(sold);
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS 制作寄售隔离夹具：原材料/工具/随机失败、13条分页寄售和售款。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
