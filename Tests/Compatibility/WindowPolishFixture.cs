using Server;
using Mir2.Hosting;
using Server.ConsoleHost;
using Server.MirEnvir;
using Server.MirDatabase;

internal static class WindowPolishFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-heroes.presentation.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离界面夹具。");
        DataBootstrap.Prepare(paths);
        using (var initial = new SqliteDatabaseStorage(paths.Database)) initial.Import(Path.Combine(paths.Import, "Crystal Database"));
        using (var initial = new SqliteDatabaseStorage(paths.Database))
        {
            DatabaseStorage.Current = initial;
            try
            {
                var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("隔离基础世界读取失败。"); world.LoadAccounts(); world.LoadGuilds();
                var role = world.CharacterList.Single(c => c.Name == "TradeRight");
                role.CurrentMapIndex = role.BindMapIndex = 1;
                role.CurrentLocation = role.BindLocation = world.MapInfoList.First(m => m.Index == 1).SafeZones.First().Location;
                var hero = new HeroInfo(new ClientPackets.NewHero { Name = "界面验证英雄", Class = MirClass.Taoist, Gender = MirGender.Female }) { Index = ++world.NextHeroID, Level = 40 };
                world.HeroList.Add(hero); role.Heroes = [hero]; role.CurrentHeroIndex = hero.Index; role.HeroSpawned = true;
                world.SaveAccounts();
            }
            finally { DatabaseStorage.Current = null; }
        }
        EquipmentPlayFixture.Prepare(paths);
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("无法读取隔离界面夹具。"); world.LoadAccounts(); world.LoadGuilds();
            var role = world.CharacterList.Single(character => character.Name == "TradeRight");
            var scroll = world.ItemInfoList.FirstOrDefault(EquipmentAppraisal.IsScroll);
            if (scroll == null)
            {
                scroll = new ItemInfo { Index = ++world.ItemIndex, Name = "装备鉴定卷轴", Type = ItemType.Scroll, Shape = EquipmentAppraisal.ScrollShape, StackSize = 999 };
                world.ItemInfoList.Add(scroll);
            }
            role.Inventory[18] = world.CreateFreshItem(scroll); role.Inventory[18].Count = 3;
            foreach (var monster in world.MonsterInfoList.Where(m => m.Name is "光效试炼靶" or "掉落试炼兽")) monster.Stats[Stat.HP] = 20000;
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS 隔离界面夹具：真实鉴定卷轴、两只长血量静止靶及原行会保留。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
