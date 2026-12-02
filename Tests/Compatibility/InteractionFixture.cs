using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;
using System.Text.RegularExpressions;

internal static class InteractionFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-heroes.presentation.services.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离商店/挂机夹具。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("商店/挂机夹具读取失败。"); world.LoadAccounts();
            var role = world.CharacterList.Single(role => role.Name == "TradeRight");
            var other = world.CharacterList.Single(role => role.Name == "TradeLeft");
            var map = world.MapInfoList.Single(map => map.Index == role.CurrentMapIndex);
            role.CurrentLocation = new(role.CurrentLocation.X, role.CurrentLocation.Y + 3);
            other.CurrentMapIndex = map.Index; other.CurrentLocation = new(role.CurrentLocation.X + 1, role.CurrentLocation.Y);
            other.Level = 40; other.HP = 10000; other.MP = 10000; other.Equipment = new UserItem[14]; other.Magics.Clear();
            map.NoFight = false; map.Respawns.Clear();
            var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = "归属试炼兽", Image = Monster.Hen, AI = 3, Level = 1, ViewRange = 0,
                Stats = new Stats { [Stat.HP] = 1000000 }, AttackSpeed = ushort.MaxValue, MoveSpeed = ushort.MaxValue };
            world.MonsterInfoList.Add(monster);
            map.Respawns.Add(new RespawnInfo { RespawnIndex = ++world.RespawnIndex, MonsterIndex = monster.Index,
                Location = new(role.CurrentLocation.X, role.CurrentLocation.Y + 1), Count = 1, Delay = 600 });
            File.WriteAllText(Path.Combine(paths.World, "Envir/Drops/归属试炼兽.txt"), "");
            var file = Path.Combine(paths.World, "Envir/NPCs/NativeShop.txt"); var text = File.ReadAllText(file);
            if (!text.Contains("<购买/@BUY> <出售/@SELL>")) throw new InvalidDataException("商店夹具缺少原始入口。");
            text = text.Replace("<购买/@BUY> <出售/@SELL>", "<查看/@BUYSELL> 商店。").Replace("[@BUY]", "[@BUYSELL]");
            if (!text.Contains("[@BUYSELL]")) text += "\n[@BUYSELL]\n";
            text = Regex.Replace(text, @"(?ms)^\[Types\]\r?\n.*?(?=^\[|\z)", "[Types]\n" + (int)ItemType.Weapon + "\n\n");
            File.WriteAllText(file, text);
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS 隔离原BUYSELL武器商店、两名真实玩家及原经验归属试炼兽。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
