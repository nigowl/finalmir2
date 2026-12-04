using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private int lastQuestTeleportRequestId;
    private S.QuestTeleportResult lastQuestTeleportResult;

    public void ReadQuestNavigation(ClientPackets.QuestNavigationRequest request) => Enqueue(CreateQuestNavigation(request.QuestIndex, request.RequestId));

    private S.QuestNavigation CreateQuestNavigation(int questIndex, int requestId)
    {
        var result = new S.QuestNavigation { RequestId = requestId, QuestIndex = questIndex, OriginMap = CurrentMap.Info.Index };
        var progress = CurrentQuests.FirstOrDefault(quest => quest.Index == questIndex);
        var available = progress == null ? Envir.QuestInfoList.FirstOrDefault(quest => quest.Index == questIndex && quest.CanAccept(this)) : null;
        if (progress == null && available == null) return result;
        var maps = Envir.MapList.Where(map => map.Info.Index == result.OriginMap || !map.Info.RequiredGroup ||
            (GroupMembers?.Count ?? 0) >= Math.Max(2, map.Info.RequiredGroupSize)).DistinctBy(map => map.Info.Index).ToDictionary(map => map.Info.Index);
        var routes = new Dictionary<int, (int Hops, Point? Exit)> { [result.OriginMap] = (0, null) };
        var queue = new Queue<int>(); queue.Enqueue(result.OriginMap);
        while (queue.TryDequeue(out var id) && routes.Count < 2048)
            foreach (var exit in maps[id].Info.Movements.Where(exit => !exit.NeedHole && !exit.NeedMove && exit.ConquestIndex == 0))
            {
                if (!maps.ContainsKey(exit.MapIndex) || routes.ContainsKey(exit.MapIndex)) continue;
                routes[exit.MapIndex] = (routes[id].Hops + 1, routes[id].Exit ?? exit.Source); queue.Enqueue(exit.MapIndex);
            }
        void Add(int id, string name, Map map, Point location, uint npc = 0)
        {
            if (result.Targets.Count >= 64) return;
            var reachable = routes.TryGetValue(map.Info.Index, out var route);
            Point? point = null;
            for (var radius = 0; reachable && radius <= 12 && point == null; radius++)
                for (var y = location.Y - radius; y <= location.Y + radius && point == null; y++)
                    for (var x = location.X - radius; x <= location.X + radius; x++)
                        if (map.ValidPoint(x, y) && map.GetCell(x, y).Objects?.Any(ob => ob.Blocking) != true) { point = new Point(x, y); break; }
            result.Targets.Add(new QuestNavigationTarget { Id = id, Name = name, MapIndex = map.Info.Index, MapTitle = map.Info.Title,
                Location = location, NextLocation = reachable ? route.Exit ?? point ?? location : location, TeleportLocation = point ?? location, NpcId = npc,
                Reachable = reachable && point != null, CanTeleport = npc != 0 && Envir.NPCs.Any(candidate => candidate.ObjectID == npc && candidate.Info.CanTeleportTo) });
        }
        void Hunt(int id, string name, Func<MonsterInfo, bool> matches)
        {
            var spawns = maps.Values.Where(map => routes.ContainsKey(map.Info.Index) && !map.Info.NoFight && (id < 101 || !map.Info.NoDropMonster))
                .SelectMany(map => map.Respawns.Where(spawn => spawn.Info.Count > 0 && spawn.WalkableCells?.Count > 0 && spawn.Monster != null && matches(spawn.Monster))
                    .Select(spawn => (map, spawn))).ToArray();
            var live = Envir.Objects.OfType<MonsterObject>().Where(monster => !monster.Dead && !monster.Hidden && monster.Master == null &&
                monster.Respawn != null && matches(monster.Info)).ToLookup(monster => monster.Respawn);
            // 优先可供多人完成的稳定刷新区，不把全图随机刷新的中心当成怪物坐标。
            var candidate = spawns.OrderByDescending(pair => pair.spawn.Info.Count >= 5)
                .ThenByDescending(pair => live[pair.spawn].Any()).ThenBy(pair => routes[pair.map.Info.Index].Hops)
                .ThenByDescending(pair => pair.spawn.Info.Count / (double)Math.Max(1, (int)pair.spawn.Info.Delay + pair.spawn.Info.RandomDelay))
                .ThenBy(pair => pair.map.Info.Index).ThenBy(pair => pair.spawn.Info.RespawnIndex).FirstOrDefault();
            if (candidate.map == null) return;
            var monster = live[candidate.spawn].Where(monster => monster.CurrentMap == candidate.map)
                .OrderBy(monster => Functions.MaxDistance(CurrentLocation, monster.CurrentLocation)).FirstOrDefault();
            var location = monster?.CurrentLocation ?? candidate.spawn.WalkableCells.OrderBy(point => Functions.MaxDistance(candidate.spawn.Info.Location, point)).First();
            Add(id, name + (monster == null ? "（等待刷新）" : ""), candidate.map, location);
        }
        if (progress == null)
        {
            var start = Envir.NPCs.FirstOrDefault(npc => npc.ObjectID == available.NpcIndex && npc.Visible && npc.CurrentMap != null &&
                npc.Quests.Contains(available) && npc.IsVisibleTo(this));
            if (start != null) Add(0, start.Name, start.CurrentMap, start.CurrentLocation, start.ObjectID);
            return result;
        }
        if (!progress.Completed)
        {
            for (var i = 0; i < progress.KillTaskCount.Count && i < 30; i++)
            {
                var task = progress.KillTaskCount[i]; if (task.Complete) continue;
                Hunt(i + 1, task.Info.Monster.Name, monster => monster.Name.StartsWith(task.Info.Monster.Name, StringComparison.OrdinalIgnoreCase));
            }
            for (var i = 0; i < progress.ItemTaskCount.Count && i < 30; i++)
            {
                var task = progress.ItemTaskCount[i]; if (task.Complete) continue;
                Hunt(i + 101, task.Info.Item.FriendlyName, monster => NavigationDrop(monster.Drops, task.ItemID));
            }
        }
        var finish = Envir.NPCs.FirstOrDefault(npc => npc.ObjectID == progress.Info.FinishNpcIndex && npc.Visible && npc.CurrentMap != null &&
            npc.IsVisibleTo(this));
        if (finish != null) Add(0, finish.Name, finish.CurrentMap, finish.CurrentLocation, finish.ObjectID);
        return result;
    }

    public void TeleportToQuestTarget(ClientPackets.QuestTeleportRequest request)
    {
        if (request.RequestId <= 0) return;
        if (lastQuestTeleportResult != null && request.RequestId == lastQuestTeleportRequestId)
        { Enqueue(lastQuestTeleportResult); return; }
        var result = new S.QuestTeleportResult { QuestIndex = request.QuestIndex, TargetId = request.TargetId, RequestId = request.RequestId };
        if (request.RequestId < lastQuestTeleportRequestId)
        { result.Message = "任务传送请求已过期，请重新点击任务。"; Enqueue(result); return; }
        lastQuestTeleportRequestId = request.RequestId; lastQuestTeleportResult = result;
        void ContinueNavigation(string message) { result.ContinueNavigation = true; result.Message = message; Enqueue(result); }
        if (CurrentMap.Info.NoTeleport)
        { ContinueNavigation("当前地图禁止传送，继续按导航路线前往。"); return; }

        var route = CreateQuestNavigation(request.QuestIndex, request.RequestId);
        var target = route.Targets.FirstOrDefault(candidate => candidate.Id == request.TargetId);
        var destination = target is { Reachable: true } ? Envir.GetMap(target.MapIndex) : null;
        if (destination == null || destination.Info.NoTeleport || !destination.ValidPoint(target!.TeleportLocation) ||
            destination.GetCell(target.TeleportLocation).Objects?.Any(obj => obj.Blocking) == true)
        { ContinueNavigation("任务目标当前不可传送，继续按导航路线前往。"); return; }

        UserItem scroll = null;
        if (!Settings.FreeQuestTeleport)
        {
            var scrollInfo = Envir.GetItemInfo("RandomTeleport");
            scroll = scrollInfo == null ? null : Info.Inventory.FirstOrDefault(item => item?.Info.Index == scrollInfo.Index && item.Count > 0);
            if (scroll == null) { ContinueNavigation("背包中没有随机传送卷轴，继续按导航路线前往。"); return; }
            if (!request.Confirmed) { result.RequiresConfirmation = true; result.Message = "此次任务传送需要消耗1张随机传送卷轴。"; Enqueue(result); return; }
        }
        if (!Teleport(destination, target.TeleportLocation))
        { ContinueNavigation("任务传送失败，继续按导航路线前往。"); return; }
        if (scroll != null) { ConsumeCarriedItem(scroll, 1); result.ScrollConsumed = true; }
        if (NPCPage != null || NPCObjectID != 0)
        {
            NPCSpeech.Clear(); NPCSuccess.Clear(); NPCPage = null; NPCObjectID = 0; NPCScriptID = 0;
            Enqueue(new S.NPCResponse { Page = [] });
        }
        result.Success = true;
        result.Message = result.ScrollConsumed ? "消耗1张随机传送卷轴，已传送到任务目标附近。" : "已免费传送到任务目标附近。";
        Enqueue(result);
    }

    private static bool NavigationDrop(IEnumerable<DropInfo> drops, int item, int depth = 0) => depth < 16 && drops.Any(drop =>
        drop.BaseProbability > 0 && (drop.Item?.Index == item || drop.GroupedDrop != null && NavigationDrop(drop.GroupedDrop, item, depth + 1)));
}
