using System.Drawing;
using Mir2.Companions;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.ConsoleHost;

public static class CompanionPlanning
{
    public static bool CanDrop(IEnumerable<DropInfo> drops, ISet<int> items, int depth = 0) => depth < 16 && drops.Any(drop =>
        drop.BaseProbability > 0 && (Server.Settings.IsItemEnabled(drop.Item) && items.Contains(drop.Item.Index) || drop.GroupedDrop != null && CanDrop(drop.GroupedDrop, items, depth + 1)));

    public static IEnumerable<int> KillSources(MonsterInfo monster) => Envir.Main.MonsterInfoList
        .Where(candidate => candidate.Name.StartsWith(monster.Name, StringComparison.OrdinalIgnoreCase)).Select(candidate => candidate.Index);

    public static int[] QuestMonsters(QuestInfo quest) => quest.KillTasks.SelectMany(task => KillSources(task.Monster))
        .Concat(DropSources(quest.ItemTasks.Select(task => task.Item.Index).ToHashSet())).Distinct().ToArray();

    private static IEnumerable<int> DropSources(ISet<int> items) => items.Count == 0 ? [] : Envir.Main.MonsterInfoList
        .Where(monster => CanDrop(monster.Drops, items)).Select(monster => monster.Index);

    public static IEnumerable<MovementInfo> WalkingExits(MapInfo map) => map.Movements.Where(exit => !exit.NeedHole && !exit.NeedMove && exit.ConquestIndex == 0);

    public static Dictionary<int, KnownExit?> Routes(int origin, IEnumerable<MapInfo> maps, int partySize = 0, Dictionary<int, int>? hops = null)
    {
        var definitions = maps.Where(map => map.Index == origin || !map.RequiredGroup || partySize >= Math.Max(2, map.RequiredGroupSize))
            .DistinctBy(map => map.Index).ToDictionary(map => map.Index);
        var routes = new Dictionary<int, KnownExit?> { [origin] = null };
        if (hops != null) hops[origin] = 0;
        var queue = new Queue<int>(); queue.Enqueue(origin);
        while (queue.TryDequeue(out var id) && routes.Count < 2048)
        {
            if (!definitions.TryGetValue(id, out var map)) continue;
            // 大地图图标只是显示设置，房屋出口通常没有图标，仍是正常步行通道。
            foreach (var exit in WalkingExits(map))
            {
                if (!definitions.ContainsKey(exit.MapIndex) || routes.ContainsKey(exit.MapIndex)) continue;
                routes[exit.MapIndex] = routes[id] ?? new(id, exit.Source.X, exit.Source.Y, exit.MapIndex);
                if (hops != null) hops[exit.MapIndex] = hops[id] + 1;
                queue.Enqueue(exit.MapIndex);
            }
        }
        return routes;
    }

