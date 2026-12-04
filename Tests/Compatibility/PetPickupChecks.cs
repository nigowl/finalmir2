using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class PetPickupChecks
{
    private sealed class Owner : PlayerObject { public override void Enqueue(Packet packet) { } }
    private sealed class Pet(MonsterInfo info) : IntelligentCreatureObject(info)
    { public void Scan() => FindTarget(); public void Pursue() => ProcessTarget(); }
    public static void Run(Action<bool, string> check)
    {
        var state = new Crystal.Native.GameState();
        state.Apply(new ServerPackets.ObjectPlayer { ObjectID = 42, MountType = 2, RidingMount = true });
        check(state.Actors[42].MountType == 2 && state.Actors[42].RidingMount, "他人骑乘资料丢失马匹类型");
        state.Apply(new ServerPackets.MountUpdate { ObjectID = 42, MountType = 0, RidingMount = false });
        check(state.Actors[42].MountType == 0 && !state.Actors[42].RidingMount, "上下马增量丢失马匹类型/状态");
        foreach (var role in Enum.GetValues<MirClass>())
        {
            check(Client.MirObjects.OriginalPlayerArt.Animation(role, -1, MirAction.Standing, true) == MirAction.MountStanding &&
                Client.MirObjects.OriginalPlayerArt.Animation(role, -1, MirAction.Walking, true) == MirAction.MountWalking &&
                Client.MirObjects.OriginalPlayerArt.Animation(role, -1, MirAction.Running, true) == MirAction.MountRunning,
                "五职业骑乘未沿原站立/走跑动作映射");
        }
        check(GuildNamePresentation.NameSize == 11 && GuildNamePresentation.GuildSize == 9 && Enumerable.Range(1, 9).Select(GuildNamePresentation.Colour).Distinct().Count() == 9, "名称缩小/九级行会配色错误");
        state.Apply(new ServerPackets.ObjectGuildLevel { ObjectID = 99, Level = 9 }); check(!state.Actors.ContainsKey(99), "行会颜色包创建了幽灵对象");
        state.Apply(new ServerPackets.ObjectGuildLevel { ObjectID = 42, Level = 9 }); state.Apply(new ServerPackets.ObjectPlayer { ObjectID = 42 });
        check(state.Actors[42].GuildLevel == 9, "外观刷新丢失真实行会等级");
        state.Apply(new ServerPackets.ObjectGuildLevel { ObjectID = 42, Level = 255 }); check(state.Actors[42].GuildLevel == 9, "非法行会等级污染配色");
        state.Apply(new ServerPackets.ObjectGuildNameChanged { ObjectID = 42, GuildName = "" }); check(state.Actors[42].GuildLevel == 0, "退会仍保留旧行会配色");
        var packetSide = Packet.IsServer;
        try
        {
            Packet.IsServer = true; check(Packet.ReceivePacket(new ClientPackets.GuildLevelPresentationRequest().GetPacketBytes().ToArray(), out _) is ClientPackets.GuildLevelPresentationRequest, "行会表现订阅包回归失败");
            Packet.IsServer = false;
            var level = (ServerPackets.ObjectGuildLevel)Packet.ReceivePacket(new ServerPackets.ObjectGuildLevel { ObjectID = 42, Level = 9 }.GetPacketBytes().ToArray(), out _);
            check(level.ObjectID == 42 && level.Level == 9, "真实行会等级协议丢失");
        }
        finally { Packet.IsServer = packetSide; }
        var map = new Map(new MapInfo { Index = -81 }) { Width = 20, Height = 20, Cells = new Cell[20, 20] };
        for (var y = 0; y < 20; y++) for (var x = 0; x < 20; x++) map.Cells[x, y] = new Cell();
        var owner = new Owner { Info = new CharacterInfo { Index = 8901 }, Account = new AccountInfo(), CurrentMap = map, CurrentLocation = new(8, 8), Stats = new Stats() };
        var pet = new Pet(new MonsterInfo { AI = 64, Effect = 40, Stats = new Stats { [Stat.HP] = 1 } })
        { Master = owner, CurrentMap = map, CurrentLocation = new(8, 9), CreatureInfo = new UserIntelligentCreature(PetCompanions.Type(0, 1), 0),
          CreatureRules = new IntelligentCreatureRules { AutoPickupEnabled = true, AutoPickupRange = 7 } };
        ItemObject Gold(Point at, uint amount)
        { var drop = new ItemObject(owner, amount, at); drop.Node = Envir.Main.Objects.AddLast(drop); map.AddObject(drop); return drop; }
        var nearby = Gold(new(9, 9), 23);
        pet.CreatureInfo.Fullness = 0; pet.CreatureInfo.petMode = IntelligentCreaturePickupMode.SemiAutomatic;
        pet.CreatureInfo.Filter.PetPickupAll = false; pet.CreatureInfo.Filter.PetPickupGold = false;
        pet.Scan(); check(pet.Target == nearby, "已装备装饰宠物仍依赖旧半自动/饱食度/拾取过滤设置");
        pet.PickupAllItems(nearby.CurrentLocation); check(owner.Account.Gold == 23, "装饰宠物没有实际拾取金币");
        var discarded = Gold(new(8, 10), 41); discarded.ManualDropperId = owner.Info.Index;
        var legitimate = Gold(discarded.CurrentLocation, 59);
        pet.PickupAllItems(discarded.CurrentLocation);
        check(owner.Account.Gold == 82 && map.GetCell(discarded.CurrentLocation).Objects.Contains(discarded) && !map.GetCell(discarded.CurrentLocation).Objects.Contains(legitimate), "同格手丢物品阻断正常掉落拾取，或手丢保护失效");
        map.RemoveObject(discarded); pet.Target = null;
        var far = Gold(new(14, 9), 67); pet.Scan(); check(pet.Target == far, "装饰宠物未扫描完整7格拾取范围"); map.RemoveObject(far); pet.Target = null;
        var growthDrop = Gold(new(17, 9), 79); pet.Scan(); check(pet.Target == null, "一级宠物越过7格拾取范围");
        pet.PetType = PetCompanions.Type(0, 9); pet.RefreshAll(); pet.Scan();
        check(pet.Target == growthDrop, "九级宠物没有实际扫描升级后的15格范围");
        map.RemoveObject(growthDrop); pet.Target = null; pet.PetType = PetCompanions.Type(0, 1);
        var blocked = Gold(new(10, 9), 71); var other = Gold(new(7, 12), 73);
        for (var y = 8; y <= 10; y++) for (var x = 9; x <= 11; x++) if (x != 10 || y != 9) map.Cells[x,y].Attribute = CellAttribute.HighWall;
        pet.Scan(); pet.Pursue(); pet.Scan();
        check(pet.Target == other, "不可达掉落持续占用目标，宠物没有选择其他可达物品");
        map.RemoveObject(blocked); map.RemoveObject(other);
    }
}
