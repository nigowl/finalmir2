using System.Drawing;
using System.Text.Json;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class CompanionPetFixture
{
    public static void Prepare(ProjectPaths paths, int characterId, string stage)
    {
        if (!paths.Data.Contains("mir2-companions-pets-", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离陪玩宠物版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load(); Settings.MapPath = Path.Combine(paths.Assets, "maps");
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("无法读取隔离世界。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); var role = world.CharacterList.Single(role => role.Index == characterId);
            if (stage == "audit")
            {
                File.WriteAllText(Path.Combine(paths.Runtime, "pet-audit.json"), JsonSerializer.Serialize(new {
                    role.AccountInfo.Gold, Pets = role.IntelligentCreatures.Select(pet => new { Type = (byte)pet.PetType, Level = PetCompanions.Level(pet.PetType), pet.petMode }),
                    Mount = role.Equipment[13] == null ? null : new { role.Equipment[13].UniqueID, Level = PetCompanions.MountLevel(role.Equipment[13].Info) },
                    Materials = role.Inventory.Concat(role.QuestInventory).Where(item => item?.Info.Name is PetCompanions.PetFragment or PetCompanions.MountFragment).Select(item => new { item.Info.Name, item.Count }),
                    Completed = role.CompletedQuests.ToArray() })); return;
            }
            var arena = world.MapInfoList.SingleOrDefault(map => map.FileName == "CompanionPetTrial");
            if (stage == "pets")
            {
                if (arena != null) throw new InvalidOperationException("夹具已准备，不重复补钱或材料。");
                arena = new MapInfo { Index = ++world.MapIndex, FileName = "CompanionPetTrial", Title = "陪玩宠物骑乘试炼" };
                world.MapInfoList.Add(arena);
                var header = new byte[52]; BitConverter.GetBytes((short)100).CopyTo(header, 0); BitConverter.GetBytes((short)32).CopyTo(header, 2);
                using (var writer = new BinaryWriter(File.Create(Path.Combine(paths.Assets, "maps", arena.FileName + ".map"))))
                { writer.Write(header); for (var x = 0; x < 100; x++) for (var y = 0; y < 32; y++) { writer.Write((ushort)(x >= 2 && x < 98 && y >= 2 && y < 30 ? 0 : 0x8000)); writer.Write(new byte[10]); } }
                world.NPCInfoList = world.NPCInfoList.Where(npc => npc.FileName is PetCompanions.PetScript or PetCompanions.MountScript).ToList();
                foreach (var npc in world.NPCInfoList) { npc.MapIndex = arena.Index; npc.Location = new(npc.FileName == PetCompanions.PetScript ? 8 : 13, 10); }
                role.Magics = world.ItemInfoList.Where(item => item.Type == ItemType.Book && item.Shape > 0).Select(item => (Spell)item.Shape).Distinct().Select(spell => new UserMagic(spell)).ToList();
                role.Level = 40; role.HP = role.MP = 5000; role.AccountInfo.Gold = 160000;
                role.Inventory = new UserItem[80]; role.QuestInventory = new UserItem[40]; role.Equipment = new UserItem[14];
                role.CurrentQuests.Clear(); role.CompletedQuests.Clear(); role.IntelligentCreatures.Clear();
                foreach (var stat in new[] { Stat.HP, Stat.MP })
                {
                    var potion = world.ItemInfoList.First(item => item.Type == ItemType.Potion && item.Shape == 0 && item.Stats[stat] > 0 && item.Bind == BindMode.None);
                    var slot = Array.FindIndex(role.Inventory, item => item == null); role.Inventory[slot] = world.CreateFreshItem(potion); role.Inventory[slot].Count = 100;
                }
                var weapon = world.ItemInfoList.First(item => item.Type == ItemType.Weapon && item.RequiredAmount <= 10 && item.RequiredClass.HasFlag(RequiredClass.Warrior));
                role.Equipment[0] = world.CreateFreshItem(weapon);
                foreach (var name in new[] { PetCompanions.PetFragment, PetCompanions.MountFragment })
                { var slot = Array.FindIndex(role.QuestInventory, item => item == null); role.QuestInventory[slot] = world.CreateFreshItem(world.ItemInfoList.Single(item => item.Name == name)); role.QuestInventory[slot].Count = 10; }
                var target = new MonsterInfo { Index = ++world.MonsterIndex, Name = "陪玩宠物试炼兽", AI = 0, Image = Monster.Scarecrow, Level = 1, Experience = 1, ViewRange = 0, MoveSpeed = 2000, AttackSpeed = 3000, Stats = new Stats { [Stat.HP] = 1 } };
                world.MonsterInfoList.Add(target); arena.Respawns.Add(new RespawnInfo { MonsterIndex = target.Index, Count = 2, Delay = 1, Location = new(70, 10), Spread = 1 });
                role.CurrentMapIndex = role.BindMapIndex = arena.Index; role.CurrentLocation = role.BindLocation = new(10, 10);
                foreach (var npc in world.NPCInfoList) { npc.CollectQuestIndexes.Clear(); npc.FinishQuestIndexes.Clear(); }
                foreach (var quest in world.QuestInfoList) { quest.RequiredMinLevel = 100; quest.RequiredMaxLevel = 100; }
                // 保留一项真实主线和普通发展诱饵，复现有任务时首购被长期挤占的问题。
                var story = world.QuestInfoList.First(quest => quest.Group == "成长主线");
                story.RequiredMinLevel = 1; story.RequiredMaxLevel = 100;
                story.KillTasks = [new QuestKillTask { Monster = target, Count = 100 }]; story.ItemTasks.Clear(); story.FlagTasks.Clear();
                role.CurrentQuests.Add(new(story.Index) { StartDateTime = DateTime.UtcNow });
            }
            else if (stage == "native")
            {
                var keeper = world.CharacterList.Single(role => role.Name == "PetKeeper");
                if (world.ItemInfoList.Any(item => item.Name == "隔离等级失败戒指")) return;
                var ring = new ItemInfo { Index = ++world.ItemIndex, Name = "隔离等级失败戒指", Type = ItemType.Ring, RequiredType = RequiredType.Level, RequiredAmount = 60, Weight = 1, Durability = 1000 };
                world.ItemInfoList.Add(ring); keeper.Inventory[Array.FindIndex(keeper.Inventory, item => item == null)] = world.CreateFreshItem(ring);
                var contract = world.ItemInfoList.Single(item => item.Type == ItemType.Pets && item.Shape == (short)PetCompanions.Type(16, 1));
                keeper.Inventory[Array.FindIndex(keeper.Inventory, item => item == null)] = world.CreateFreshItem(contract);
                keeper.Level = 40; keeper.CurrentMapIndex = arena!.Index; keeper.CurrentLocation = new(10, 15);
            }
            else if (stage is "story" or "bounty")
            {
                if (arena == null) throw new InvalidOperationException("缺少初始夹具。");
                var target = world.MonsterInfoList.Single(monster => monster.Name == "陪玩宠物试炼兽");
                var npc = world.NPCInfoList.First(); npc.CollectQuestIndexes.Clear(); npc.FinishQuestIndexes.Clear();
                var selected = stage == "story" ? world.QuestInfoList.Where(quest => quest.Group == "成长主线").OrderBy(quest => quest.RequiredMinLevel).Take(2).ToArray() :
                    world.QuestInfoList.Where(quest => quest.TownBounty).ToArray();
                foreach (var quest in world.QuestInfoList) { quest.RequiredMinLevel = 100; quest.RequiredMaxLevel = 100; }
                foreach (var quest in selected)
                {
                    quest.RequiredMinLevel = 1; quest.RequiredMaxLevel = 100; quest.NpcIndex = quest.FinishNpcIndex = (uint)npc.Index;
                    quest.KillTasks = [new QuestKillTask { Monster = target, Count = 1 }]; quest.ItemTasks.Clear(); quest.CarryItems.Clear(); quest.FlagTasks.Clear();
                    quest.FixedRewards.Clear(); quest.SelectRewards.Clear(); quest.ExpReward = 1; quest.GoldReward = 100;
                    npc.CollectQuestIndexes.Add(quest.Index); npc.FinishQuestIndexes.Add(quest.Index);
                    AssetCatalog.AtomicText(Path.Combine(Settings.QuestPath, quest.FileName + ".txt"),
                        $"[@DESCRIPTION]\n隔离任务流程验证。\n[@KILLTASKS]\n{target.Name} 1\n[@EXPREWARD]\n1\n[@GOLDREWARD]\n100\n");
                }
                var scriptFile = Path.Combine(Settings.NPCPath, npc.FileName + ".txt");
                var script = File.ReadAllText(scriptFile); var questHeader = script.IndexOf("[Quests]", StringComparison.OrdinalIgnoreCase);
                if (questHeader >= 0) script = script[..questHeader];
                AssetCatalog.AtomicText(scriptFile, script + "\n[Quests]\n" + string.Join("\n", selected.SelectMany(quest => new[] { quest.Index, -quest.Index })) + "\n");
                if (stage == "story")
                {
                    selected[0].RequiredQuest = 0; selected[1].RequiredQuest = selected[0].Index;
                    File.WriteAllText(Path.Combine(paths.Runtime, "story-fixture.json"), JsonSerializer.Serialize(selected.Select(quest => quest.Index)));
                }
                role.CurrentLocation = new(65, 10); role.CurrentMapIndex = arena.Index;
            }
            else throw new ArgumentException("未知夹具阶段。");
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS isolated companion fixture: " + stage);
        }
        finally { DatabaseStorage.Current = null; }
    }
}