    public static KnownGoal? Choose(PlayerObject player, CompanionProfile profile, ISet<string>? blocked = null, KnownGoal? guildGoal = null, KnownGoal? previousGoal = null, Lazy<ILookup<Map, MapObject>>? objectsByMap = null, List<KnownGoal>? taskChoices = null, int preferredQuest = 0)
    {
        var world = Envir.Main;
        objectsByMap ??= new(() => world.Objects.ToLookup(entity => entity.CurrentMap));
        var hops = new Dictionary<int, int>();
        var routes = Routes(player.CurrentMap.Info.Index, world.MapInfoList, player.GroupMembers?.Count ?? 0, hops);
        var maps = world.MapList.Where(map => routes.ContainsKey(map.Info.Index)).DistinctBy(map => map.Info.Index).ToArray();
        var npcs = world.NPCs.Where(npc => npc.CurrentMap != null && routes.ContainsKey(npc.CurrentMap.Info.Index) && npc.IsVisibleTo(player)).ToArray();
        KnownGoal NpcGoal(string kind, QuestInfo quest, NPCObject npc) => new(kind, npc.CurrentMap.Info.Index,
            npc.CurrentLocation.X, npc.CurrentLocation.Y, $"{(kind == "turn-in" ? "交付" : "接取")}任务“{quest.Name}”：{npc.Name}", quest.Index, npc.ObjectID,
            NextExit: routes[npc.CurrentMap.Info.Index], Key:$"{kind}/{quest.Index}/{npc.ObjectID}");
        if (CompanionPublicServices.Choose(player, profile, blocked,
            savingGuild:guildGoal?.Kind == "guild-fund" || guildGoal?.Key is "public-guild-material" or "fund/guild-material-wait") is { } publicSupply) return publicSupply;
        if (CompanionInventory.Choose(player, npcs, routes, blocked, true) is { } recycle) return recycle;
        if (CompanionStorage.Choose(player, npcs, routes, blocked) is { } deposit) return deposit;
        if (CompanionInventory.Choose(player, npcs, routes, blocked) is { } unload) return unload;
        if (player.NPCPage?.Key.Equals(NPCScript.StorageKey,StringComparison.OrdinalIgnoreCase)==true &&
            npcs.Any(npc=>npc.ObjectID==player.NPCObjectID&&npc.CurrentMap==player.CurrentMap&&Functions.InRange(npc.CurrentLocation,player.CurrentLocation,Globals.NpcRange)) &&
            CompanionStorage.Choose(player,npcs,routes,blocked,true) is { } reserve) return reserve;
        if (CompanionSupplies.Choose(player, profile, npcs, routes, blocked) is { } supply) return supply;
        if (CompanionRepairs.Choose(player, npcs, routes, blocked) is { } repair) return repair;
        var needsFunds=CompanionSupplies.NeedsFunds(player,profile,npcs);
        var supplyBlocked=MagicBloodStone.Remaining(player.Info.Equipment[(int)EquipmentSlot.Torch])<=600 &&
            CompanionSupplyRules.NeedsRefill(player.Info.Inventory,Stat.HP,player.Class,profile.Traits.Frugality,player.Level) &&
            blocked?.Any(key=>key.StartsWith("supply/",StringComparison.Ordinal)||key=="public-supply")==true;
        foreach (var progress in player.CurrentQuests.Where(quest => quest.Completed))
        {
            var npc = npcs.FirstOrDefault(npc => npc.ObjectID == progress.Info.FinishNpcIndex);
            // 缺药又付不起药费时不能为远程交付穿越危图，先在当前安全区域筹资。
            if((needsFunds||supplyBlocked) && npc?.CurrentMap!=player.CurrentMap)continue;
            if (npc != null && RewardsFit(player,progress.Info) && blocked?.Contains(NpcGoal("turn-in",progress.Info,npc).Key)!=true) return NpcGoal("turn-in", progress.Info, npc);
        }
        if (player.Info.Equipment[(int)EquipmentSlot.Weapon] == null && CompanionRecovery.Choose(player, profile, maps, npcs, routes, blocked) is { } recovery)
            return recovery;
        if (needsFunds)
            return Hunt(player, profile, maps, routes, objectsByMap, null, 0, "红药与药费不足，先低风险打怪筹资", blocked, funds: true) ??
                new("wait", player.CurrentMap.Info.Index, player.CurrentLocation.X, player.CurrentLocation.Y,
                    "红药与药费不足，暂无可达的低风险金币来源，等待重新规划", Key: "fund/wait");
        // 药店暂不可达不是恢复战力，不能让购装或新任务抢占缺药保命。
        if(supplyBlocked)return new("wait",player.CurrentMap.Info.Index,player.CurrentLocation.X,player.CurrentLocation.Y,
            "红药储备不足，暂无可用补给，保留保命与减负并等待重新规划",Key:"supply/wait");
        if (guildGoal?.Kind == "guild-fund")
            return Hunt(player, profile, maps, routes, objectsByMap, null, 0, "积累建会资金，暂停非必要发展消费", blocked, funds:true, hops:hops) ??
                new("wait",player.CurrentMap.Info.Index,player.CurrentLocation.X,player.CurrentLocation.Y,"暂无可安全筹资的真实金币来源，保留建会计划等待重试",Key:"fund/guild-wait");
        if (guildGoal != null) return guildGoal;
        if (CompanionPetDevelopment.Choose(player, profile, npcs, routes, blocked) is { } petDevelopment) return petDevelopment;
        if (CompanionHeroes.Choose(player, npcs, routes, blocked) is { } hero) return hero;
        if (CompanionDevelopment.Choose(player, profile, npcs, routes, blocked, previousGoal, hero:true) is { } heroDevelopment) return heroDevelopment;
        var candidates = player.CurrentQuests.Count < Globals.MaxConcurrentQuests
            ? npcs.SelectMany(npc => npc.Quests.Select(quest => (npc, quest)))
                .Where(pair => pair.npc.ObjectID == pair.quest.NpcIndex &&
                    pair.quest.CanAccept(player) && (pair.quest.Type == QuestType.Repeatable || !player.CompletedQuests.Contains(pair.quest.Index)) &&
                    !player.CurrentQuests.Any(quest => quest.Index == pair.quest.Index) && blocked?.Contains(NpcGoal("accept",pair.quest,pair.npc).Key)!=true)
                .OrderBy(pair => pair.npc.CurrentMap == player.CurrentMap ? Distance(player.CurrentLocation, pair.npc.CurrentLocation) : 10000).ToArray()
            : [];
        var story = player.CurrentQuests.FirstOrDefault(quest => !quest.Completed && quest.Info.Group == "成长主线");
        if (story != null && Hunt(player, profile, maps, routes, objectsByMap, QuestMonsters(story.Info).ToHashSet(), story.Index,
            "继续成长主线：“" + story.Info.Name + "”", blocked) is { } storyHunt) return storyHunt;
        if (story == null)
            foreach (var (npc, quest) in candidates.Where(pair => pair.quest.Group == "成长主线").OrderBy(pair => pair.quest.RequiredMinLevel))
                if (RewardsFit(player, quest) && (quest.KillTasks.Count == 0 && quest.ItemTasks.Count == 0 ||
                    Hunt(player, profile, maps, routes, objectsByMap, QuestMonsters(quest).ToHashSet(), quest.Index, "预检成长主线", blocked) != null))
                { player.CheckQuestInfo(quest); return NpcGoal("accept", quest, npc); }
        var busyDaily = player.CurrentQuests.Any(q => q.Info.MengchongDaily && !q.Completed);
        var dailyMaps = maps.Where(map => !map.Info.NoDropMonster).ToArray();
        foreach (var (npc, quest) in candidates.Where(pair => pair.quest.MengchongDaily &&
            (!busyDaily || pair.npc.CurrentMap == player.CurrentMap && Distance(player.CurrentLocation, pair.npc.CurrentLocation) <= 4)))
        {
            if (!RewardsFit(player, quest) ||
                Hunt(player, profile, dailyMaps, routes, objectsByMap, QuestMonsters(quest).ToHashSet(), quest.Index, "预检日常目标", blocked) == null) continue;
            player.CheckQuestInfo(quest);
            return NpcGoal("accept", quest, npc);
        }
        var dailyHunt = ChooseHunt(true);
        if (dailyHunt != null) return dailyHunt;
        if (CompanionAppraisals.Choose(player, profile, npcs, routes, blocked) is { } appraisal) return appraisal;
        if (CompanionDevelopment.Choose(player, profile, npcs, routes, blocked, previousGoal) is { } development) return development;
        var flagSources = npcs.Select(npc => (Npc: npc, Source: CompanionQuestFlags.Source(npc))).Where(pair => pair.Source != null).ToArray();
        bool HasFlagSources(QuestInfo quest) => quest.FlagTasks.All(flag =>
            flagSources.Any(pair => pair.Source!.Value == (quest.Index, flag.Number)));
        foreach (var progress in player.CurrentQuests.Where(quest => !quest.Completed && HasFlagSources(quest.Info)))
        {
            var source = flagSources.Where(pair => pair.Source!.Value.QuestId == progress.Index &&
                progress.FlagTaskSet.Any(flag => !flag.Complete && flag.Number == pair.Source.Value.Flag))
                .OrderBy(pair => pair.Npc.CurrentMap == player.CurrentMap ? Distance(player.CurrentLocation, pair.Npc.CurrentLocation) : 10000)
                .FirstOrDefault(pair => blocked?.Contains($"quest-flag/{progress.Index}/{pair.Npc.ObjectID}/{pair.Source!.Value.Flag}") != true);
            if (source.Npc != null)
                return new("service", source.Npc.CurrentMap.Info.Index, source.Npc.CurrentLocation.X, source.Npc.CurrentLocation.Y,
                    $"访问任务“{progress.Info.Name}”的标记地点：{source.Npc.Name}", progress.Index, source.Npc.ObjectID,
                    NextExit: routes[source.Npc.CurrentMap.Info.Index], Key: $"quest-flag/{progress.Index}/{source.Npc.ObjectID}/{source.Source!.Value.Flag}");
        }
        var available = candidates.Where(pair => !pair.quest.MengchongDaily && HasFlagSources(pair.quest)).Take(100).ToArray();
        // 旧猎杀任务不能一直压住可完成的剧情交接；空白占位任务不据此抢占发育。
        var visit = available.OrderByDescending(pair => pair.quest.RequiredQuest > 0).FirstOrDefault(pair =>
            pair.quest.KillTasks.Count == 0 && pair.quest.ItemTasks.Count == 0 &&
            (pair.quest.ExpReward > 0 || pair.quest.GoldReward > 0 || pair.quest.EnabledFixedRewards.Any() || pair.quest.EnabledSelectRewards.Any() ||
                world.QuestInfoList.Any(next => next.RequiredQuest == pair.quest.Index)));
        if (visit.npc != null && !busyDaily)
        { player.CheckQuestInfo(visit.quest); return NpcGoal("accept",visit.quest,visit.npc); }
        var hunt = ChooseHunt(false);
        // 入门阶段先刷附近可打的小怪，避免为远途职业考验耗掉大半练级时间。
        if (player.Level < 10 && player.Info.Equipment[(int)EquipmentSlot.Weapon] is { CurrentDura: > 0 } && hunt != null &&
            (hunt.MapId != player.CurrentMap.Info.Index || Distance(player.CurrentLocation, new(hunt.X, hunt.Y)) > 64) &&
            Hunt(player, profile, [player.CurrentMap], routes, objectsByMap, null, 0, "入门阶段先就近练级，10级后继续远途任务", blocked, hops: hops) is { } nearby &&
            Distance(player.CurrentLocation, new(nearby.X, nearby.Y)) <= 64) return nearby;
        if (hunt != null) return hunt;
        if (visit.npc != null)
        { player.CheckQuestInfo(visit.quest); return NpcGoal("accept",visit.quest,visit.npc); }
        foreach (var (npc, quest) in available)
        {
                if (quest.KillTasks.Count == 0 && quest.ItemTasks.Count == 0 || Hunt(player, profile, maps, routes, objectsByMap, QuestMonsters(quest).ToHashSet(), quest.Index, "预检任务目标",blocked) != null)
                { player.CheckQuestInfo(quest); return NpcGoal("accept", quest, npc); }
        }
        // 无当前用途的基础材料只在闲时补回，不能为凑储备抢占真实任务、造成跨图折返。
        if (CompanionStorage.Choose(player, npcs, routes, blocked, true) is { } retrieve) return retrieve;
        if (player.CurrentQuests.Any(quest=>quest.Completed&&!RewardsFit(player,quest.Info)))
            return new("wait",player.CurrentMap.Info.Index,player.CurrentLocation.X,player.CurrentLocation.Y,
                "已完成任务的物品奖励暂时放不下，保留任务并等待背包空间",Key:"quest/reward-space");
        return Hunt(player, profile, maps, routes, objectsByMap, null, 0, "按经验收益与战力选择练级怪物", blocked, hops: hops);

        KnownGoal? ChooseHunt(bool daily)
        {
            var hunts = new List<(KnownGoal Goal, long Remaining)>();
            foreach (var progress in player.CurrentQuests.Where(quest => !quest.Completed && quest.Info.MengchongDaily == daily))
            {
                var kills = progress.KillTaskCount.Where(task => !task.Complete).SelectMany(task => KillSources(task.Info.Monster));
                var items = progress.ItemTaskCount.Where(task => !task.Complete).Select(task => task.ItemID).ToHashSet();
                var monsters = kills.Concat(DropSources(items)).ToHashSet();
                var goal = Hunt(player, profile, daily ? dailyMaps : maps, routes, objectsByMap, monsters, progress.Index,
                    $"任务“{progress.Info.Name}”{(items.Count > 0 ? "：寻找掉落任务物品的怪物" : "：击杀任务目标")}", blocked);
                if (goal != null) hunts.Add((goal,
                    progress.KillTaskCount.Sum(task => Math.Max(0L, (long)task.Info.Count - task.Count)) +
                    progress.ItemTaskCount.Sum(task => Math.Max(0L, (long)task.Info.Count - task.Count))));
            }
            // shortcut: 剩余计数只近似工作量，跨图耗时与掉率收益出现实测瓶颈时再评估。
            var ordered = hunts.OrderBy(candidate => candidate.Goal.MapId != player.CurrentMap.Info.Index)
                .ThenBy(candidate => candidate.Remaining).Select(candidate => candidate.Goal).ToArray();
            taskChoices?.AddRange(ordered);
            return ordered.FirstOrDefault(goal => goal.QuestId == preferredQuest) ?? ordered.FirstOrDefault();
        }
    }

