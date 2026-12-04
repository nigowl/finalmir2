using System.Text.Json;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class QuestProgressionFixture
{
    public static void Prepare(ProjectPaths paths, bool expire, bool starter = false)
    {
        if (!paths.Data.Contains("/mir2-quest-progression.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离任务验证版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load(); Settings.MapPath = Path.Combine(paths.Assets, "maps");
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main;
            if (!world.LoadDB()) throw new InvalidDataException("隔离任务世界读取失败。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); world.Bounties = new(world); world.Bounties.Load();
            if (expire)
            {
                foreach (var role in world.CharacterList.Where(role => role.Name.StartsWith("QuestBoard", StringComparison.Ordinal)))
                foreach (var quest in role.CurrentQuests.Where(quest => quest.Info.TownBounty))
                {
                    quest.StartDateTime = DateTime.UtcNow.AddHours(-25); quest.EndDateTime = DateTime.UtcNow.AddHours(-1);
                    foreach (var task in quest.KillTaskCount) task.Count = task.Info.Count;
                }
                world.SaveAccounts(); Console.WriteLine("PASS isolated expired/completed bounty timestamp fixture."); return;
            }
            void EquipStarter(CharacterInfo role)
            {
                if (role.Equipment[(int)EquipmentSlot.Weapon] != null) return;
                var sword = world.ItemInfoList.Single(item => item.Name == "木剑" && item.Type == ItemType.Weapon);
                role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(sword);
            }
            if (starter)
            {
                EquipStarter(world.CharacterList.Single(role => role.Name == "QuestStory"));
                world.SaveAccounts(); Console.WriteLine("PASS isolated story starter sword; existing quest progress preserved."); return;
            }
            var mainline = world.QuestInfoList.Where(quest => quest.Group == "成长主线").OrderBy(quest => quest.RequiredMinLevel).ToArray();
            if (mainline.Length != 34 || world.QuestInfoList.Count(quest => quest.TownBounty) != 20) throw new InvalidDataException("任务定义未安装。");
            foreach (var job in Enum.GetValues<MirClass>())
            {
                var player = new Server.MirObjects.PlayerObject { Info = new CharacterInfo { Class = job, Level = 1 }, Account = new AccountInfo() };
                for (var i = 0; i < mainline.Length; i++)
                {
                    var quest = mainline[i];
                    if (quest.RequiredMinLevel != i + 1 || quest.RequiredQuest != (i == 0 ? 0 : mainline[i - 1].Index) ||
                        !quest.CanAccept(player) || quest.ExpReward < Settings.ExperienceList[i] || quest.KillTasks.Count != 1)
                        throw new InvalidDataException($"{job}的{i + 1}级任务不能衔接。");
                    player.CompletedQuests.Add(quest.Index); player.Level++;
                }
            }
            var board = world.NPCInfoList.Single(npc => npc.FileName == "MongchonProvince/MudWall/Board");
            var town = world.MapInfoList.Single(map => map.Index == board.MapIndex); var loaded = new Map(town);
            if (!loaded.Load()) throw new InvalidDataException("隔离地图读取失败。");
            town.NoFight = false; town.NoTeleport = false;
            var available = loaded.WalkableCells.Where(point => Functions.MaxDistance(point, board.Location) is >= 1 and <= 5 &&
                world.NPCInfoList.All(npc => npc.MapIndex != town.Index || npc.Location != point) && town.Movements.All(exit => exit.Source != point))
                .OrderBy(point => Functions.MaxDistance(point, board.Location)).Take(8).ToArray();
            if (available.Length < 8) throw new InvalidDataException("隔离角色落点不足。");
            var guide = world.NPCInfoList.Single(npc => npc.FileName == "BichonProvince/BorderVillage/Jane");
            guide.MapIndex = town.Index; guide.Location = available[7]; guide.CanTeleportTo = board.CanTeleportTo = true;
            foreach (var (accountName, i) in new[] { ("QuestBoardA", 0), ("QuestBoardB", 1), ("QuestExpired", 2), ("QuestStory", 6) })
            {
                if (world.AccountList.Any(account => account.AccountID == accountName)) throw new InvalidDataException("隔离账户已存在，未覆盖。");
                var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = accountName, Password = "Native123", Gold = 123456,
                    CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
                var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = accountName, AccountInfo = account, Class = MirClass.Warrior,
                    Gender = MirGender.Male, Level = (ushort)(accountName == "QuestStory" ? 1 : 50), HP = 5000, MP = 5000,
                    Inventory = new UserItem[80], Equipment = new UserItem[14], MaximumHeroCount = 5, Heroes = new HeroInfo[5],
                    CurrentMapIndex = town.Index, BindMapIndex = town.Index, CurrentLocation = available[i], BindLocation = available[i],
                    CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
                account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
                if (accountName == "QuestStory") EquipStarter(role);
            }
            var expiredOffer = world.Bounties.Offers.First(offer => world.QuestInfoList.Single(quest => quest.Index == offer.QuestIndex).Group.EndsWith("容易", StringComparison.Ordinal));
            world.Bounties.Claim(expiredOffer.QuestIndex, expiredOffer.Serial);
            var expiredQuest = new QuestProgressInfo(expiredOffer.QuestIndex) { StartDateTime = DateTime.UtcNow.AddHours(-25), EndDateTime = DateTime.UtcNow.AddHours(-1) };
            foreach (var task in expiredQuest.KillTaskCount) task.Count = task.Info.Count;
            world.CharacterList.Single(role => role.Name == "QuestExpired").CurrentQuests.Add(expiredQuest);
            var race = world.QuestInfoList.Single(quest => quest.Index == world.Bounties.Offers.First(offer => world.QuestInfoList.Single(quest => quest.Index == offer.QuestIndex).Group == TownBounty.Prefix + "普通").QuestIndex);
            var targets = new[] { race.KillTasks.Single().Monster, mainline[0].KillTasks.Single().Monster };
            var spots = loaded.WalkableCells.Where(point => loaded.GetSafeZone(point) == null && Functions.MaxDistance(point, board.Location) is >= 8 and <= 100 &&
                town.Movements.All(exit => exit.Source != point) && world.NPCInfoList.All(npc => npc.MapIndex != town.Index || npc.Location != point))
                .OrderBy(point => Functions.MaxDistance(point, board.Location)).Take(6).ToArray();
            if (spots.Length != 6) throw new InvalidDataException("隔离真实战斗落点不足。");
            foreach (var map in world.MapInfoList) map.Respawns.Clear();
            for (var i = 0; i < spots.Length; i++)
            {
                var monster = targets[i == 0 ? 0 : 1]; monster.Stats[Stat.HP] = 1;
                foreach (var stat in new[] { Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.Agility, Stat.MinDC, Stat.MaxDC, Stat.MinMC, Stat.MaxMC }) monster.Stats[stat] = 0;
                monster.ViewRange = 0; monster.Experience = 1;
                town.Respawns.Add(new RespawnInfo { RespawnIndex = ++world.RespawnIndex, MonsterIndex = monster.Index, Location = spots[i], Count = 1, Spread = 0, Delay = 1 });
            }
            world.SaveDB(); world.SaveAccounts();
            var setup = new InIReader(Path.Combine(paths.World, "Configs/Setup.ini")); setup.Write("Game", "FreeQuestTeleport", true); setup.Write("Network", "MaxIP", 20); setup.Save();
            File.WriteAllText(Path.Combine(paths.Runtime, "quest-play.json"), JsonSerializer.Serialize(new { RaceQuest = race.Index,
                RaceTarget = race.KillTasks.Single().Monster.GameName, RaceGold = race.GoldReward, StoryQuest = mainline[0].Index, StoryNext = mainline[1].Index }));
            Console.WriteLine("PASS five-class 1–34 chain/reward checks and isolated real-TCP bounty/chicken combat fixture.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
