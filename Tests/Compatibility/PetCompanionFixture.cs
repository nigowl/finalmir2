using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class PetCompanionFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-pet-system.", StringComparison.Ordinal)) throw new InvalidOperationException("宠物夹具仅允许隔离版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load(); Settings.MapPath = Path.Combine(paths.Assets, "maps");
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("隔离世界读取失败。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); world.Bounties = new(world); world.Bounties.Load();
            var pet = world.NPCInfoList.Single(npc => npc.FileName == PetCompanions.PetScript);
            var stable = world.NPCInfoList.Single(npc => npc.FileName == PetCompanions.MountScript);
            var map = new Map(world.MapInfoList.Single(map => map.Index == pet.MapIndex)); if (!map.Load()) throw new InvalidDataException("无法读取测试地图。");
            var points = map.WalkableCells.Where(point => Functions.MaxDistance(point, pet.Location) is >= 1 and <= 3 && map.GetSafeZone(point) != null && world.NPCInfoList.All(npc => npc.MapIndex != pet.MapIndex || npc.Location != point) && map.Info.Movements.All(exit => exit.Source != point)).Take(4).ToArray();
            if (points.Length < 4) throw new InvalidDataException("测试NPC附近缺少安全格。");
            stable.Location = points[0];
            var potion = world.ItemInfoList.First(item => item.Type == ItemType.Potion && item.Shape == 0 && item.Bind == BindMode.None);
            foreach (var (name, i) in new[] { ("PetKeeper", 1), ("PetDropper", 3) })
            {
                if (world.AccountList.Any(account => account.AccountID == name)) throw new InvalidDataException("测试账户已存在，未覆盖。");
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = name, Password = "Native123", Gold = 3000000, CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = name, AccountInfo = account, Class = MirClass.Warrior, Gender = MirGender.Male, Level = 40, HP = 5000, MP = 5000, Inventory = new UserItem[80], Equipment = new UserItem[14], MaximumHeroCount = 5, Heroes = new HeroInfo[5], CurrentMapIndex = pet.MapIndex, BindMapIndex = pet.MapIndex, CurrentLocation = points[i], BindLocation = points[i], CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
                role.Inventory[0] = world.CreateFreshItem(potion); role.Inventory[0].Count = 3;
                foreach (var material in world.ItemInfoList.Where(item => item.Name is PetCompanions.PetFragment or PetCompanions.MountFragment))
                {
                    var slot = Array.FindIndex(role.QuestInventory, item => item == null);
                    role.QuestInventory[slot] = world.CreateFreshItem(material); role.QuestInventory[slot].Count = 999;
                }
                account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
            }
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS isolated pet keeper/dropper accounts; ordinary potions and nearby real vendor fixture.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
