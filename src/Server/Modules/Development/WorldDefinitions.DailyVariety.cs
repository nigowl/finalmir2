using System.Text.RegularExpressions;
using Mir2.Hosting;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    private static (string[] Monsters, string[] Maps) DailyHunts(int tier) => tier switch
    {
        20 => (["飞刺虫", "红蛇", "骷髅"], ["3", "2", "D001"]),
        30 => (["红野猪", "蜈蚣", "沃玛战士"], ["D711", "D601", "D022"]),
        40 => (["祖玛弓箭手", "剧毒蜘蛛", "黑野猪"], ["D501", "12", "D713"]),
        _ => throw new InvalidDataException("未知的盟重日常等级档位。")
    };

    private int RepairMengchongDailies(QuestInfo[] installed)
    {
        var roles = new[] { "巡边赏金", "魔血补给", "传送石补给" };
        var files = new Dictionary<string, (string Before, string After)>();
        var plans = installed.Select(quest =>
        {
            var tier = quest.RequiredMinLevel < 30 ? 20 : quest.RequiredMinLevel < 40 ? 30 : 40;
            var role = Array.FindIndex(roles, name => quest.Group == "盟重日常·" + name);
            if (role < 0 || quest.ItemTasks.Count != 1 || quest.ItemTasks[0].Count != 3)
                throw new InvalidDataException("日常结构已自定义，拒绝覆盖，请先核对任务。");
            var hunt = DailyHunts(tier);
            var monster = World.MonsterInfoList.Single(m => m.Name == hunt.Monsters[role]);
            var map = World.MapInfoList.Single(m => m.FileName == hunt.Maps[role]);
            if (monster.IsBoss || map.NoFight || map.NoDropMonster || !map.Respawns.Any(s => s.Count > 0 && s.MonsterIndex == monster.Index))
                throw new InvalidDataException("日常目标必须有实际公开可打的刷新来源。");
            return (Quest: quest, Monster: monster, Map: map, Token: quest.ItemTasks[0].Item);
        }).ToArray();
        var town = World.NPCInfoList.Single(npc => npc.FileName == "MongchonProvince/MudWall/盟重日常委托");
        var reachable = CompanionPlanning.Routes(town.MapIndex, World.MapInfoList);
        if (plans.Any(plan => !reachable.ContainsKey(plan.Map.Index))) throw new InvalidDataException("日常地图没有公开步行路线。");
        foreach (var tier in plans.GroupBy(plan => plan.Quest.RequiredMinLevel))
            foreach (var map in World.MapInfoList.Where(map => !map.NoFight && !map.NoDropMonster))
                if (tier.Count(plan => map.Respawns.Any(spawn => spawn.Count > 0 && spawn.MonsterIndex == plan.Monster.Index)) > 1)
                    throw new InvalidDataException("同档日常的目标刷新地图不能重叠。");
        var tokens = plans.Select(plan => plan.Token.Name).ToHashSet(StringComparer.Ordinal);
        var root = ProjectPaths.SafePath(paths.World, "Envir/Drops");
        foreach (var file in Directory.EnumerateFiles(root, "*.txt", SearchOption.AllDirectories))
        {
            var before = File.ReadAllText(file);
            if (!tokens.Any(before.Contains)) continue;
            var after = Regex.Replace(before, @"(?m)^[^\r\n]*(?:\r?\n|$)", match =>
            {
                var split = match.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                return split.Length > 1 && tokens.Contains(split[1]) ? "" : match.Value;
            });
            files[file] = (before, after);
        }
        foreach (var plan in plans)
        {
            var drop = ProjectPaths.SafePath(root, (string.IsNullOrEmpty(plan.Monster.DropPath) ? plan.Monster.Name : plan.Monster.DropPath).Replace('\\', '/') + ".txt");
            var original = files.TryGetValue(drop, out var prior) ? prior : (File.ReadAllText(drop), File.ReadAllText(drop));
            files[drop] = (original.Item1, original.Item2.TrimEnd('\r', '\n') + $"\n1/2 {plan.Token.Name} Q\n");
            var script = ProjectPaths.SafePath(paths.World, "Envir/Quests/" + plan.Quest.FileName.Replace('\\', '/') + ".txt");
            var before = File.ReadAllText(script);
            if (Regex.Matches(before, @"(?m)^\[@TaskDescription\]\r?$").Count != 1) throw new InvalidDataException("日常描述段不唯一。");
            var description = $"前往{plan.Map.Title}，击杀{plan.Monster.Name}，收集3枚{plan.Token.Name}，交给盟重日常使者。\n";
            var after = Regex.Replace(before, @"(?m)(^\[@TaskDescription\]\r?\n)[\s\S]*?(?=^\[@|\z)", match => match.Groups[1].Value + description);
            files[script] = (before, after);
        }
        var changed = files.Where(file => file.Value.Before != file.Value.After).ToArray();
        if (changed.Length == 0) return 0;
        Commit("daily-variety", () => { foreach (var file in changed) AssetCatalog.AtomicText(file.Key, file.Value.After); },
            () => { foreach (var file in changed) AssetCatalog.AtomicText(file.Key, file.Value.Before); }, changed.Select(file => file.Key));
        // 编号、印记、奖励和每日完成记录保持，重启仅重新加载未来掉落及说明。
        return installed.Length;
    }
}