    private static bool RewardsFit(PlayerObject player,QuestInfo quest)
    {
        if (quest.MengchongDaily && !player.CanGainGold(quest.ActualGoldReward)) return false;
        bool Fits(IEnumerable<QuestItemReward> rewards)
        {
            var items=new List<UserItem>();
            foreach(var reward in rewards)
            {
                if(reward.Item.StackSize==0)return false;
                for(var remaining=(int)reward.Count;remaining>0;remaining-=reward.Item.StackSize)
                {
                    var item=new UserItem(reward.Item){Count=(ushort)Math.Min(remaining,reward.Item.StackSize),
                        CurrentDura=reward.Item.Durability,MaxDura=reward.Item.Durability};
                    Envir.Main.UpdateItemExpiry(item);items.Add(item);
                    if(items.Count>player.Info.Inventory.Length+player.Info.QuestInventory.Length)return false;
                }
            }
            return quest.CanReceiveRewards(player,items.ToArray());
        }
        // shortcut: 执行组件独立选奖，全部选项都能容纳才安排交付；需按选项优化时再共用选择逻辑。
        var choices = quest.EnabledSelectRewards.ToArray();
        return choices.Length==0?Fits(quest.EnabledFixedRewards):choices.All(reward=>Fits(quest.EnabledFixedRewards.Concat([reward])));
    }

