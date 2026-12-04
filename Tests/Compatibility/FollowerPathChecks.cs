using System.Drawing;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirNetwork;

internal static class FollowerPathChecks
{
    private sealed class Hero(HeroInfo info, PlayerObject owner) : WarriorHero(info, owner)
    {
        protected override void Load(CharacterInfo info, MirConnection connection)
        { Info = info; HInfo = (HeroInfo)info; info.Mount = new MountInfo(this); Stats = new Stats(); }
        public void Go(Point point) { ActionTime = -1; MoveTo(point); }
        public void Follow() { ActionTime = -1; FollowOwner(); }
    }
    private sealed class Pet(MonsterInfo info) : MonsterObject(info)
    {
        public void Go(Point point) { ActionTime = MoveTime = ShockTime = -1; MoveTo(point); }
        public void Follow() { ActionTime = MoveTime = ShockTime = RoamTime = -1; ProcessRoam(); }
    }
    public static void Run(Action<bool, string> check)
    {
        var map = CreateMap(48);
        var owner = new PlayerObject { Info = new CharacterInfo { HP = 1000, PMode = PetMode.Both } };
        Place(owner, map, new(14, 11));
        var hero = new Hero(new HeroInfo(new ClientPackets.NewHero { Name = "绕墙英雄" }) { HP = 1000 }, owner)
        { Stats = new Stats { [Stat.HP] = 1000, [Stat.BagWeight] = 1000 } };
        owner.Hero = hero; Place(hero, map, new(8, 11));
        for (var y = 7; y <= 15; y++) map.Cells[10, y].Attribute = CellAttribute.HighWall;
        for (var x = 6; x <= 10; x++) map.Cells[x, 7].Attribute = map.Cells[x, 15].Attribute = CellAttribute.HighWall;
        var seen = new HashSet<Point> { hero.CurrentLocation }; var runs = 0;
        for (var step = 0; step < 45 && !Functions.InRange(hero.CurrentLocation, owner.CurrentLocation, 1); step++)
        {
            var previous = hero.CurrentLocation; hero.Go(owner.CurrentLocation);
            check(hero.CurrentLocation != previous && seen.Add(hero.CurrentLocation) && map.ValidPoint(hero.CurrentLocation), "英雄在U形墙中停住、绕圈或穿墙");
            if (Functions.MaxDistance(previous, hero.CurrentLocation) > 1) runs++;
        }
        check(Functions.InRange(hero.CurrentLocation, owner.CurrentLocation, 1) && runs > 0, "英雄未以原走跑绕U形墙接近主人");
        map.GetCell(hero.CurrentLocation).Remove(hero); hero.Dead = true;
        var pet = new Pet(new MonsterInfo { AI = 0 }) { Master = owner };
        Place(pet, map, new(8, 11)); seen = [pet.CurrentLocation];
        for (var step = 0; step < 45 && !Functions.InRange(pet.CurrentLocation, owner.CurrentLocation, 1); step++)
        {
            var previous = pet.CurrentLocation; pet.Go(owner.CurrentLocation);
            check(Functions.MaxDistance(previous, pet.CurrentLocation) == 1 && seen.Add(pet.CurrentLocation) && map.ValidPoint(pet.CurrentLocation), "宠物在U形墙中重复绕圈、停住或穿墙");
        }
        check(Functions.InRange(pet.CurrentLocation, owner.CurrentLocation, 1), "宠物未绕U形墙支援主人");
        var settled = pet.CurrentLocation;
        foreach (var direction in Enumerable.Range(0, 8)) { owner.Direction = (MirDirection)direction; pet.Follow(); }
        check(pet.CurrentLocation == settled, "主人转身导致范围内宠物反复追逐身后格位");
        DynamicAndUnreachable(check);
    }

    private static void DynamicAndUnreachable(Action<bool, string> check)
    {
        var map = CreateMap(80); var path = new FollowerPath();
        var pet = new MonsterObject(new MonsterInfo { AI = 0 }); Place(pet, map, new(5, 5));
        var next = path.NextStep(pet, new(12, 5), 1000)!.Value;
        var blocker = new MonsterObject(new MonsterInfo { AI = 0 }); Place(blocker, map, next);
        var detour = path.NextStep(pet, new(12, 5), 1001);
        check(detour != null && detour != next, "缓存路线没有避开新出现的活体占格");
        blocker.Dead = true; var other = path.NextStep(pet, new(5, 12), 1002);
        check(other != null && other.Value.Y > pet.CurrentLocation.Y, "目标移动后仍走旧路线");
        var enclosed = new Point(20, 20);
        for (var y = 19; y <= 21; y++) for (var x = 19; x <= 21; x++) map.Cells[x, y].Attribute = CellAttribute.HighWall;
        check(path.NextStep(pet, enclosed, 2000) == null, "封闭目的地仍随机转圈");
        map.Cells[19, 20].Attribute = map.Cells[20, 20].Attribute = CellAttribute.Walk;
        check(path.NextStep(pet, enclosed, 2300) == null && path.NextStep(pet, enclosed, 2750) != null, "不可达重试无退避或道路恢复后永不重试");
        check(path.NextStep(pet, new(79, 79), 3000) == null, "路径搜索越过32格局部上限");
        var owner = new PlayerObject { Info = new CharacterInfo { PMode = PetMode.Both } }; Place(owner, map, new(8, 5));
        var hero = new Hero(new HeroInfo(new ClientPackets.NewHero { Name = "近墙英雄" }) { HP = 1000 }, owner)
        { Stats = new Stats { [Stat.HP] = 1000 } }; Place(hero, map, new(6, 5));
        map.Cells[7, 5].Attribute = CellAttribute.HighWall; hero.Follow();
        check(hero.CurrentLocation != new Point(6, 5), "英雄虽在三格内却被墙隔开时仍不靠近主人");
        var fresh = CreateMap(48); Place(pet, fresh, new(5, 5));
        check(path.NextStep(pet, new(12, 5), 4000) != null, "切图没有清掉旧路径及不可达状态");
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var trial = 0; trial < 100; trial++) _ = new FollowerPath().NextStep(pet, new(47, 47), 5000);
        Console.WriteLine($"局部寻路100次不可达搜索：{timer.Elapsed.TotalMilliseconds:F1}ms（仅测试地图，非整服负载）。");
    }

    private static Map CreateMap(int size)
    {
        var map = new Map(new MapInfo { Index = -905 }) { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        return map;
    }
    private static void Place(MapObject actor, Map map, Point point)
    { actor.CurrentMap = map; actor.CurrentLocation = point; actor.Node = new LinkedListNode<MapObject>(actor); map.GetCell(point).Add(actor); }
}
