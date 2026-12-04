using System.Globalization;
using Mir2.Hosting;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    private const string FragmentDropPrefix = "Companions/Fragments/", FragmentDropMarker = "; FinalMir2 companion fragments v1";
    private List<(MonsterInfo Monster, string Before, string After)> CompanionFragmentDrops(Dictionary<string, (string? Before, string After)> files)
    {
        var plans = new List<(MonsterInfo, string, string)>();
        foreach (var monster in World.MonsterInfoList.Where(monster => monster.Experience > 0 && monster.AI != 64 && (ushort)monster.Image < 10000))
        {
            var source = (string.IsNullOrEmpty(monster.DropPath) ? monster.Name : monster.DropPath).Replace('\\', '/');
            if (source.StartsWith(FragmentDropPrefix, StringComparison.Ordinal))
            {
                var ownedPath = ProjectPaths.SafePath(paths.World, "Envir/Drops/" + source + ".txt");
                var lines = File.ReadAllLines(ownedPath).Where(line => line.Length > 0 && line != DropComposition.Header).ToArray();
                if (lines.Length is < 3 or > 4 || lines[0] != FragmentDropMarker || !lines[^2].EndsWith("% " + PetCompanions.PetFragment, StringComparison.Ordinal) || !lines[^1].EndsWith("% " + PetCompanions.MountFragment, StringComparison.Ordinal))
                    throw new InvalidDataException("碎片掉落文件已自定义，未覆盖：" + source);
                source = lines.Length == 4 && lines[1].StartsWith("#INSERT [", StringComparison.Ordinal) && lines[1].EndsWith(']') ? lines[1][9..^1][..^4] : "";
                if (source.StartsWith(FragmentDropPrefix, StringComparison.Ordinal)) throw new InvalidDataException("碎片掉落不能循环引用。");
            }
            var target = FragmentDropPrefix + monster.Index;
            var path = ProjectPaths.SafePath(paths.World, "Envir/Drops/" + target + ".txt");
            var original = source.Length == 0 ? "" : ProjectPaths.SafePath(paths.World, "Envir/Drops/" + source + ".txt");
            var rate = PetCompanions.FragmentDropPercent(monster.Level).ToString("0.##", CultureInfo.InvariantCulture);
            // 原表采用组合合并时，外层也保留该标志，避免改变旧重复条目的结算语义。
            var composed = File.Exists(original) && DropComposition.IsComposed(File.ReadAllText(original));
            var content = FragmentDropMarker + "\n" + (composed ? DropComposition.Header + "\n" : "") + (File.Exists(original) ? "#INSERT [" + source + ".txt]\n" : "") + rate + "% " + PetCompanions.PetFragment + "\n" + rate + "% " + PetCompanions.MountFragment + "\n";
            var before = File.Exists(path) ? File.ReadAllText(path) : null;
            if (before != content)
            {
                if (before != null && !before.StartsWith(FragmentDropMarker + "\n", StringComparison.Ordinal)) throw new InvalidDataException("碎片掉落目标冲突，未覆盖：" + target);
                files.Add(path, (before, content));
            }
            if (monster.DropPath != target) plans.Add((monster, monster.DropPath, target));
        }
        return plans;
    }
}