    private static KnownGoal? Hunt(PlayerObject player, CompanionProfile profile, Map[] maps, Dictionary<int, KnownExit?> routes,
        Lazy<ILookup<Map, MapObject>> objectsByMap, HashSet<int>? wanted, int questId, string reason, ISet<string>? blocked, bool funds = false,
        IReadOnlyDictionary<int, int>? hops = null)
    {
        var world = Envir.Main;
        var training = wanted == null && !funds;
        // 刷新点远多于怪物定义；逐点线性查表会阻塞游戏线程和移动回执。
        var monsters = world.MonsterInfoList.DistinctBy(monster => monster.Index).ToDictionary(monster => monster.Index);
        var declinedLevel = monsters.Values.Where(monster => blocked?.Contains($"combat/{monster.Index}") == true)
            .Select(monster => (int)monster.Level).DefaultIfEmpty(int.MaxValue).Min();
        int TrainingDistance(Map map, Point target)
        {
            if (map == player.CurrentMap) return Distance(player.CurrentLocation, target);
            var exit = routes[map.Info.Index]!;
            // shortcut: 每次跨图按35格估算途中成本，实测不足时再引入全程寻路。
            return Distance(player.CurrentLocation, new(exit.X, exit.Y)) + 35 * (hops?.GetValueOrDefault(map.Info.Index) ?? 1);
        }
        var candidates = maps.Where(map => !map.Info.NoFight && (!training || !map.Info.NoExperience)).SelectMany(map => map.Info.Respawns.Where(spawn => spawn.Count > 0)
            .Select(spawn => (map, spawn, monster: monsters.GetValueOrDefault(spawn.MonsterIndex))))
            .Where(pair => pair.monster != null && blocked?.Contains($"combat/{pair.monster.Index}") != true &&
                CanHunt(player.Stats, player.Level, pair.monster, profile.Traits.Risk) &&
                (funds ? !pair.map.Info.NoDropMonster && CanFund(player, pair.monster) :
                    wanted != null ? wanted.Contains(pair.monster.Index) : pair.monster.Experience > 0 &&
                        (pair.map == player.CurrentMap || player.HP * 100L > player.Stats[Stat.HP] * 65L)))
            .Select(pair => (pair.map, pair.spawn, monster: pair.monster!))
            .OrderBy(pair => pair.monster.Level >= declinedLevel)
            .ThenByDescending(pair => training ? TrainingValue(player, pair.monster, TrainingDistance(pair.map, pair.spawn.Location)) :
                funds ? FundingValue(player,pair.monster,TrainingDistance(pair.map,pair.spawn.Location)) : 0)
            .ThenBy(pair => (pair.map == player.CurrentMap ? Distance(player.CurrentLocation, pair.spawn.Location) : 10000) +
                Math.Max(0, pair.monster.Level - player.Level) * 40)
            .Where(pair => blocked?.Contains($"{(funds ? "fund" : "hunt")}/{pair.map.Info.Index}/{pair.spawn.Location.X}/{pair.spawn.Location.Y}/{pair.monster.Index}/{questId}") != true).Take(32);
        foreach (var (map, spawn, monster) in candidates)
        {
            var key=$"{(funds ? "fund" : "hunt")}/{map.Info.Index}/{spawn.Location.X}/{spawn.Location.Y}/{monster.Index}/{questId}";
            var live = objectsByMap.Value[map].OfType<MonsterObject>().Where(target => !target.Dead && target.Master == null && target.Info.Index == monster.Index)
                .OrderBy(target => Distance(target.CurrentLocation, map == player.CurrentMap ? player.CurrentLocation : spawn.Location)).FirstOrDefault();
            var cells = live == null ? map.GetRespawnCells(spawn) : null;
            if (live == null && cells!.Count == 0) continue;
            var point = live?.CurrentLocation ?? cells!.OrderBy(cell => Distance(cell, spawn.Location)).First();
            if(funds && (!SafeFundingPoint(player, objectsByMap.Value[map], point) || map != player.CurrentMap &&
                routes[map.Info.Index] is { } exit && !SafeFundingPoint(player, objectsByMap.Value[player.CurrentMap], new(exit.X,exit.Y))))continue;
            return new("hunt", map.Info.Index, point.X, point.Y, $"{reason}：{monster.GameName}（{monster.Level}级，地图 {map.Info.Title}）",
                questId, MonsterIds: wanted?.Order().ToArray() ?? [monster.Index], NextExit: routes[map.Info.Index],Key:key);
        }
        return null;
    }

