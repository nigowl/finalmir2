using Mir2.Hosting;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    public int PrepareQuestSources()
    {
        var files = new Dictionary<string, (string Before, string After)>();
        var spawns = new List<(MapInfo Map, RespawnInfo Spawn, bool Added, ushort Count, ushort Spread, ushort Delay)>();
        string FileAt(string relative) => ProjectPaths.SafePath(paths.World, "Envir/" + relative.Replace('\\', '/') + ".txt");
        void Edit(string path, Func<string, string> transform)
        {
            var prior = files.GetValueOrDefault(path, (Before: File.ReadAllText(path), After: File.ReadAllText(path)));
            files[path] = (prior.Before, transform(prior.After));
        }
        void Supply(string mapFile, string monsterName, ushort count, ushort spread)
        {
            var map = World.MapInfoList.Single(map => map.FileName == mapFile);
            var monster = World.MonsterInfoList.Single(monster => monster.Name == monsterName);
            var spawn = map.Respawns.SingleOrDefault(spawn => spawn.MonsterIndex == monster.Index);
            var added = spawn == null;
            spawn ??= new RespawnInfo { MonsterIndex = monster.Index, Location = map.Respawns.First().Location,
                RespawnIndex = World.RespawnIndex + spawns.Count(entry => entry.Added) + 1 };
            if (!added && spawn.Count == count && spawn.Spread == spread && spawn.Delay == 5) return;
            // 仅更新已知原版单点；自定义过的布点不按旧模板覆盖。
            if (!added && (spawn.Count != 1 || spawn.Spread != 200 || spawn.Delay != 120 || spawn.RandomDelay != 0 || spawn.RespawnTicks != 0))
                throw new InvalidDataException($"{map.Title}的{monsterName}刷新已自定义，请在刷怪管理中核对。");
            if (map.NoFight || map.NoDropMonster || World.GetMap(map.Index)?.GetRespawnCells(new RespawnInfo { Location = spawn.Location, Spread = spread }).Count == 0)
                throw new InvalidDataException("任务刷新区没有可用的战斗、掉落或地形。");
            spawns.Add((map, spawn, added, spawn.Count, spawn.Spread, spawn.Delay));
        }
        void Drop(string monsterName, string itemName)
        {
            var monster = World.MonsterInfoList.Single(monster => monster.Name == monsterName);
            var item = World.ItemInfoList.Single(item => item.Name == itemName);
            var path = FileAt("Drops/" + (string.IsNullOrWhiteSpace(monster.DropPath) ? monster.Name : monster.DropPath));
            Edit(path, text => text.Split('\n').Any(line => line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() == item.Name)
                ? text : text.TrimEnd('\r', '\n') + $"\n1/2 {item.Name} Q\n");
        }
        Supply("D714", "白野猪0", 12, 40); Supply("D715", "白野猪0", 12, 40);
        Supply("D422", "腐朽掘墓者", 12, 40);
        Drop("腐朽掘墓者", "失窃金");
        foreach (var name in new[] { "比奇传说(1)", "比奇传说(2)", "比奇传说(3)" })
            foreach (var monster in new[] { "僵尸51", "匍匐僵尸" }) Drop(monster, name);
        Drop("赤毛魔猿", "赤月碎片");
        foreach (var (script, id) in new[] { ("WoomyonWoods/TaoistVillage/Apprentice", 143), ("WoomyonWoods/TaoistVillage/Perry", 146) })
            Edit(FileAt("NPCs/" + script), text =>
            {
                if (text.Split('\n').Any(line => line.Trim() == id.ToString())) return text;
                if (!text.Split('\n').Last(line => line.TrimStart().StartsWith('[')).Trim().Equals("[Quests]", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("圣剑任务发布段已自定义，请先核对。");
                return text.TrimEnd('\r', '\n') + $"\n{id}\n";
            });
        var chinese = ChineseWorldText.Load();
        foreach (var npc in World.NPCInfoList.DistinctBy(npc => npc.FileName))
        {
            var path = FileAt("NPCs/" + npc.FileName);
            if (File.Exists(path)) Edit(path, chinese.Script);
        }
        var positions = QuestNpcPositions();
        var changed = files.Where(file => file.Value.Before != file.Value.After).ToArray();
        if (changed.Length + spawns.Count + positions.Length == 0) return 0;
        var counter = World.RespawnIndex;
        Commit("quest-sources", () =>
        {
            foreach (var move in positions) move.Npc.Location = move.After;
            foreach (var plan in spawns)
            {
                plan.Spawn.Count = 12; plan.Spawn.Spread = 40; plan.Spawn.Delay = 5;
                if (plan.Added) { plan.Map.Respawns.Add(plan.Spawn); World.RespawnIndex = Math.Max(World.RespawnIndex, plan.Spawn.RespawnIndex); }
            }
            foreach (var file in changed) AssetCatalog.AtomicText(file.Key, file.Value.After);
        }, () =>
        {
            World.RespawnIndex = counter;
            foreach (var move in positions) move.Npc.Location = move.Before;
            foreach (var plan in spawns)
            {
                if (plan.Added) plan.Map.Respawns.Remove(plan.Spawn);
                else { plan.Spawn.Count = plan.Count; plan.Spawn.Spread = plan.Spread; plan.Spawn.Delay = plan.Delay; }
            }
            foreach (var file in changed) AssetCatalog.AtomicText(file.Key, file.Value.Before);
        }, changed.Select(file => file.Key));
        return changed.Length + spawns.Count + positions.Length;
    }
}
