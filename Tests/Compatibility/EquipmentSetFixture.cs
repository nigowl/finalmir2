using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class EquipmentSetFixture
{
    internal static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-sets-", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离套装版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("读取隔离世界失败。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
            var role = world.CharacterList.Single(character => character.Name == "NativeGM");
            role.AccountInfo.AdminAccount = false; role.AccountInfo.Gold = 12345; role.Level = 40; role.HP = role.MP = 10000;
            role.Inventory = new UserItem[80]; role.Equipment = new UserItem[14]; role.Magics.Clear();
            var hero = new HeroInfo(new ClientPackets.NewHero { Name = "套装英雄", Class = MirClass.Warrior, Gender = MirGender.Male })
            { Index = ++world.NextHeroID, Level = 40, HP = 10000, MP = 10000, CurrentMapIndex = role.CurrentMapIndex, CurrentLocation = role.CurrentLocation };
            world.HeroList.Add(hero); role.Heroes[0] = hero; role.CurrentHeroIndex = hero.Index; role.HeroSpawned = true; role.PMode = PetMode.MoveOnly;
            var items = new List<int>();
            foreach (var type in new[] { ItemType.Bracelet, ItemType.Ring, ItemType.Helmet, ItemType.Necklace, ItemType.Weapon })
            {
                var model = world.ItemInfoList.First(item => item.Type == type && !item.IsFishingRod);
                var info = new ItemInfo { Index = ++world.ItemIndex, Name = "套装试炼" + type.ToLocalizedString(), Type = type,
                    Shape = model.Shape, Image = model.Image, Durability = 10000, RequiredClass = RequiredClass.None, RequiredGender = RequiredGender.None, Weight = 0 };
                world.ItemInfoList.Add(info); if (EquipmentSets.Supports(info)) items.Add(info.Index);
                foreach (var slot in EquipmentSets.Slots.Append(EquipmentSlot.Weapon).Where(slot => EquipmentSets.Type(slot) == type))
                { role.Equipment[(int)slot] = world.CreateFreshItem(info); hero.Equipment[(int)slot] = world.CreateFreshItem(info); }
            }
            foreach (var map in world.MapInfoList) map.Respawns.Clear();
            world.SaveDB(); world.SaveAccounts();
            File.WriteAllText(Path.Combine(paths.Data, "set-items.json"), System.Text.Json.JsonSerializer.Serialize(items));
            Console.WriteLine("PASS 隔离套装夹具：普通账户、人物/英雄各6件套及独立武器、空地图和真实原TCP穿脱。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