    private static int Distance(Point a, Point b) => Functions.MaxDistance(a, b);

    public static double TrainingValue(PlayerObject player, MonsterInfo monster, int distance)
    {
        var (hits, _) = CombatCost(player.Stats, player.Level, monster);
        // shortcut: 普攻耗时加直线赶路近似；不把此值当完整路线、法术或围攻收益。
        var seconds = hits * Math.Max(700, 1400 - player.Level * 14 - player.Stats[Stat.AttackSpeed] * 60) / 1000d + Math.Max(0, distance) * .5;
        return player.ReduceExp(monster.Experience, monster.Level) / Math.Max(1, seconds);
    }

    public static bool CanHunt(Stats player, int level, MonsterInfo monster, int risk)
    {
        if (monster.AI is 6 or 56 or 57 or 58 or 64 or 113 || monster.IsBoss || monster.Stats[Stat.HP] <= 0) return false;
        var (hits, loss) = CombatCost(player, level, monster);
        return hits <= 30 + risk / 3 && loss <= player[Stat.HP] * (50 + risk / 2d) / 100;
    }

    private static bool CanFund(PlayerObject player, MonsterInfo monster)
    {
        var (hits, loss) = CombatCost(player.Stats, player.Level, monster);
        // shortcut: 仅沿用单怪普攻成本作保守筛选，不保证复杂围攻或整条路线的收益。
        var drops = monster.AI is 1 or 2 or 4 or 5 or 7 or 9 or 28
            ? monster.Drops.Where(Server.MirObjects.Monsters.HarvestMonster.GroundSupply) : monster.Drops;
        // 基础装备已能完全抵挡的普通小怪可以持续刷，不能只因超过8次攻击就原地等药费。
        var maxHits = loss == 0 && monster.AI is 0 or 1 or 2 or 3 ? 30 : 8;
        return hits <= maxHits && loss <= Math.Min(Math.Max(1,player.HP),player.Stats[Stat.HP]) / 10d && DropsGold(drops);
    }

