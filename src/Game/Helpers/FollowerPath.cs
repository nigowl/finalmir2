using System.Drawing;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.Helpers;

public sealed class FollowerPath
{
    private Map map;
    private Point destination;
    private Point[] route = [];
    private int cursor;
    private long retryAt;
    public Point? Arrival => route.Length > 1 ? route[^1] : null;

    public Point? NextStep(MapObject mover, Point target, long now, int stride = 1)
    {
        var current = mover.CurrentLocation;
        var sameGoal = map == mover.CurrentMap && destination == target;
        if (sameGoal && now < retryAt) return null;
        var index = sameGoal ? Array.IndexOf(route, current, Math.Min(cursor, route.Length)) : -1;
        if (index < 0 || index + 1 >= route.Length || !Open(mover, route[index + 1]) || !Open(mover, route[^1]))
        {
            map = mover.CurrentMap; destination = target; cursor = 0;
            route = Find(mover, target);
            retryAt = route.Length <= 1 ? now + 750 : 0;
            index = 0;
        }
        cursor = index;
        if (route.Length <= index + 1) return null;
        var next = route[index + 1];
        var direction = Functions.DirectionFromPoint(current, next);
        if (stride > 1 && index + stride < route.Length)
        {
            var straight = true;
            for (var step = 1; step <= stride; step++)
                if (route[index + step] != Functions.PointMove(current, direction, step) || !Open(mover, route[index + step])) straight = false;
            if (straight) return route[index + stride];
        }
        return next;
    }

    private static bool Open(MapObject mover, Point point)
    {
        var map = mover.CurrentMap;
        if (map == null || !map.ValidPoint(point)) return false;
        if ((mover is HeroObject or IntelligentCreatureObject) && map.DoorIndex != null && !map.CheckDoorOpen(point)) return false;
        var objects = map.GetCell(point).Objects;
        return objects == null || objects.All(actor => actor == mover || !actor.Blocking);
    }

    private static Point[] Find(MapObject mover, Point target)
    {
        if (mover.CurrentMap == null) return [];
        var start = mover.CurrentLocation;
        var exact = Open(mover, target);
        int Distance(Point point) => Math.Max(Math.Abs(point.X - target.X), Math.Abs(point.Y - target.Y));
        int Estimate(Point point) => Math.Max(0, Distance(point) - (exact ? 0 : 1));
        if (Estimate(start) == 0) return [start];
        var queue = new PriorityQueue<(Point Point, int Cost), (int Score, int Distance)>();
        var costs = new Dictionary<Point, int> { [start] = 0 };
        var previous = new Dictionary<Point, Point>();
        queue.Enqueue((start, 0), (Estimate(start), Estimate(start)));
        // shortcut: 每次最多展开1024格且不离起点32格，超大迷宫仍由原召回距离规则处理。
        for (var expanded = 0; queue.Count > 0 && expanded < 1024;)
        {
            var (point, cost) = queue.Dequeue();
            if (costs[point] != cost) continue;
            expanded++;
            if (Estimate(point) == 0)
            {
                var path = new List<Point> { point };
                while (point != start) { point = previous[point]; path.Add(point); }
                path.Reverse(); return path.ToArray();
            }
            for (var direction = 0; direction < 8; direction++)
            {
                var next = Functions.PointMove(point, (MirDirection)direction, 1);
                if (!Functions.InRange(start, next, 32) || !Open(mover, next) || costs.TryGetValue(next, out var old) && old <= cost + 1) continue;
                costs[next] = cost + 1; previous[next] = point;
                queue.Enqueue((next, cost + 1), (cost + 1 + Estimate(next), Estimate(next)));
            }
        }
        return [];
    }
}
