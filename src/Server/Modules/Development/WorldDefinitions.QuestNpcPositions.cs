using System.Drawing;
using Mir2.Hosting;
using Server.MirDatabase;

namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    private (NPCInfo Npc, Point Before, Point After)[] QuestNpcPositions()
    {
        var result = new List<(NPCInfo Npc, Point Before, Point After)>();
        foreach (var npc in World.NPCInfoList)
        {
            var map = World.GetMap(npc.MapIndex);
            if (map == null || map.ValidPoint(npc.Location)) continue;
            var path = ProjectPaths.SafePath(paths.World, "Envir/NPCs/" + npc.FileName.Replace('\\', '/') + ".txt");
            if (!File.Exists(path)) continue;
            var inQuests = false; var publishes = false;
            foreach (var line in File.ReadLines(path).Select(line => line.Trim()))
            {
                if (line.StartsWith('[')) inQuests = line.Equals("[Quests]", StringComparison.OrdinalIgnoreCase);
                else if (inQuests && int.TryParse(line, out var id) && id != int.MinValue && World.GetQuestInfo(Math.Abs(id)) != null) publishes = true;
            }
            if (!publishes) continue;
            map.GetWalkableCells();
            var point = map.WalkableCells.Where(point => Functions.MaxDistance(point, npc.Location) <= 12 &&
                    !World.NPCInfoList.Any(other => other != npc && other.MapIndex == npc.MapIndex && other.Location == point) &&
                    !result.Any(prior => prior.Npc.MapIndex == npc.MapIndex && prior.After == point) &&
                    !map.Info.Movements.Any(exit => exit.Source == point))
                .OrderBy(point => Functions.MaxDistance(point, npc.Location)).ThenBy(point => Math.Abs(point.X - npc.Location.X) + Math.Abs(point.Y - npc.Location.Y))
                .ThenBy(point => point.Y).ThenBy(point => point.X).Select(point => (Point?)point).FirstOrDefault();
            if (point == null) throw new InvalidDataException($"任务NPC“{npc.Name}”周围12格内没有合法位置，请在地图管理中检查。");
            result.Add((npc, npc.Location, point.Value));
        }
        return result.ToArray();
    }
}