    public static double FundingValue(PlayerObject player, MonsterInfo monster, int distance)
    {
        double Gold(IEnumerable<DropInfo> drops, int depth = 0) => depth >= 16 ? 0 : drops.Where(d => !d.QuestRequired).Sum(d =>
            (double)d.AdjustedProbability(Server.Settings.DropRate,player.Stats[Stat.ItemDropRatePercent]) *
            (d.Gold > 0 ? d.Gold : d.GroupedDrop == null ? 0 : Gold(d.GroupedDrop.First ? d.GroupedDrop.Take(1) : d.GroupedDrop,depth+1)));
        var drops = monster.AI is 1 or 2 or 4 or 5 or 7 or 9 or 28 ? monster.Drops.Where(Server.MirObjects.Monsters.HarvestMonster.GroundSupply) : monster.Drops;
        var (hits,_) = CombatCost(player.Stats,player.Level,monster);
        // shortcut: 正常掉金均值除以普攻与近似路程，仅供低风险候选排序，不承诺长期净收益。
        return Gold(drops)/Math.Max(1,hits*Math.Max(700,1400-player.Level*14-player.Stats[Stat.AttackSpeed]*60)/1000d+Math.Max(0,distance)*.5);
    }

    private static bool SafeFundingPoint(PlayerObject player, IEnumerable<MapObject> objects, Point point)
    {
        // shortcut: 检查筹资点和当前首个出口的已加载活怪，尚未评估两者之间的完整路径。
        var loss=objects.OfType<MonsterObject>().Where(m=>!m.Dead&&!m.Hidden&&m.Master==null&&player.IsAttackTarget(m)&&
            // 鹿的Target也用于逃跑，不能把只逃跑的鹿当成正在攻击本人的强怪。
            (m.Info.AI is not (1 or 2) || m.Target==player && m is not Server.MirObjects.Monsters.Deer { RunsAway:true })&&
            Distance(point,m.CurrentLocation)<=Math.Max(3,(int)m.Info.ViewRange))
            .Sum(m=>CombatCost(player.Stats,player.Level,m.Info).Loss);
        return loss<=Math.Min(Math.Max(1,player.HP),player.Stats[Stat.HP])/10d;
    }

