using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class ArmourGenderFixture
{
    public static void Prepare(ProjectPaths paths, string correctedWorld)
    {
        if (!paths.Data.Contains("/mir2-armour-", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离衣服性别版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            DatabaseStorage.Current = new World(File.ReadAllBytes(correctedWorld));
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("读取已修正世界失败。");
            var ids = ClassicEquipmentRevision.ReadPlan(true).Select(p => p.Id).ToHashSet();
            var clothes = world.ItemInfoList.Where(i => ids.Contains(i.Index)).ToArray();
            if (clothes.Length != 24 || clothes.Any(i => i.RequiredGender == RequiredGender.None)) throw new InvalidDataException("源衣服仍未修正性别。");
            DatabaseStorage.Current = storage;
            if (!world.LoadDB()) throw new InvalidDataException("读取隔离世界失败。");
            foreach (var item in clothes) world.ItemInfoList[world.ItemInfoList.FindIndex(i => i.Index == item.Index)] = item;
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
            var role = world.CharacterList.Single(c => c.Name == "NativeGM");
            role.AccountInfo.AdminAccount = false; role.AccountInfo.Gold = 12345; role.Level = 70; role.Class = MirClass.Wizard;
            role.Gender = MirGender.Male; role.HP = role.MP = 10000; role.Inventory = new UserItem[80]; role.Equipment = new UserItem[14]; role.Magics.Clear();
            var hero = new HeroInfo(new ClientPackets.NewHero { Name = "性别验证英雄", Class = MirClass.Wizard, Gender = MirGender.Female })
            { Index = ++world.NextHeroID, Level = 70, HP = 10000, MP = 10000, CurrentMapIndex = role.CurrentMapIndex, CurrentLocation = role.CurrentLocation };
            world.HeroList.Add(hero); role.Heroes[0] = hero; role.CurrentHeroIndex = hero.Index; role.HeroSpawned = true; role.PMode = PetMode.MoveOnly;
            foreach (var (id, slot) in new[] { (1583, 6), (1577, 7), (1608, 8), (1602, 9) })
                role.Inventory[slot] = world.CreateFreshItem(world.GetItemInfo(id));
            foreach (var map in world.MapInfoList) map.Respawns.Clear();
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS 性别夹具：男法师、女英雄和四件原编号昆仑衣服，地图无战斗干扰。");
        }
        finally { DatabaseStorage.Current = null; }
    }

    private sealed class World(byte[] bytes) : DatabaseStorage
    {
        public override bool Contains(string name) => name.Replace('\\', '/').TrimStart('.', '/') == "Server.MirDB";
        public override Stream Read(string name) => Contains(name) ? new MemoryStream(bytes, false) : throw new FileNotFoundException(name);
        public override void Write(string name, byte[] data) => throw new InvalidOperationException("只读来源。");
        public override void Remove(string name) => throw new InvalidOperationException("只读来源。");
        public override string[] List(string directory, string pattern) => [];
    }
}
