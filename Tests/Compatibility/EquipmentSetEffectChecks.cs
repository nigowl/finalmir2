using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class EquipmentSetEffectChecks
{
    private sealed class Player : PlayerObject
    {
        public override void Enqueue(Packet packet) { }
        public override void Broadcast(Packet packet) { }
    }

    internal static void Run(Action<bool, string> check, EquipmentSetDefinition set, ItemInfo[] items)
    {
        var oldRate = Settings.PlayerPhysicalDamageRate;
        try
        {
            Settings.PlayerPhysicalDamageRate = 1;
            var map = new Map(new MapInfo()) { Width = 8, Height = 8, Cells = new Cell[8, 8] };
            for (var x = 0; x < 8; x++) for (var y = 0; y < 8; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            void Place(MapObject actor, Point location)
            { actor.CurrentMap = map; actor.CurrentLocation = location; actor.Node = new LinkedListNode<MapObject>(actor); map.GetCell(location).Add(actor); }
            var player = new Player { Info = new CharacterInfo { Level = 20, HP = 100, MP = 100 }, Account = new(), Stats = new() };
            player.Info.Mount = new MountInfo(player); Place(player, new(3, 3));
            foreach (var slot in EquipmentSets.Slots.Append(EquipmentSlot.Weapon))
                player.Info.Equipment[(int)slot] = new(items.Single(info => info.Type == EquipmentSets.Type(slot))) { UniqueID = (ulong)slot + 1, CurrentDura = 10000, MaxDura = 10000 };
            player.RefreshStats(); player.HP = player.Stats[Stat.HP] - 50;
            var hp = player.HP;
            var target = new MonsterObject(new MonsterInfo { AI = 0, Level = 1, Stats = new() { [Stat.HP] = 10000 } })
                { HP = 10000, Stats = new() { [Stat.HP] = 10000 }, ArmourRate = 1, DamageRate = 1 };
            Place(target, new(4, 3));
            target.Attacked(player, 100, DefenceType.AC);
            check(target.HP == 9900 && player.HP == hp + 10, "套装吸血未按实际武器伤害扣血/恢复");
            for (var attempt = 0; attempt < 500 && !target.PoisonList.Any(poison => poison.PType == PoisonType.Paralysis); attempt++)
                target.ApplyNegativeEffects(player, DefenceType.AC, 1);
            check(target.PoisonList.Any(poison => poison.PType == PoisonType.Paralysis), "套装麻痹未进入原中毒效果");
            var effects = set.Bonuses[0].Effects;
            try
            {
                set.Bonuses[0].Effects |= SpecialItemMode.NoDuraLoss; player.RefreshStats();
                var weapon = player.Info.Equipment[(int)EquipmentSlot.Weapon]; var dura = weapon.CurrentDura;
                player.DamageWeapon(); check(weapon.CurrentDura == dura, "套装防磨损未阻止实际武器磨损");
                set.Bonuses[0].Effects = effects; player.RefreshStats(); player.DamageWeapon();
                check(weapon.CurrentDura < dura, "撤回防磨损后原磨损未恢复");
            }
            finally { set.Bonuses[0].Effects = effects; }
        }
        finally { Settings.PlayerPhysicalDamageRate = oldRate; }
    }
}