    // 首个成功即终止的分组保守只采信首项，后置金币可能永远被前项挡住。
    private static bool DropsGold(IEnumerable<DropInfo> drops, int depth = 0) => depth < 16 && drops.Any(drop =>
        drop.BaseProbability > 0 && !drop.QuestRequired && (drop.Gold > 1 || drop.GroupedDrop != null &&
            DropsGold(drop.GroupedDrop.First ? drop.GroupedDrop.Take(1) : drop.GroupedDrop, depth + 1)));

    private static (double Hits, double Loss) CombatCost(Stats player, int level, MonsterInfo monster)
    {
        // 原版鹿/稻草人的定义等级高于新手角色，按现有攻防和预计承伤判断，不能只比等级。
        var damage = (player[Stat.MinDC] + (double)player[Stat.MaxDC] - monster.Stats[Stat.MinAC] - monster.Stats[Stat.MaxAC]) / 2;
        // 原GetArmour在0至敏捷间取样；致命一击也必须先命中，不能用溢出伤害摊薄未命中成本。
        var hitChance = Math.Clamp((player[Stat.Accuracy] + 1d) / (Math.Max(0, monster.Stats[Stat.Agility]) + 1d), 0d, 1d);
        if (damage <= 0 || hitChance <= 0 || player[Stat.HP] <= 0) return (double.PositiveInfinity, double.PositiveInfinity);
        var hits = Math.Ceiling(Math.Ceiling(monster.Stats[Stat.HP] / damage) / hitChance);
        var interval = Math.Max(700, 1400 - level * 14 - player[Stat.AttackSpeed] * 60);
        var incoming = Math.Max(0, monster.Stats[Stat.MaxDC] - player[Stat.MinAC]);
        var spells = Math.Max(0, Math.Max(monster.Stats[Stat.MaxMC], monster.Stats[Stat.MaxSC]) - player[Stat.MinMAC]);
        var loss = Math.Ceiling(hits * interval / Math.Max(500d, monster.AttackSpeed)) * Math.Max(incoming, spells);
        return (hits, loss);
    }
}
