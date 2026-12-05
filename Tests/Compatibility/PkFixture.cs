using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class PkFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-native.pk.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离PK试炼。");
        using var gate = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load();
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("读取隔离世界失败。"); world.LoadAccounts();
            if (world.MapInfoList.Any(map => map.FileName == "PkTrial")) throw new InvalidOperationException("不重复重置试炼角色。");
            var arena = new MapInfo { Index = ++world.MapIndex, FileName = "PkTrial", Title = "原TCP追砍试炼" }; world.MapInfoList.Add(arena);
            var header = new byte[52]; BitConverter.GetBytes((short)64).CopyTo(header, 0); BitConverter.GetBytes((short)32).CopyTo(header, 2);
            using (var writer = new BinaryWriter(File.Create(Path.Combine(paths.Assets, "maps", "PkTrial.map"))))
            { writer.Write(header); for (var x = 0; x < 64; x++) for (var y = 0; y < 32; y++) { writer.Write((ushort)(x > 1 && x < 62 && y > 1 && y < 30 ? 0 : 0x8000)); writer.Write(new byte[10]); } }
            foreach (var name in new[] { "NativeGuildLead", "NativeGM" })
            {
                var role = world.CharacterList.Single(character => character.Name == name);
                role.AccountInfo.AdminAccount = false; role.Class = MirClass.Warrior; role.Level = 40; role.HP = role.MP = 5000;
                role.CurrentMapIndex = role.BindMapIndex = arena.Index; role.CurrentLocation = role.BindLocation = new(name == "NativeGM" ? 12 : 10, 10);
                role.Inventory = new UserItem[80]; role.Equipment = new UserItem[14]; role.QuestInventory = new UserItem[40];
                role.HeroSpawned = false; role.Magics = [new UserMagic(Spell.Thrusting) { Level = 3 }];
                var weapon = world.ItemInfoList.Where(item => item.Type == ItemType.Weapon && item.RequiredClass.HasFlag(RequiredClass.Warrior) &&
                    item.RequiredAmount <= 30 && item.Price is > 0 and <= 100000).OrderByDescending(item => item.Stats[Stat.MaxDC]).First();
                role.Equipment[0] = world.CreateFreshItem(weapon); role.Equipment[0].CurrentDura = weapon.Durability;
            }
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS isolated original TCP PK fixture, two normal players and legal weapons.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
