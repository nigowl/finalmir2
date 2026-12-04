using Mir2.Hosting;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    public int PrepareQuestProgression()
    {
        const string group = "成长主线";
        var installed = World.QuestInfoList.Where(quest => quest.Group == group).ToArray();
        if (installed.Length == 34) return 0;
        if (installed.Length > 0) throw new InvalidDataException("成长主线已有不完整或自定义定义，未覆盖。");
        var helpers = new[] { "BichonProvince/BorderVillage/Jane", "BichonProvince/BichonWall/MirGuide", "MongchonProvince/MudWall/MirGuide" }
            .Select(file => World.NPCInfoList.Single(npc => npc.FileName == file)).ToArray();
        var targets = new[] { "鸡", "稻草人", "鹿", "多钩猫", "钉耙猫", "森林雪人", "半兽人", "森林蜘蛛", "骷髅",
            "骷髅", "骷髅", "森林蜘蛛", "骷髅", "骷髅", "骷髅", "僵尸1", "僵尸1", "僵尸1", "黑色恶蛆",
            "蜈蚣", "黑色恶蛆", "钳虫", "钳虫", "楔蛾", "红野猪", "黑野猪", "沃玛战士", "沃玛战将",
            "红野猪", "黑野猪", "祖玛弓箭手", "红野猪", "黑野猪", "祖玛弓箭手" };
        var quests = new List<QuestInfo>(); var files = new Dictionary<string, (string? Before, string After)>();
        var index = Math.Max(World.QuestIndex, World.QuestInfoList.Max(quest => quest.Index));
        for (var level = 1; level <= 34; level++)
        {
            var npc = helpers[level <= 9 ? 0 : level <= 19 ? 1 : 2];
            var monster = World.MonsterInfoList.Single(monster => monster.Name == targets[level - 1]);
            var map = QuestHuntMap(npc, monster, true);
            if (Settings.ExperienceList.Count < level || Settings.ExperienceList[level - 1] <= 0 || Settings.ExperienceList[level - 1] > uint.MaxValue)
                throw new InvalidDataException($"{level}级经验表无效，未安装成长主线。");
            var count = 5 + level / 3;
            var next = level == 34 ? "主线历练已完成，可继续圣剑任务、盟重日常和土城悬赏。" :
                $"下一步：{level + 1}级历练，请找{helpers[level + 1 <= 9 ? 0 : level + 1 <= 19 ? 1 : 2].Name}。";
            var quest = new QuestInfo { Index = ++index, Name = $"{level:00}级历练·{monster.GameName}", Group = group, Type = QuestType.Story,
                RequiredMinLevel = level, RequiredMaxLevel = ushort.MaxValue, RequiredClass = RequiredClass.None,
                RequiredQuest = quests.LastOrDefault()?.Index ?? 0, FileName = $"成长主线/{level:00}" };
            quests.Add(quest);
            AddQuestFile(files, quest, $"[@Description]\n完成本级历练后即可衔接下一级任务，五职业均可参加。\n前往{map.Title}，击杀{monster.GameName}×{count}，返回{npc.Name}交付。\n{next}\n[@TaskDescription]\n前往{map.Title}，击杀{monster.GameName}×{count}。\n[@ReturnDescription]\n返回{npc.Name}领取历练奖励。\n[@Completion]\n{next}\n[@KillTasks]\n{monster.Name} {count}\n[@ExpReward]\n{Settings.ExperienceList[level - 1]}\n[@GoldReward]\n{500 + level * 500}\n");
            AddQuestToNpc(files, npc, quest.Index);
        }
        InstallQuestContent("quest-progression", quests, files);
        return quests.Count;
    }

    public int PrepareTownBounties()
    {
        var installed = World.QuestInfoList.Where(quest => quest.TownBounty).ToArray();
        if (installed.Length == 20) return 0;
        if (installed.Length > 0) throw new InvalidDataException("土城悬赏已有不完整或自定义定义，未覆盖。");
        var npc = World.NPCInfoList.Single(npc => npc.FileName == "MongchonProvince/MudWall/Board");
        string[][] targets = [
            ["骷髅", "僵尸1", "黑色恶蛆", "蜈蚣", "钳虫", "红野猪", "黑野猪", "沃玛战士", "祖玛弓箭手"],
            ["骷髅精灵", "尸王", "白野猪", "邪恶钳虫", "沃玛卫士", "触龙神"],
            ["沃玛教主", "祖玛教主", "赤月恶魔", "蝎王", "野猪王"] ];
        var quests = new List<QuestInfo>(); var files = new Dictionary<string, (string? Before, string After)>();
        var index = Math.Max(World.QuestIndex, World.QuestInfoList.Max(quest => quest.Index));
        for (var tier = 0; tier < targets.Length; tier++)
        foreach (var name in targets[tier])
        {
            var monster = World.MonsterInfoList.Single(monster => monster.Name == name);
            if (tier == 0 && monster.Stats[Stat.HP] > 1000) throw new InvalidDataException("容易悬赏不能使用超过1000生命的目标。");
            var map = QuestHuntMap(npc, monster, tier == 0);
            var count = tier == 0 ? 15 : 1;
            var quest = new QuestInfo { Index = ++index, Name = $"讨伐{monster.GameName}", Group = TownBounty.Prefix + TownBounty.Difficulties[tier], Type = QuestType.Repeatable,
                RequiredMinLevel = tier == 0 ? 10 : tier == 1 ? 22 : 35, RequiredMaxLevel = ushort.MaxValue, RequiredClass = RequiredClass.None,
                TimeLimitInSeconds = TownBounty.LifetimeSeconds, FileName = $"土城悬赏/{tier}-{monster.Index}" };
            quests.Add(quest);
            AddQuestFile(files, quest, $"[@Description]\n{TownBounty.Difficulties[tier]}委托：前往{map.Title}，击杀{monster.GameName}×{count}。\n每张悬赏仅限一人接取，每人同时限一张；接取后24小时内回土城榜交付，超时失效。\n[@TaskDescription]\n击杀{monster.GameName}×{count}，在24小时内回土城榜交付。\n[@ReturnDescription]\n请在截止时间前回土城榜领取奖励，击杀完成后仍须按时交付。\n[@KillTasks]\n{monster.Name} {count}\n[@ExpReward]\n{checked(monster.Experience * (uint)count * 3)}\n[@GoldReward]\n{(tier == 0 ? 10000 : tier == 1 ? 50000 : 150000)}\n");
            AddQuestToNpc(files, npc, quest.Index);
        }
        var board = QuestScriptPath("NPCs", npc.FileName); var prior = files[board];
        var section = prior.After.IndexOf("[@main-1]", StringComparison.OrdinalIgnoreCase);
        if (section < 0 || prior.Before!.IndexOf("[@main-1]", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidDataException("土城榜缺少原商铺页面，未覆盖。");
        var originalHeader = prior.Before![..prior.Before.IndexOf("[@main-1]", StringComparison.OrdinalIgnoreCase)].Replace("\r", "").Trim();
        var knownHeaders = new[] { "[@MAIN]\n<Use./@main-1> teleport to village stores", "[@MAIN]\n<前往商铺/@main-1> 可传送到附近店铺", "[@MAIN]\n#SAY\n<前往商铺/@main-1> 可传送到附近店铺" };
        if (section < 0 || !knownHeaders.Contains(originalHeader) || !World.QuestInfoList.Any(quest => quest.Index == 142 && quest.FileName == "MongchonProvince/MudWall/Board/1"))
            throw new InvalidDataException("土城榜原商铺入口已自定义，未覆盖对白。");
        var content = "[@MAIN]\n#SAY\n土城悬赏：常备10张委托，接走后立即补位。\n容易、普通、凶险三档；每人限接一张，24小时内交付。\n<前往 商铺/@main-1>\n\n" + prior.After[section..];
        // 原野猪牙只保留交付入口，让在途任务能正常结算，但不再重复发放。
        var lines = content.Split('\n'); var questSection = Array.FindIndex(lines, line => line.Trim().Equals("[Quests]", StringComparison.OrdinalIgnoreCase));
        for (var i = questSection + 1; i < lines.Length; i++) if (lines[i].Trim() == "142") lines[i] = "";
        files[board] = (prior.Before, string.Join('\n', lines));
        InstallQuestContent("town-bounties", quests, files);
        return quests.Count;
    }

    private MapInfo QuestHuntMap(NPCInfo npc, MonsterInfo monster, bool abundant)
    {
        var hops = new Dictionary<int, int>(); var routes = CompanionPlanning.Routes(npc.MapIndex, World.MapInfoList, hops: hops);
        var source = World.MapList.Where(map => routes.ContainsKey(map.Info.Index) && !map.Info.NoFight && !map.Info.NoDropMonster)
            .SelectMany(map => map.Info.Respawns.Where(spawn => spawn.Count > 0 && World.MonsterInfoList.Any(info => info.Index == spawn.MonsterIndex && info.Name.StartsWith(monster.Name, StringComparison.OrdinalIgnoreCase)))
                .Select(spawn => (Map: map, Spawn: spawn)))
            .Where(pair => !abundant || pair.Spawn.Count >= 5)
            .Where(pair => pair.Map.GetRespawnCells(pair.Spawn).Count > 0)
            .OrderBy(pair => pair.Spawn.Count >= 5 ? 0 : 1).ThenBy(pair => hops[pair.Map.Info.Index]).ThenByDescending(pair => pair.Spawn.Count)
            .FirstOrDefault();
        return source.Map?.Info ?? throw new InvalidDataException($"{monster.GameName}没有公开可达的有效刷新点，未安装任务。");
    }

    private string QuestScriptPath(string folder, string name) => ProjectPaths.SafePath(paths.World, $"Envir/{folder}/{name.Replace('\\', '/')}.txt");
    private void AddQuestFile(Dictionary<string, (string? Before, string After)> files, QuestInfo quest, string text)
    {
        var file = QuestScriptPath("Quests", quest.FileName);
        if (File.Exists(file)) throw new InvalidDataException("任务脚本已经存在，未覆盖：" + quest.FileName);
        quest.ParseFile(text.Replace("\r", "").Split('\n').ToList());
        files.Add(file, (null, text));
    }
    private void AddQuestToNpc(Dictionary<string, (string? Before, string After)> files, NPCInfo npc, int quest)
    {
        var file = QuestScriptPath("NPCs", npc.FileName);
        var prior = files.TryGetValue(file, out var existing) ? existing : (Before: (string?)File.ReadAllText(file), After: File.ReadAllText(file));
        var lines = prior.After.Replace("\r", "").Split('\n').ToList();
        var section = lines.FindIndex(line => line.Trim().Equals("[Quests]", StringComparison.OrdinalIgnoreCase));
        if (section < 0) { lines.Add("[Quests]"); section = lines.Count - 1; }
        lines.InsertRange(section + 1, [quest.ToString(), (-quest).ToString()]);
        files[file] = (prior.Before, string.Join('\n', lines));
    }
    private void InstallQuestContent(string label, List<QuestInfo> quests, Dictionary<string, (string? Before, string After)> files)
    {
        var counter = World.QuestIndex; var priorBoard = World.Bounties;
        Commit(label, () =>
        {
            foreach (var file in files) AssetCatalog.AtomicText(file.Key, file.Value.After);
            World.QuestInfoList.AddRange(quests); World.QuestIndex = quests.Max(quest => quest.Index);
            if (quests.Any(quest => quest.TownBounty)) { World.Bounties = new TownBountyBoard(World); World.Bounties.Load(); }
        }, () =>
        {
            foreach (var quest in quests) World.QuestInfoList.Remove(quest); World.QuestIndex = counter; World.Bounties = priorBoard;
            foreach (var file in files)
                if (file.Value.Before == null) File.Delete(file.Key); else AssetCatalog.AtomicText(file.Key, file.Value.Before);
        }, files.Keys.Where(File.Exists));
    }
}
